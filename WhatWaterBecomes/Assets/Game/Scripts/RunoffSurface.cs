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
            public float4 face; // signed depth, short-wave elevation and its world gradient
            public float lake; // visual transition across the receiving bank
        }

        const float FilmOffset = .009f;
        const MeshUpdateFlags Stream = MeshUpdateFlags.DontRecalculateBounds |
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;
        readonly Mesh mesh;
        readonly MeshRenderer display;
        readonly Bounds bounds;
        int indexCapacity;
        const int Window = 384;
        const float DryTime = 7.5f;
        NativeArray<float> dampUntil;
        Texture2D wetness;
        float nextPrint, lastWet = -DryTime;
        static readonly int WetWindow = Shader.PropertyToID("_WetWindow");
        static readonly int WetMap = Shader.PropertyToID("_RunoffWetness");
        readonly VertexAttributeDescriptor[] layout = {
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2,VertexAttributeFormat.Float32,1)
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

        static float Level(in RunoffGrid g,in WaterTerrain lake,int k)
        {
            // The last vertex of a draining sheet meets the receiving
            // waterline. Its volume already belongs to the lake.
            if (g.address[k]>=0) return g.Top(k);
            var sample = lake.Read(g.world.MultiplyPoint3x4(g.Point(k)));
            return math.max(g.floor[k],lake.Level(sample)-g.world.m13);
        }

        static float Lift(in RunoffGrid g,int k)
        {
            int slot = g.address[k];
            return slot>0 ? g.water[slot-1].strain : 0;
        }

        static float Height(in RunoffGrid g,in WaterTerrain lake,int k,float center)
        {
            if (g.floor[k]==RunoffGrid.Outside) return center;
            float y = Level(g,lake,k);
            return math.abs(y-center)>1.2f ? center:y;
        }

        static int Corner(in RunoffGrid g,in WaterTerrain lake,int k,int anchor,ref NativeList<int> cache,ref NativeList<Vertex> points)
        {
            int slot = g.address[k];
            if (slot>0 && cache[slot-1]!=0) return cache[slot-1]-1;
            var c = slot>0 ? g.water[slot-1] : default;
            float3 p = g.Point(k);
            float depth = (float)c.depth;
            float top = Level(g,lake,k);
            float3 normal = math.normalize(new float3(
                Height(g,lake,k-1,top)-Height(g,lake,k+1,top),2*g.dx,
                Height(g,lake,k-g.width,top)-Height(g,lake,k+g.width,top)));
            // Reconstruct a shared slope at each corner. A face derivative
            // would break the reflected highlights at every diagonal.
            float3 gradient = g.world.MultiplyVector(new Vector3(
                Lift(g,k+1)-Lift(g,k-1),0,Lift(g,k+g.width)-Lift(g,k-g.width)))/(2*g.dx);
            bool shore = g.address[k-1]<0 || g.address[k+1]<0 ||
                         g.address[k-g.width]<0 || g.address[k+g.width]<0;
            float3 v = g.world.MultiplyVector(new Vector3(c.Velocity.x,0,c.Velocity.y));
            // Every third vertex is a terrain vertex. Do not move the
            // intervening vertices sideways across a ridge. The two sets
            // of triangles now coincide exactly, including at patch seams.
            // Keep the optical skin separate from the conserved column.
            if (slot<=0 && (g.floor[k]==RunoffGrid.Outside || g.Lip(k,anchor) || g.Lip(anchor,k)))
                top = g.floor[anchor];
            p.y = top + FilmOffset;
            int index = points.Length;
            points.Add(new Vertex { p=p, normal=normal, flow=new float4(v.xz,depth,c.foam),
                face=new float4(top-g.floor[k],c.strain,gradient.xz), lake=slot<0 ? 1 : shore ? .36f:0 });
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
        static void Build(in RunoffGrid g,in WaterTerrain lake,in float3 focus,ref NativeList<Vertex> points,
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
                    Quad(ref faces,Corner(g,lake,a,k,ref cache,ref points),Corner(g,lake,b,k,ref cache,ref points),
                         Corner(g,lake,a+1,k,ref cache,ref points),Corner(g,lake,b+1,k,ref cache,ref points));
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
                    points.Add(new Vertex { p=a+n*radius, normal=n, flow=flow, face=new float4(flow.z,0,0,0) });
                    points.Add(new Vertex { p=b+n*radius*.88f, normal=n, flow=flow, face=new float4(flow.z,0,0,0) });
                }
            }
        }

        // Leave a dark, glossy damp path after the film drains. Store
        // expiry times in course space so walking away cannot erase it.
        // This is a material property only and never removes fluid.
        [BurstCompile]
        static void Tracks(in RunoffGrid g,ref NativeArray<float> expiry,ref NativeArray<byte> texels,
                           int center,float time)
        {
            for (int i=0;i<g.water.Length;i++)
            {
                var c = g.water[i];
                float moisture = math.sqrt(math.saturate((float)c.depth/.009f));
                expiry[c.key] = math.max(expiry[c.key],time+DryTime*moisture);
            }
            int2 origin = new int2(center%g.width,center/g.width)-Window/2;
            for (int z=0;z<Window;z++)
            for (int x=0;x<Window;x++)
            {
                int2 p = origin+new int2(x,z);
                // A porous bank darkens gradually across the boundary.
                // Filter time remaining, never the stored water columns.
                float wet = 0;
                if ((uint)(p.x-1)<g.width-2 && (uint)(p.y-1)<g.rows-2)
                {
                    int k = p.y*g.width+p.x;
                    for (int j=-1;j<=1;j++)
                    {
                        int i = k+j*g.width;
                        float row = math.max(0,expiry[i-1]-time)+2*math.max(0,expiry[i]-time)
                                  +math.max(0,expiry[i+1]-time);
                        wet += j==0 ? 2*row:row;
                    }
                }
                texels[z*Window+x] = (byte)(255*math.saturate(wet/(16*DryTime)));
            }
        }

        void WetGround(ref RunoffGrid g,float3 focus)
        {
            float now = Time.time;
            if (g.water.Length>0) lastWet = now;
            if (now-lastWet>=DryTime)
            {
                if (nextPrint>0) Shader.SetGlobalVector(WetWindow,Vector4.zero);
                nextPrint = 0;
                return;
            }
            if (now<nextPrint) return;
            nextPrint = now+.05f;
            if (!wetness)
            {
                dampUntil = new NativeArray<float>(g.floor.Length,Allocator.Persistent);
                wetness = new Texture2D(Window,Window,TextureFormat.R8,false,true) {
                    name="Damp ground", hideFlags=HideFlags.DontSave, filterMode=FilterMode.Bilinear,
                    wrapMode=TextureWrapMode.Clamp
                };
            }
            var texels = wetness.GetRawTextureData<byte>();
            int key = g.Key(focus);
            Tracks(g,ref dampUntil,ref texels,key,now);
            wetness.Apply(false,false);
            var origin = g.Point(key);
            Shader.SetGlobalTexture(WetMap,wetness);
            Shader.SetGlobalVector(WetWindow,new Vector4(origin.x-.5f*g.dx,origin.z-.5f*g.dx,1/(g.dx*Window),0));
        }

        public void Draw(ref RunoffGrid grid,in WaterTerrain lake,Vector3 observer)
        {
            float3 focus = grid.local.MultiplyPoint3x4(observer);
            WetGround(ref grid,focus);
            if (grid.water.Length==0 && grid.falls.Length==0)
            {
                if (display.enabled) display.enabled = false;
                return;
            }
            Build(grid,lake,focus,ref vertices,ref indices,ref shared);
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
            Shader.SetGlobalVector(WetWindow,Vector4.zero);
            if (dampUntil.IsCreated) dampUntil.Dispose();
            if (wetness) Object.Destroy(wetness);
            if (mesh) Object.Destroy(mesh);
            if (display) Object.Destroy(display.gameObject);
        }
    }
}
