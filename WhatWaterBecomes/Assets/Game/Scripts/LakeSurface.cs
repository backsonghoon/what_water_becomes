using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // Keep the authored finite-volume graph intact. Refine its triangles
    // under the wake window so the crests have a displaced silhouette too.
    // The transition is outside the wave fade. Both sides interpolate the
    // same three columns, with no second transparent sheet over the lake.
    [BurstCompile]
    internal sealed class LakeSurface : System.IDisposable
    {
        // Only the silhouette needs tessellation. The fragment shader still
        // samples the full 10 cm field for slopes, ripples and foam.
        const int Divisions = 3, Recenter = 6;
        const MeshUpdateFlags Stream = MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;

        struct Vertex
        {
            public float3 point, normal;
            public float4 bed; // two source ids, rest depth, third source id
            public float2 weights;
        }

        readonly MeshFilter filter;
        readonly Mesh original, mesh;
        readonly float spacing;
        readonly int count, radius;
        NativeArray<int> triangles, cache;
        NativeArray<int2> cells;
        NativeList<int> faces;
        NativeList<Vertex> vertices;
        int2 center;
        JobHandle refinement;
        bool pending;

        public LakeSurface(ValleyRiver owner, Vector3[] points, Vector4[] data)
        {
            spacing = owner.spacing;
            filter = owner.GetComponent<MeshFilter>();
            original = filter.sharedMesh;
            var normals = original.normals;
            count = points.Length;
            triangles = new NativeArray<int>(original.triangles,Allocator.Persistent);
            cells = new NativeArray<int2>(triangles.Length/3,Allocator.Persistent);
            // The refined patch must extend past the last visible ripple
            // even on the last frame before the observer changes cells.
            radius = Recenter+1+Mathf.CeilToInt(.49f*ShallowBasin.Resolution*WaterTerrain.Cell/spacing);
            int width = radius*2*Divisions+1;
            cache = new NativeArray<int>(width*width,Allocator.Persistent);
            faces = new NativeList<int>(triangles.Length+6*cache.Length,Allocator.Persistent);
            vertices = new NativeList<Vertex>(count+cache.Length,Allocator.Persistent);
            for (int i=0;i<count;i++)
                vertices.Add(new Vertex { point=points[i], normal=normals[i], bed=new float4(i,i,data[i].z,i) });
            Locate(triangles,vertices.AsArray(),ref cells,spacing);
            mesh = new Mesh { name="Lake surface", hideFlags=HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(vertices.Capacity,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,2));
            // The first part of the vertex buffer is immutable.
            mesh.SetVertexBufferData(vertices.AsArray(),0,0,count,0,Stream);
            mesh.SetIndexBufferParams(faces.Capacity,IndexFormat.UInt32);
            mesh.subMeshCount = 1;
            var bounds = original.bounds;
            bounds.Expand(new Vector3(0,4,0));
            mesh.bounds = bounds;
            center = new int2(-100000);
            Follow(owner.transform.position);
            Publish();
            filter.sharedMesh = mesh;
        }

        // Barycentric interpolation on the original diagonal preserves both
        // the irregular shore and stage over sloped terrain. Adjacent faces
        // share every new vertex along their common edge.
        static int Index(int u,int v,int3 nodes,int2 origin,float scale,int width,
                         ref NativeArray<int> slots,ref NativeList<Vertex> points)
        {
            if (u+v==0) return nodes.x;
            if (u==Divisions) return nodes.y;
            if (v==Divisions) return nodes.z;
            var a = points[nodes.x];
            var b = points[nodes.y];
            var c = points[nodes.z];
            float2 w = new float2(u,v)/Divisions;
            float3 p = a.point+w.x*(b.point-a.point)+w.y*(c.point-a.point);
            int2 xy = (int2)math.round(p.xz*scale)-origin;
            int key = xy.x+xy.y*width;
            if (slots[key]>0) return slots[key]-1;
            float depth = a.bed.z+w.x*(b.bed.z-a.bed.z)+w.y*(c.bed.z-a.bed.z);
            points.Add(new Vertex { point=p, normal=a.normal+w.x*(b.normal-a.normal)+w.y*(c.normal-a.normal),
                bed=new float4(nodes.x,nodes.y,depth,nodes.z), weights=w });
            slots[key] = points.Length;
            return points.Length-1;
        }

        // Both halves of a coarse quad move in and out of the patch together.
        [BurstCompile]
        static void Locate(in NativeArray<int> indices,in NativeArray<Vertex> points,
                           ref NativeArray<int2> cells,float dx)
        {
            for (int i=0;i<cells.Length;i++)
            {
                int j = 3*i;
                float2 p = points[indices[j]].point.xz+points[indices[j+1]].point.xz+points[indices[j+2]].point.xz;
                cells[i] = (int2)math.floor(p/(3*dx));
            }
        }

        [BurstCompile]
        struct Refine : IJob
        {
            [ReadOnly] public NativeArray<int> source;
            [ReadOnly] public NativeArray<int2> cells;
            public NativeList<Vertex> points;
            public NativeList<int> target;
            public NativeArray<int> slots;
            public int2 center;
            public float dx;
            public int count, radius;

            public void Execute()
            {
                points.ResizeUninitialized(count);
                target.Clear();
                for (int i=0;i<slots.Length;i++) slots[i] = 0;
                int width = radius*2*Divisions+1;
                int2 origin = (center-radius)*Divisions;
                float scale = Divisions/dx;
                int start = 0;
                for (int face=0;face<cells.Length;face++)
                {
                    int2 cell = cells[face]-center;
                    if (math.any(cell < -radius | cell >= radius)) continue;
                    int i = 3*face;
                    // Append unchanged stretches in bulk instead of adding all
                    // three indices of every distant triangle one at a time.
                    if (i>start) target.AddRange(source.GetSubArray(start,i-start));
                    start = i+3;
                    int3 ids = new int3(source[i],source[i+1],source[i+2]);
                    for (int v=0;v<Divisions;v++)
                    for (int u=0;u<Divisions-v;u++)
                    {
                        int a = Index(u,v,ids,origin,scale,width,ref slots,ref points);
                        int b = Index(u+1,v,ids,origin,scale,width,ref slots,ref points);
                        int c = Index(u,v+1,ids,origin,scale,width,ref slots,ref points);
                        target.Add(a); target.Add(b); target.Add(c);
                        if (u+v+1==Divisions) continue;
                        int d = Index(u+1,v+1,ids,origin,scale,width,ref slots,ref points);
                        target.Add(c); target.Add(b); target.Add(d);
                    }
                }
                if (start<source.Length) target.AddRange(source.GetSubArray(start,source.Length-start));
            }
        }

        public void Follow(Vector3 focus)
        {
            if (pending) Publish();
            float3 local = filter.transform.InverseTransformPoint(focus);
            int2 target = (int2)math.round(local.xz/spacing);
            if (math.all(math.abs(target-center)<=Recenter)) return;
            center = target;
            // Only the static lake geometry is needed. Refine it while the
            // independent water and bank solvers advance on this frame.
            refinement = new Refine {
                source=triangles, cells=cells, points=vertices, target=faces, slots=cache,
                center=center, dx=spacing, count=count, radius=radius
            }.Schedule();
            pending = true;
            JobHandle.ScheduleBatchedJobs();
        }

        public void Publish()
        {
            if (!pending) return;
            refinement.Complete();
            pending = false;
            if (vertices.Length>count)
                mesh.SetVertexBufferData(vertices.AsArray(),count,count,vertices.Length-count,0,Stream);
            mesh.SetIndexBufferData(faces.AsArray(),0,0,faces.Length,Stream);
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,faces.Length) {
                vertexCount=vertices.Length, bounds=mesh.bounds
            },Stream);
        }

        public void Dispose()
        {
            if (pending) refinement.Complete();
            if (filter && filter.sharedMesh==mesh) filter.sharedMesh = original;
            Object.Destroy(mesh);
            triangles.Dispose();
            cells.Dispose();
            vertices.Dispose();
            faces.Dispose();
            cache.Dispose();
        }
    }
}
