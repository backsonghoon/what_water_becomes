using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = Unity.Mathematics.Random;

namespace WhatWaterBecomes
{
    // Passive particles expose the direction of the computed current.
    // Each has a short fading tail, clipped against wet cells before draw.
    [BurstCompile]
    internal sealed class RiverFoam : System.IDisposable
    {
        const int Count = 1920;
        const int Segments = 4;
        const int Points = (Segments+1)*2, Indices = Segments*6;
        struct Trace
        {
            public float3 p;
            public float2 heading;
            public float age, life, seed;
        }
        NativeArray<Trace> foam;
        NativeArray<float3> sites;
        struct Vertex
        {
            public Vector3 point;
            public Vector4 shape;
        }
        const MeshUpdateFlags Stream = MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;
        NativeArray<Vertex> vertices;
        readonly Bounds bounds;
        readonly WaterTerrain bed;
        readonly NativeArray<float4> current;
        readonly Mesh mesh;
        readonly MeshRenderer display;
        Random random = new Random(106231);

        public RiverFoam(ValleyRiver owner,WaterTerrain terrain,RiverFlow flow,Vector3[] vertices)
        {
            bed = terrain;
            current = flow.current;
            sites = new NativeArray<float3>(vertices.Length,Allocator.Persistent);
            foam = new NativeArray<Trace>(Count,Allocator.Persistent);
            this.vertices = new NativeArray<Vertex>(Count*Points,Allocator.Persistent);
            for (int i=0;i<vertices.Length;i++) sites[i] = owner.transform.TransformPoint(vertices[i]);
            using var scratch = new NativeArray<ushort>(Count*Indices,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
            var indices = scratch;
            for (int i=0;i<Count*Segments;i++)
            {
                int first = (i/Segments)*Points+2*(i%Segments);
                int k = i*6;
                indices[k] = (ushort)first; indices[k+1] = (ushort)(first+1);
                indices[k+2] = (ushort)(first+2); indices[k+3] = (ushort)(first+2);
                indices[k+4] = (ushort)(first+1); indices[k+5] = (ushort)(first+3);
            }
            var child = new GameObject("Surface currents") { layer=owner.gameObject.layer };
            child.transform.SetParent(owner.transform,false);
            mesh = new Mesh { name="Drifting foam", hideFlags=HideFlags.DontSave };
            mesh.MarkDynamic();
            bounds = owner.GetComponent<MeshFilter>().sharedMesh.bounds;
            mesh.SetVertexBufferParams(Count*Points,
                new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,4));
            mesh.SetIndexBufferParams(indices.Length,IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices,0,0,indices.Length,Stream);
            mesh.subMeshCount = 1;
            mesh.bounds = bounds;
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            display = child.AddComponent<MeshRenderer>();
            display.sharedMaterial = owner.foamMaterial;
            display.shadowCastingMode = ShadowCastingMode.Off;
        }

        // A streak may curl along a bank, but may never span a dry bar.
        static bool Sample(in WaterTerrain terrain,float3 point,out WaterTerrain.Sample s)
        {
            s = terrain.Read((Vector3)point);
            return s.mm>=42 && math.abs((float)s.stage-point.y)<.29f;
        }

        [BurstCompile(FloatMode=FloatMode.Fast)]
        static int Move(in WaterTerrain bed, in NativeArray<float4> flow, in NativeArray<float3> origins,
                        ref NativeArray<Trace> traces, ref NativeArray<Vertex> vertices,
                        ref Random rng, in Matrix4x4 local,
                        in float3 focus,float dt)
        {
            int visible = 0;
            for (int i=0;i<traces.Length;i++)
            {
                var a = traces[i];
                a.age += dt;
                if (a.age>=a.life)
                {
                    a.p = origins[rng.NextInt(origins.Length)];
                    a.p.xz += rng.NextFloat2(-.38f,.38f);
                    a.age = 0;
                    a.seed = rng.NextFloat();
                    a.life = 1.52f+2.73f*a.seed;
                    a.heading = 0;
                }
                if (!Sample(bed,a.p,out var cell))
                {
                    traces[i] = default;
                    continue;
                }
                var q = flow[cell.node];
                a.p.xz += q.xy*dt;
                a.p.y = cell.stage;
                a.heading = math.lerp(a.heading,q.xy,math.min(1,dt*6.6f));
                traces[i] = a;
                if (math.distancesq(a.p,focus)>105*105) continue;
                float speed = math.length(a.heading);
                if (speed<.07f) continue;
                float2 tangent = a.heading/speed;
                float fade = math.saturate(math.min(a.age,a.life-a.age)*2.4f);
                float strength = (.09f+.11f*a.seed+.26f*math.saturate(speed*.71f)+.34f*q.w)*fade;
                float spacing = (.11f+.395f*speed)*(.4f+.67f*a.seed)/Segments;
                float width = (.018f+.024f*a.seed+.036f*q.w)*fade;
                int start = visible*Points;
                bool onSurface = true;
                // March back up the streamline, following the local level
                // and turning the ribbon around bends. Stop on exposed bars.
                float3 p = a.p;
                for (int j=0;j<=Segments;j++)
                {
                    float u = (float)j/Segments;
                    if (!Sample(bed,p,out var s)) { onSurface=false; break; }
                    var localFlow = flow[s.node];
                    tangent = math.normalizesafe(math.lerp(tangent*speed,localFlow.xy,.37f),tangent);
                    float2 across = new float2(-tangent.y,tangent.x);
                    p.y = (float)s.stage+localFlow.z+.011f;
                    float2 side = across*(width*(.23f+3.08f*u*(1-u)));
                    int k = start+2*j;
                    vertices[k] = new Vertex {
                        point = local.MultiplyPoint3x4(p-new float3(side.x,0,side.y)),
                        shape = new Vector4(-1,u,a.seed,strength)
                    };
                    vertices[k+1] = new Vertex {
                        point = local.MultiplyPoint3x4(p+new float3(side.x,0,side.y)),
                        shape = new Vector4(1,u,a.seed,strength)
                    };
                    p.xz -= spacing*(tangent+across*((a.seed-.5f)*.37f*u));
                }
                if (onSurface) visible++;
            }
            return visible;
        }

        public void Advance(float dt,Vector3 center)
        {
            int shown = Move(bed,current,sites,ref foam,ref vertices,ref random,
                             display.transform.worldToLocalMatrix,(float3)center,dt);
            display.enabled = shown>0;
            if (shown==0) return;
            mesh.SetVertexBufferData(vertices,0,0,shown*Points,0,Stream);
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,shown*Indices) {
                vertexCount=shown*Points, bounds=bounds
            },Stream);
        }

        public void Dispose()
        {
            if (foam.IsCreated) foam.Dispose();
            if (sites.IsCreated) sites.Dispose();
            if (vertices.IsCreated) vertices.Dispose();
            if (mesh) Object.Destroy(mesh);
            if (display) Object.Destroy(display.gameObject);
        }
    }
}
