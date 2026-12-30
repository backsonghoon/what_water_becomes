using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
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
        int triangleCapacity;
        JobHandle build;
        bool pending, parallel;
        float3 focus;
        const int Window = 256;
        const float DryTime = 7.5f;
        NativeArray<float> dampUntil;
        readonly Texture2D wetness;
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
        NativeList<int2> sites;
        NativeList<int3> triangles;
        NativeList<int> shared;

        public RunoffSurface(ValleyRiver owner,int cellCount)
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
            sites = new NativeList<int2>(8192,Allocator.Persistent);
            triangles = new NativeList<int3>(4096,Allocator.Persistent);
            shared = new NativeList<int>(4096,Allocator.Persistent);
            // Clear the course map at level load, away from the first impact.
            dampUntil = new NativeArray<float>(cellCount,Allocator.Persistent);
            wetness = new Texture2D(Window,Window,TextureFormat.R8,false,true) {
                name="Damp ground", hideFlags=HideFlags.DontSave, filterMode=FilterMode.Bilinear,
                wrapMode=TextureWrapMode.Clamp
            };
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
        static Vertex Sample(in RunoffGrid g,in WaterTerrain lake,int k,int anchor)
        {
            int slot = g.address[k];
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
            return new Vertex { p=p, normal=normal, flow=new float4(v.xz,depth,c.foam),
                face=new float4(top-g.floor[k],c.strain,gradient.xz), lake=slot<0 ? 1 : shore ? .36f:0 };
        }

        [BurstCompile]
        struct SampleSurface : IJobParallelForDefer
        {
            [ReadOnly] public RunoffGrid grid;
            [ReadOnly] public WaterTerrain lake;
            [ReadOnly] public NativeArray<int2> sites;
            [WriteOnly] public NativeArray<Vertex> points;

            public void Execute(int index)
            {
                int2 site = sites[index];
                points[index] = Sample(grid,lake,site.x,site.y);
            }
        }

        [BurstCompile]
        static void SampleSmall(ref SampleSurface job)
        {
            for (int i=0;i<job.sites.Length;i++) job.Execute(i);
        }

        static void Quad(ref NativeList<int3> faces,int a,int b,int c,int d)
        {
            faces.Add(new int3(a,b,c));
            faces.Add(new int3(c,b,d));
        }

        // Read only the bank columns. The river can update its own velocities,
        // levels and inlet buffers while this job prepares the visible quads.
        [BurstCompile]
        struct Topology : IJob
        {
            [ReadOnly] public NativeArray<RunoffGrid.Column> water;
            [ReadOnly] public NativeArray<int> address;
            [ReadOnly] public NativeArray<float> floor;
            public NativeList<int2> sites;
            public NativeList<Vertex> points;
            public NativeList<int3> triangles;
            public NativeList<int> shared;
            public int width;
            public float dx;
            public float2 origin;
            public float3 focus;
            public bool cull;
            public Matrix4x4 clipFromLocal;

            bool Wet(int k)
            {
                int slot = address[k];
                return slot>0 && water[slot-1].depth>=.001f;
            }

            int Corner(int k,int anchor)
            {
                int slot = address[k];
                if (slot>0 && shared[slot-1]!=0) return shared[slot-1]-1;
                sites.Add(new int2(k,anchor));
                if (slot>0) shared[slot-1] = sites.Length;
                return sites.Length-1;
            }

            void Emit(int a,int k)
            {
                int b = a+width;
                Quad(ref triangles,Corner(a,k),Corner(b,k),Corner(a+1,k),Corner(b+1,k));
            }

            public void Execute()
            {
                sites.Clear();
                triangles.Clear();
                shared.Clear();
                shared.Resize(water.Length,NativeArrayOptions.ClearMemory);
                for (int i=0;i<water.Length;i++)
                {
                    var c = water[i];
                    if (c.depth<.001f) continue;
                    int k = c.key;
                    float3 p = new float3(origin.x+(k%width)*dx,floor[k],origin.y+(k/width)*dx);
                    float d2 = math.distancesq(p,focus);
                    if (d2>110*110) continue;
                    // Include a margin for the full quad and camera motion.
                    // Culling affects only rendering, never the water solver.
                    if (cull && d2>8*8)
                    {
                        Vector4 clip = clipFromLocal*new Vector4(p.x,p.y+(float)c.depth,p.z,1);
                        float margin = 1.12f*clip.w+2;
                        if (math.abs(clip.x)>margin || math.abs(clip.y)>margin) continue;
                    }
                    // Only the first wet corner in index order emits a quad.
                    bool left = Wet(k-1);
                    if (!Wet(k-width))
                    {
                        if (!left && !Wet(k-width-1)) Emit(k-width-1,k);
                        if (!Wet(k-width+1)) Emit(k-width,k);
                    }
                    if (!left) Emit(k-1,k);
                    Emit(k,k);
                }
                points.ResizeUninitialized(sites.Length);
            }
        }

        [BurstCompile]
        static void Waterfalls(in RunoffGrid g,in float3 focus,ref NativeList<Vertex> points,ref NativeList<int3> faces)
        {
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

        static float Damp(in NativeArray<float> expiry,int k,int stride,float time)
        {
            return math.max(0,expiry[k-stride]-time)+2*math.max(0,expiry[k]-time)
                  +math.max(0,expiry[k+stride]-time);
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
            int first = math.clamp(1-origin.x,0,Window);
            int end = math.clamp(g.width-1-origin.x,0,Window);
            for (int z=0;z<Window;z++)
            {
                int row = z*Window, y = origin.y+z;
                if ((uint)(y-1)>=g.rows-2 || first>=end)
                {
                    for (int x=0;x<Window;x++) texels[row+x] = 0;
                    continue;
                }
                for (int x=0;x<first;x++) texels[row+x] = 0;
                for (int x=end;x<Window;x++) texels[row+x] = 0;

                // Slide the 1-2-1 filter across the row. Only one column
                // of the nine-tap footprint changes at each pixel.
                int k = y*g.width+origin.x+first;
                float left = Damp(expiry,k-1,g.width,time);
                float mid = Damp(expiry,k,g.width,time);
                for (int x=first;x<end;x++)
                {
                    float right = Damp(expiry,++k,g.width,time);
                    float wet = left+2*mid+right;
                    texels[row+x] = (byte)(255*math.saturate(wet/(16*DryTime)));
                    left = mid;
                    mid = right;
                }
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
            var texels = wetness.GetRawTextureData<byte>();
            int key = g.Key(focus);
            Tracks(g,ref dampUntil,ref texels,key,now);
            wetness.Apply(false,false);
            var origin = g.Point(key);
            Shader.SetGlobalTexture(WetMap,wetness);
            Shader.SetGlobalVector(WetWindow,new Vector4(origin.x-.5f*g.dx,origin.z-.5f*g.dx,1/(g.dx*Window),0));
        }

        public void Prepare(ref RunoffGrid grid,Vector3 observer)
        {
            focus = grid.local.MultiplyPoint3x4(observer);
            if (grid.water.Length==0 && grid.falls.Length==0)
            {
                if (display.enabled) display.enabled = false;
            }
            else
            {
                // Keep small puddles whole as the camera turns. Only large
                // sheets justify clipping the mesh to the current view.
                var view = grid.water.Length>=2048 ? Camera.main : null;
                var job = new Topology {
                    water=grid.water.AsArray(), floor=grid.floor, address=grid.address,
                    sites=sites, points=vertices, triangles=triangles, shared=shared, width=grid.width, dx=grid.dx,
                    origin=grid.Point(0).xz, focus=focus, cull=view!=null,
                    clipFromLocal=view ? view.projectionMatrix*view.worldToCameraMatrix*grid.world : Matrix4x4.zero
                };
                parallel = grid.water.Length>=768;
                if (!parallel) job.Run();
                else
                {
                    build = job.Schedule();
                    JobHandle.ScheduleBatchedJobs();
                }
                pending = true;
            }
            WetGround(ref grid,focus);
        }

        // The river has now published its new stage. The topology job sets
        // both lengths, so the main thread can continue straight to the wake.
        public void Shape(ref RunoffGrid grid,in WaterTerrain lake)
        {
            if (!pending) return;
            var job = new SampleSurface {
                grid=grid, lake=lake,
                sites=parallel ? sites.AsDeferredJobArray() : sites.AsArray(),
                points=parallel ? vertices.AsDeferredJobArray() : vertices.AsArray()
            };
            if (!parallel) SampleSmall(ref job);
            else
            {
                build = job.Schedule(sites,128,build);
                JobHandle.ScheduleBatchedJobs();
            }
        }

        public void Publish(ref RunoffGrid grid)
        {
            if (!pending) return;
            build.Complete();
            pending = false;
            if (grid.falls.Length>0) Waterfalls(grid,focus,ref vertices,ref triangles);
            display.enabled = vertices.Length>0;
            if (!display.enabled) return;
            if (vertices.Length>mesh.vertexCount || triangles.Length>triangleCapacity)
            {
                mesh.SetVertexBufferParams(vertices.Capacity,layout);
                triangleCapacity = triangles.Capacity;
                mesh.SetIndexBufferParams(3*triangleCapacity,IndexFormat.UInt32);
                mesh.subMeshCount = 1;
                mesh.bounds = bounds;
            }
            mesh.SetVertexBufferData(vertices.AsArray(),0,0,vertices.Length,0,Stream);
            var indices = triangles.AsArray().Reinterpret<int>(3*sizeof(int));
            mesh.SetIndexBufferData(indices,0,0,indices.Length,Stream);
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,indices.Length) {
                vertexCount=vertices.Length, bounds=bounds
            },Stream);
        }

        public void Dispose()
        {
            build.Complete();
            if (vertices.IsCreated) vertices.Dispose();
            if (sites.IsCreated) sites.Dispose();
            if (triangles.IsCreated) triangles.Dispose();
            if (shared.IsCreated) shared.Dispose();
            Shader.SetGlobalVector(WetWindow,Vector4.zero);
            if (dampUntil.IsCreated) dampUntil.Dispose();
            if (wetness) Object.Destroy(wetness);
            if (mesh) Object.Destroy(mesh);
            if (display) Object.Destroy(display.gameObject);
        }
    }
}
