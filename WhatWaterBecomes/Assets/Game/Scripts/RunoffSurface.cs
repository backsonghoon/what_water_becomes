using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // The same shader and capillary detail as the river, but the smaller
    // sheets carry their own solved depth, velocity, normals and aeration.
    [BurstCompile]
    internal sealed class RunoffSurface
    {
        struct Vertex
        {
            public float3 p, normal;
            public float4 flow;
        }

        const MeshUpdateFlags Stream = MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;
        readonly Mesh mesh;
        readonly MeshRenderer display;
        readonly Bounds bounds;
        int indexCapacity;
        readonly VertexAttributeDescriptor[] layout = {
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,4)
        };
        NativeList<Vertex> vertices;
        NativeList<int> indices, shared;

        public RunoffSurface(ValleyRiver owner)
        {
            var child = new GameObject("Hillside water") { layer=owner.gameObject.layer };
            child.transform.SetParent(owner.transform,false);
            mesh = new Mesh { name="Runoff and pools", hideFlags=HideFlags.DontSave };
            mesh.MarkDynamic();
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            display = child.AddComponent<MeshRenderer>();
            display.enabled = false;
            display.sharedMaterial = owner.GetComponent<MeshRenderer>().sharedMaterial;
            display.shadowCastingMode = ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetFloat("_Runoff",1);
            display.SetPropertyBlock(block);
            vertices = new NativeList<Vertex>(8192,Allocator.Persistent);
            indices = new NativeList<int>(12288,Allocator.Persistent);
            shared = new NativeList<int>(4096,Allocator.Persistent);
            var area = owner.GetComponent<MeshFilter>().sharedMesh.bounds;
            foreach (var section in owner.terrain)
                if (section && section.sharedMesh) area.Encapsulate(section.sharedMesh.bounds);
            area.Expand(8);
            bounds = area;
        }

        static float Height(in RunoffGrid g,int k,float center)
        {
            float y = g.floor[k]+g.Depth(k);
            return math.abs(y-center)>1.2f ? center:y;
        }

        static int Corner(in RunoffGrid g,int k,int anchor,ref NativeList<int> cache,ref NativeList<Vertex> points)
        {
            int slot = g.address[k];
            if (slot>0 && cache[slot-1]!=0) return cache[slot-1]-1;
            var c = slot>0 ? g.water[slot-1] : default;
            float3 p = g.Point(k);
            float depth = (float)c.depth;
            float top = p.y+depth;
            float3 normal = math.normalize(new float3(
                Height(g,k-1,top)-Height(g,k+1,top),2*g.dx,
                Height(g,k-g.width,top)-Height(g,k+g.width,top)));
            float3 v = g.world.MultiplyVector(new Vector3(c.Velocity.x,0,c.Velocity.y));
            // Never interpolate a dry cliff top into a puddle below it.
            if (slot<=0 && (g.Lip(k,anchor) || g.Lip(anchor,k))) top = g.floor[anchor];
            // Extend a compressed crest along its momentum, releasing
            // it again as the spring rises. Resample the supporting triangle
            // so the stretched nose follows the hill instead of cutting it.
            float compression = math.clamp(c.strain,-depth*.48f,depth*.8f);
            if (slot>0 && math.lengthsq(c.Velocity)>.01f)
            {
                float2 offset = c.Velocity*(.008f+.008f*math.saturate(-compression*18));
                offset *= math.min(1,.28f*g.dx*math.rsqrt(math.max(.000001f,math.lengthsq(offset))));
                if (g.Triangle(p.xz+offset,out var triangle,out var weights) && g.Continuous(triangle))
                {
                    p.xz += offset;
                    top = g.Bed(triangle,weights)+depth;
                }
            }
            p.y = top+compression+.008f;
            int index = points.Length;
            points.Add(new Vertex { p=p, normal=normal, flow=new float4(v.xz,depth,c.foam) });
            if (slot>0) cache[slot-1] = index+1;
            return index;
        }

        static void Quad(ref NativeList<int> faces,int a,int b,int c,int d)
        {
            faces.Add(a);
            faces.Add(b);
            faces.Add(c);
            faces.Add(c);
            faces.Add(b);
            faces.Add(d);
        }

        [BurstCompile]
        static void Build(in RunoffGrid g,in float3 focus,ref NativeList<Vertex> points,
                          ref NativeList<int> faces,ref NativeList<int> cache)
        {
            points.Clear();
            faces.Clear();
            cache.Clear();
            cache.Resize(g.water.Length,NativeArrayOptions.ClearMemory);
            for (int i=0;i<g.water.Length;i++)
            {
                var c = g.water[i];
                int k = c.key;
                if (c.depth<.001f || math.distancesq(g.Point(k),focus)>110*110) continue;
                // Each wet corner can see four quads. The first wet corner
                // in index order owns the quad, including its dry fringe.
                for (int z=-1;z<=0;z++)
                for (int x=-1;x<=0;x++)
                {
                    int a = k+x+z*g.width;
                    int b = a+g.width;
                    if ((a<k && g.Depth(a)>=.001f) || (a+1<k && g.Depth(a+1)>=.001f)
                        || (b<k && g.Depth(b)>=.001f)) continue;
                    Quad(ref faces,Corner(g,a,k,ref cache,ref points),Corner(g,b,k,ref cache,ref points),
                         Corner(g,a+1,k,ref cache,ref points),Corner(g,b+1,k,ref cache,ref points));
                }
            }

            // A falling slug lengthens with speed. Its width contracts as
            // the separation of its leading and trailing cross sections grows.
            for (int i=0;i<g.falls.Length;i++)
            {
                var f = g.falls[i];
                if (f.volume<.000005 || math.distancesq(f.start,focus)>110*110) continue;
                float3 end = g.Point(f.key);
                end.y += g.Depth(f.key);
                float t = math.saturate(f.age/f.duration);
                float back = math.max(0,(f.age-RunoffGrid.Step)/f.duration);
                float3 a = math.lerp(f.start,end,back*back);
                float3 b = math.lerp(f.start,end,t*t);
                a.y += .035f;
                b.y -= .035f;
                float radius = math.clamp(math.sqrt((float)f.volume/(math.PI*math.distance(a,b))),.018f,.22f);
                float3 velocity = g.world.MultiplyVector(new Vector3(f.velocity.x,0,f.velocity.y));
                float4 flow = new float4(velocity.xz,radius*2,.32f+.48f*t);
                int start = points.Length;
                for (int j=0;j<=6;j++)
                {
                    math.sincos(j*(math.PI/3),out float s,out float co);
                    float3 n = new float3(co,0,-s);
                    int edge = start+(j-1)*2;
                    if (j>0) Quad(ref faces,edge,edge+1,edge+2,edge+3);
                    points.Add(new Vertex { p=a+n*radius, normal=n, flow=flow });
                    points.Add(new Vertex { p=b+n*radius*.88f, normal=n, flow=flow });
                }
            }
        }

        public void Draw(ref RunoffGrid grid,Vector3 observer)
        {
            if (grid.water.Length==0 && grid.falls.Length==0)
            {
                if (display.enabled) display.enabled = false;
                return;
            }
            Build(grid,grid.local.MultiplyPoint3x4(observer),ref vertices,ref indices,ref shared);
            display.enabled = vertices.Length>0;
            if (!display.enabled) return;
            if (vertices.Length>mesh.vertexCount || indices.Length>indexCapacity)
            {
                mesh.SetVertexBufferParams(vertices.Capacity,layout);
                indexCapacity = indices.Capacity;
                mesh.SetIndexBufferParams(indexCapacity,IndexFormat.UInt32);
                mesh.subMeshCount = 1;
                mesh.bounds = bounds;
            }
            mesh.SetVertexBufferData(vertices.AsArray(),0,0,vertices.Length,0,Stream);
            mesh.SetIndexBufferData(indices.AsArray(),0,0,indices.Length,Stream);
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,indices.Length) {
                vertexCount=vertices.Length, bounds=bounds
            },Stream);
        }

        public void Dispose()
        {
            if (vertices.IsCreated) vertices.Dispose();
            if (indices.IsCreated) indices.Dispose();
            if (shared.IsCreated) shared.Dispose();
            if (mesh) Object.Destroy(mesh);
            if (display) Object.Destroy(display.gameObject);
        }
    }
}
