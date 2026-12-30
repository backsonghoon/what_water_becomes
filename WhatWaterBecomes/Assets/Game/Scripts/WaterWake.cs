using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // Signed ripples live only around recent contacts, in fixed course coordinates.
    // Unrelated splashes can overlap or outlive the collider that caused them.
    internal sealed class WaterWake
    {
        const float Cell = WaterTerrain.Cell, Step = 1f/60;
        // Propagation speed matches the old footfall waves. This is a
        // damped visual pulse and never changes the ground or the player.
        const float Speed = 2.1f;
        const float Courant2 = Speed*Speed*Step*Step/(Cell*Cell);
        static readonly float Loss = Mathf.Exp(-1.32f*Step);
        static readonly float FoamLoss = Mathf.Exp(-2.28f*Step);

        sealed class Surface
        {
            public Grid grid;
            public Buffer output;
            public JobHandle job;
            public NativeReference<int4> bounds = new NativeReference<int4>(Allocator.Persistent);

            public Surface()
            {
                grid.Create();
                output.Create();
            }
        }

        // Only the new active bounds need to be copied back from a worker.
        [BurstCompile(FloatMode=FloatMode.Fast)]
        struct Propagate : IJob
        {
            public Grid grid;
            public Buffer output;
            [ReadOnly] public WaterTerrain terrain;
            public int ticks;
            [WriteOnly] public NativeReference<int4> bounds;

            public void Execute()
            {
                Grid.Advance(ref grid,ticks,ref output,terrain);
                bounds.Value = grid.Bounds;
            }
        }

        [BurstCompile]
        struct Grid
        {
            // Addresses wrap, world positions do not. Leave a dry guard
            // band so a far edge can never feed the opposite side.
            const int pitch = 256, mask = pitch-1;
            NativeArray<float3> now, predicted; // displacement, vertical speed * dt, foam
            NativeArray<Row> rows;

            // A long stroke can leave widely separated patches in one grid.
            // Track inclusive starts and exclusive ends in world coordinates.
            struct Span
            {
                public int first, end;
                public bool Empty => first>=end;

                public void Include(int x)
                {
                    if (Empty) { first = x; end = x+1; }
                    else { first = Mathf.Min(first,x); end = Mathf.Max(end,x+1); }
                }

                public void Merge(Span other)
                {
                    if (other.Empty) return;
                    if (Empty) this = other;
                    else { first = Mathf.Min(first,other.first); end = Mathf.Max(end,other.end); }
                }
            }

            struct Row
            {
                public Span active, visible;
            }

            int left, right, bottom, top;
            public bool Active => left<=right;
            public int4 Bounds
            {
                get => new int4(left,right,bottom,top);
                set { left=value.x; right=value.y; bottom=value.z; top=value.w; }
            }

            public void Create()
            {
                rows = new NativeArray<Row>(pitch,Allocator.Persistent);
                now = new NativeArray<float3>(pitch*pitch,Allocator.Persistent);
                predicted = new NativeArray<float3>(now.Length,Allocator.Persistent);
                left = 1;
            }

            public void Dispose()
            {
                rows.Dispose();
                now.Dispose();
                predicted.Dispose();
            }

            int At(int x, int z) => (z&mask)*pitch+(x&mask);

            public bool Fits(int x, int z)
            {
                return !Active || (x>right-pitch+22 && x<left+pitch-22 &&
                                   z>top-pitch+22 && z<bottom+pitch-22);
            }

            void Include(int x, int z)
            {
                if (!Active)
                {
                    left = right = x;
                    bottom = top = z;
                    return;
                }
                if (x<left) left = x;
                if (x>right) right = x;
                if (z<bottom) bottom = z;
                if (z>top) top = z;
            }

            // Pair a ridge with a trough. Setting dh/dt = -c dh/ds launches
            // it away from the foot instead of mirroring it under the body.
            public void Displace(Vector3 p, Vector3 side, float amplitude, float width) =>
                AddRidge(ref this,p,side,amplitude,width);

            [BurstCompile]
            static void AddRidge(ref Grid grid, in Vector3 p, in Vector3 side, float amplitude, float width) =>
                grid.Ridge(p,side,amplitude,width);

            void Ridge(Vector3 p, Vector3 side, float amplitude, float width)
            {
                int cx = Mathf.RoundToInt(p.x/Cell), cz = Mathf.RoundToInt(p.z/Cell);
                int x0 = cx-7, x1 = cx+7;
                int z0 = cz-7, z1 = cz+7;
                float inv = 1/width;
                for (int z=z0; z<=z1; z++)
                {
                    float dz = z*Cell-p.z;
                    for (int x=x0; x<=x1; x++)
                    {
                        float dx = x*Cell-p.x;
                        float q = (dx*side.x+dz*side.z)*inv;
                        float u = (dx*side.z-dz*side.x)*4.8f;
                        float r2 = q*q+u*u;
                        if (r2>12) continue;
                        float push = amplitude*Mathf.Exp(-.5f*r2);
                        Inject(x,z,push*(1-q*q),push*(Speed*inv)*q*(3-q*q),push);
                    }
                }
            }

            // A heavy returning drop leaves a small hollow with a raised rim.
            // Its outward ripple is part of the same surface, even after a turn.
            public void Dent(Vector3 p, float radius, float speed) => AddDent(ref this,p,radius,speed);

            [BurstCompile]
            static void AddDent(ref Grid grid, in Vector3 p, float radius, float speed) =>
                grid.Depress(p,radius,speed);

            void Depress(Vector3 p, float radius, float speed)
            {
                int cx = Mathf.RoundToInt(p.x/Cell), cz = Mathf.RoundToInt(p.z/Cell);
                float inv = 1/(.092f+.38f*radius);
                float force = Mathf.Min(.065f,radius*.038f*speed);
                for (int z=cz-5; z<=cz+5; z++)
                    for (int x=cx-5; x<=cx+5; x++)
                    {
                        float dx = (x*Cell-p.x)*inv, dz = (z*Cell-p.z)*inv;
                        float q = .5f*(dx*dx+dz*dz);
                        if (q>6) continue;
                        float push = force*Mathf.Exp(-q);
                        float h = push*(q-1);
                        Inject(x,z,h,h*5,push);
                    }
            }

            void Inject(int x,int z,float height,float speed,float air)
            {
                int i = At(x,z);
                float3 old = now[i];
                now[i] = math.clamp(old+new float3(height,speed*Step,air*2.26f),
                    new float3(-.075f,-.055f,0),new float3(.125f,.055f,1));
                Include(x,z);
                var line = rows[z&mask];
                line.active.Include(x);
                rows[z&mask] = line;
            }

            // The nine-point stencil keeps a circular impact round even
            // when it travels diagonally across a tile boundary.
            float Laplacian(int x,int z,float h)
            {
                int row = (z&mask)*pitch, north = ((z+1)&mask)*pitch, south = ((z-1)&mask)*pitch;
                int west = (x-1)&mask, east = (x+1)&mask, col = x&mask;
                float axial = now[row+west].x+now[row+east].x+now[north+col].x+now[south+col].x;
                float diagonal = now[north+west].x+now[north+east].x+now[south+west].x+now[south+east].x;
                return (4*axial+diagonal-20*h)*(1f/6);
            }

            [BurstCompile(FloatMode=FloatMode.Fast)]
            public static void Advance(ref Grid grid,int ticks,ref Buffer output,in WaterTerrain terrain)
            {
                for (int i=0;i<ticks && grid.Active;i++) grid.Integrate();
                output.Clear();
                if (grid.Active) Append(ref grid,ref output,terrain);
            }

            void Integrate()
            {
                int dx = right-left<pitch-6 ? 1:0;
                int dz = top-bottom<pitch-6 ? 1:0;
                int x0 = left-dx, x1 = right+dx, z0 = bottom-dz, z1 = top+dz;
                left = int.MaxValue;
                right = int.MinValue;
                Span previous = default;
                for (int z=z0;z<=z1;z++)
                {
                    var range = previous;
                    previous = rows[z&mask].active;
                    range.Merge(previous);
                    range.Merge(rows[(z+1)&mask].active);
                    if (range.Empty) continue;
                    range.first = math.max(x0,range.first-1);
                    range.end = math.min(x1+1,range.end+1);
                    rows[z&mask] = new Row { active=range };
                    for (int x=range.first;x<range.end;x++)
                    {
                        int i = At(x,z);
                        var q = now[i];
                        float lap = Laplacian(x,z,q.x);
                        float v = Loss*(q.y+Courant2*lap);
                        float h = (q.x+v)*Loss;
                        float foam = math.max(FoamLoss*q.z,math.saturate(-lap*3.9f-.025f));
                        predicted[i] = new float3(h,v,foam);
                    }
                }
                for (int z=z0;z<=z1;z++)
                {
                    var span = rows[z&mask].active;
                    Row live = default;
                    for (int x=span.first;x<span.end;x++)
                    {
                        int k = At(x,z);
                        var next = predicted[k];
                        // Sleep the submillimetre tail after it has lost
                        // both its height and its remaining momentum.
                        float energy = math.abs(next.x)+math.abs(next.y)*2.4f;
                        if (energy<.0012f) next.xy *= .96f;
                        bool weak = energy<.00027f && next.z<.004f;
                        now[k] = weak ? default:next;
                        if (!weak) live.active.Include(x);
                        if (Visible(next)) live.visible.Include(x);
                    }
                    rows[z&mask] = live;
                    if (live.active.Empty) continue;
                    Include(live.active.first,z);
                    Include(live.active.end-1,z);
                }
            }

            static bool Visible(float3 value) => math.abs(value.x)+.04f*value.z>.00115f;

            int Vertex(ref Buffer mesh,in WaterTerrain terrain,int x,int z,int slot)
            {
                int index = mesh.indices[slot];
                if (index!=0) return index-1;
                var wave = now[At(x,z)];
                float sx = (now[At(x+1,z)].x-now[At(x-1,z)].x)*(.5f/Cell);
                float sz = (now[At(x,z+1)].x-now[At(x,z-1)].x)*(.5f/Cell);
                float y = terrain.Sample(x*Cell,z*Cell,out var normal);
                float h = wave.x*math.rsqrt(1+12*wave.x*wave.x);
                int vertex = mesh.vertices.Length;
                mesh.vertices.Add(new Ripple {
                    position = new Vector3(x*Cell,y+.011f+math.max(0,h),z*Cell),
                    normal = normal.normalized,
                    signal = new Vector2(h,wave.z),
                    slope = new Vector2(sx,sz)
                });
                mesh.indices[slot] = vertex+1;
                return vertex;
            }

            // Share vertices between adjacent crests. A row of empty
            // cells emits no geometry, including the interior of a ring.
            static void Append(ref Grid grid,ref Buffer mesh,in WaterTerrain terrain)
            {
                const int stride = pitch+2;
                int low = 0, high = stride;
                for (int i=0;i<stride;i++) mesh.indices[i] = 0;
                for (int z=grid.bottom-1;z<=grid.top;z++)
                {
                    for (int i=0;i<grid.right-grid.left+3;i++) mesh.indices[high+i] = 0;
                    var span = grid.rows[z&mask].visible;
                    span.Merge(grid.rows[(z+1)&mask].visible);
                    bool prev = false;
                    for (int x=span.first-1;!span.Empty && x<span.end;x++)
                    {
                        bool here = Visible(grid.now[grid.At(x+1,z)]) || Visible(grid.now[grid.At(x+1,z+1)]);
                        if (prev || here)
                        {
                            int j = x-grid.left+1;
                            int a = grid.Vertex(ref mesh,terrain,x,z,low+j);
                            int b = grid.Vertex(ref mesh,terrain,x+1,z,low+j+1);
                            int c = grid.Vertex(ref mesh,terrain,x,z+1,high+j);
                            int d = grid.Vertex(ref mesh,terrain,x+1,z+1,high+j+1);
                            mesh.faces.Add(new Quad { first=new int3(a,c,b), second=new int3(b,c,d) });
                        }
                        prev = here;
                    }
                    low = high;
                    high = stride-low;
                }
            }

            public const int RowSlots = 2*(pitch+2);
        }

        // Each patch writes its own interleaved vertices and paired triangles.
        // Keep the same stream layout when uploading the joined mesh.
        struct Ripple
        {
            public Vector3 position, normal;
            public Vector2 signal, slope;
        }

        struct Quad
        {
            public int3 first, second;
        }

        // Keep renderer metadata out of the static initializer Burst uses for the solver.
        readonly VertexAttributeDescriptor[] layout = {
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,2)
        };

        [BurstCompile]
        struct Buffer
        {
            public NativeList<Ripple> vertices;
            public NativeList<Quad> faces;
            public NativeArray<int> indices;

            public void Create()
            {
                const int size = 2048;
                vertices = new NativeList<Ripple>(size,Allocator.Persistent);
                faces = new NativeList<Quad>(size,Allocator.Persistent);
                indices = new NativeArray<int>(Grid.RowSlots,Allocator.Persistent);
            }

            public void Clear()
            {
                vertices.Clear();
                faces.Clear();
            }

            // Append once per patch, keeping a single draw even during a spin.
            [BurstCompile]
            public static void Join(ref Buffer target,in Buffer source)
            {
                int offset = target.vertices.Length;
                target.vertices.AddRange(source.vertices.AsArray());
                int start = target.faces.Length;
                var patches = source.faces.AsArray();
                target.faces.ResizeUninitialized(start+patches.Length);
                var faces = target.faces.AsArray();
                for (int i=0;i<patches.Length;i++)
                {
                    var q = patches[i];
                    q.first += offset;
                    q.second += offset;
                    faces[start+i] = q;
                }
            }

            public void Dispose()
            {
                vertices.Dispose();
                faces.Dispose();
                indices.Dispose();
            }
        }

        readonly List<Surface> surfaces = new List<Surface>(4);
        public readonly WaterTerrain Terrain;
        readonly WaterSplash spray;
        readonly MeshRenderer display;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        float remainder, distance, nextFleck, nextScatter;
        public bool Active { get; private set; }

        public WaterWake(WaterSplash owner,Material water,Transform course)
        {
            spray = owner;
            Terrain = new WaterTerrain(course);
            var root = new GameObject("Bow wake") { layer = owner.gameObject.layer };
            root.transform.SetParent(owner.transform,false);
            if (course) root.transform.SetPositionAndRotation(course.position,course.rotation);
            display = root.AddComponent<MeshRenderer>();
            display.enabled = false;
            display.sharedMaterial = water;
            display.shadowCastingMode = ShadowCastingMode.Off;
            properties.SetFloat("_Spray",2);
            mesh = new Mesh { name="Contact ripples", hideFlags=HideFlags.DontSave, indexFormat=IndexFormat.UInt32 };
            mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        // A spinning jet can briefly touch many distant patches. Release the
        // extras once all waves have settled, keeping a small reusable pool.
        void TrimPatches(int keep)
        {
            while (surfaces.Count>keep)
            {
                var surface = surfaces[^1];
                surface.job.Complete();
                surface.bounds.Dispose();
                surface.grid.Dispose();
                surface.output.Dispose();
                surfaces.RemoveAt(surfaces.Count-1);
            }
        }

        public void Dispose()
        {
            TrimPatches(0);
            Terrain.Dispose();
            if (mesh) Object.Destroy(mesh);
        }

        Surface PatchAt(Vector3 p)
        {
            int x = Mathf.RoundToInt(p.x/Cell), z = Mathf.RoundToInt(p.z/Cell);
            Surface free = null;
            Active = true;
            foreach (var surface in surfaces)
            {
                if (!surface.grid.Fits(x,z)) continue;
                if (surface.grid.Active) return surface;
                free = surface;
            }
            if (free!=null) return free;
            free = new Surface();
            surfaces.Add(free);
            return free;
        }

        // Contact is measured at the animated sole. The two thresholds keep
        // a planted foot from splashing again as the ankle rocks in place.
        public bool FootContact(ref Vector3 sole,bool planted)
        {
            float y = Terrain.Height(sole);
            float gap = sole.y-y;
            if (gap>(planted ? .19f:.145f) || gap<-.42f) return false;
            sole.y = y;
            return true;
        }

        public void StepIn(Vector3 sole,Vector3 stride,int side)
        {
            var forward = stride.normalized;
            var lateral = Vector3.Cross(Vector3.up,forward)*side;
            float force = stride.magnitude;
            var local = Terrain.Local(sole);
            var surface = PatchAt(local);
            var outward = Terrain.Direction(lateral);
            surface.grid.Dent(local,.19f,8*force);
            surface.grid.Displace(local+outward*.23f,outward,.058f*force,.15f);
            for (int j=0;j<12;j++)
            {
                var dir = (lateral+forward*spray.Range(-1.1f,1.35f)).normalized;
                var release = dir*spray.Range(.05f,.3f)+Vector3.up*.035f;
                float size = spray.Range(.033f,.079f);
                float lift = spray.Range(3.2f,6.6f)-size*17;
                var kick = dir*spray.Range(2,4.2f)+Vector3.up*lift+forward*.48f;
                spray.WakeBead(sole+release,kick*force,sole.y,size,release);
            }
        }

        // Half a ring at a wall, a full ring for a landing. Both interfere
        // with the wake already travelling along the ground.
        public void Impulse(Vector3 point,float force,Vector3 normal=default)
        {
            var local = Terrain.Local(point);
            var surface = PatchAt(local);
            float phase = point.x*3.14f+point.z*5.71f;
            const int sectors = 30;
            force = Mathf.Clamp(force,.12f,1.28f);
            float radius = .54f+.22f*force;
            surface.grid.Dent(local,.39f,4.2f*force);
            for (int i=0;i<sectors;i++)
            {
                float a = 2*Mathf.PI*i/sectors;
                var dir = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float alignment = normal==Vector3.zero ? 1:Vector3.Dot(dir,normal);
                if (alignment<=0) continue;
                float surge = 1+.13f*Mathf.Sin(3*a+phase)+.11f*Mathf.Cos(7*a-phase);
                float strength = .052f*force*(.46f+.54f*alignment)*surge;
                var rim = point+dir*(radius+.25f*(surge-1));
                surface.grid.Displace(Terrain.Local(rim),Terrain.Direction(dir),strength,.195f);
                if ((i&1)!=0 || force<.32f) continue;
                float size = (.059f+.034f*force)*(.84f+.16f*surge);
                float ground = Terrain.Height(rim);
                rim.y = ground+.051f;
                var speed = dir*((1.65f+force*2.7f)*surge)+Vector3.up*((2+force*3.1f)*surge);
                spray.WakeBead(rim,speed,ground,size,rim-point);
            }
        }

        public void Drop(RaycastHit hit,float radius,float speed)
        {
            if (radius<.062f || speed<.5f || hit.normal.y<.35f) return;
            Return(hit.point,radius,speed);
        }

        public void Return(Vector3 point,float radius,float speed)
        {
            var local = Terrain.Local(point);
            PatchAt(local).grid.Dent(local,radius,speed);
        }

        public void Scatter(Vector3 ground,Vector3 carried,float force,int count)
        {
            for (int j=0;j<count;j++)
            {
                float angle = spray.Range(0,Mathf.PI*2);
                var dir = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                float radius = spray.Range(.028f,.094f)*(1+.19f*force);
                var release = dir*spray.Range(.09f,.63f)+Vector3.up*spray.Range(.08f,.28f);
                var v = dir*spray.Range(.66f,3.1f)*(1+.51f*force)
                      + Vector3.ClampMagnitude(carried,9)*spray.Range(-.25f,.19f);
                v.y = spray.Range(1.5f,4.8f)*(.77f+.53f*force);
                spray.WakeBead(ground+release,v,ground.y,radius,release);
            }
        }

        public void Push(Vector3 ground,Vector3 velocity,bool dashing,float dt)
        {
            float speed = velocity.magnitude;
            if (speed<=.01f) return;
            float run = Mathf.Clamp01(speed/4);
            float rush = Mathf.InverseLerp(6,25,speed);
            var forward = velocity/speed;
            var right = Vector3.Cross(Vector3.up,forward);
            float travel = speed*dt;
            int steps = Mathf.Max(1,Mathf.CeilToInt(travel/Cell));
            float interval = travel/steps;
            float pressure = (.046f+.069f*run+.043f*rush)*interval/.52f;
            for (int j=0;j<steps;j++)
            {
                float back = (steps-j-.5f)*interval;
                var at = ground-forward*back;
                distance += interval;
                at.y = Terrain.Height(at);
                var patch = PatchAt(Terrain.Local(at));
                nextFleck -= interval;
                nextScatter -= interval;
                if (nextScatter<=0)
                {
                    Scatter(at,velocity,.24f+.52f*rush,Mathf.RoundToInt(spray.Range(1,dashing?6:4)));
                    nextScatter = spray.Range(.13f,.58f)*(dashing?.65f:1);
                }
                for (int sign=-1;sign<=1;sign+=2)
                {
                    var side = right*sign;
                    float swell = Mathf.Sin(3.72f*distance+sign*1.83f);
                    float chop = Mathf.Sin(8.91f*distance+sign*3.76f);
                    float offset = .68f+.12f*rush+.073f*swell+.036f*chop;
                    var source = at+forward*(.14f+.047f*chop)+side*offset;
                    float pulse = 1+.24f*swell+.15f*chop+.11f*Mathf.Cos(14*distance+sign);
                    patch.grid.Displace(Terrain.Local(source),Terrain.Direction(side),pressure*pulse,.177f);
                    float wash = Mathf.Max(0,.53f-.52f*swell+.31f*chop);
                    if (wash>.08f && offset>.42f)
                    {
                        var aft = at-forward*(.48f+.22f*rush)+side*(offset*.72f);
                        patch.grid.Displace(Terrain.Local(aft),Terrain.Direction((side-.32f*forward).normalized),
                                            pressure*.47f*wash,.16f);
                    }
                    if (nextFleck>0 || spray.Range(0,1)>.84f) continue;
                    source.y = Terrain.Height(source);
                    int count = dashing ? WaterSplash.DashDensity:1;
                    for (int k=0;k<count;k++)
                    {
                        var kick = side*spray.Range(.81f,2.45f)+forward*spray.Range(-.39f,.98f);
                        kick.y = spray.Range(1.62f,3.26f)+1.23f*rush;
                        float size = spray.Range(.025f,.063f);
                        spray.WakeBead(source+Vector3.up*.061f,kick,source.y,size,source-at);
                    }
                }
                if (nextFleck<=0) nextFleck = spray.Range(.071f,.16f)*(1+.73f*rush);
            }
        }

        Surface StepWaves(int ticks)
        {
            // Run one patch directly, including the common single-impact case.
            Surface first = null;
            bool parallel = false;
            foreach (var surface in surfaces)
            {
                if (!surface.grid.Active) continue;
                if (first==null) { first = surface; continue; }
                surface.job = new Propagate {
                    grid=surface.grid, output=surface.output, terrain=Terrain, ticks=ticks, bounds=surface.bounds
                }.Schedule();
                parallel = true;
            }

            Active = false;
            if (first==null) return null;
            if (parallel) JobHandle.ScheduleBatchedJobs();
            Grid.Advance(ref first.grid,ticks,ref first.output,Terrain);
            Active = first.grid.Active;
            if (!parallel) return first;
            foreach (var surface in surfaces)
            {
                if (surface==first || !surface.grid.Active) continue;
                surface.job.Complete();
                surface.grid.Bounds = surface.bounds.Value;
                Active |= surface.grid.Active;
                if (surface.output.faces.Length>0) Buffer.Join(ref first.output,surface.output);
            }
            return first;
        }

        public void Advance(float dt,float clock)
        {
            if (!Active && !display.enabled) return;
            remainder += dt;
            if (remainder<Step && display.enabled) return;
            int ticks = 0;
            while (remainder>=Step) { remainder -= Step; ticks++; }
            var first = StepWaves(ticks);
            mesh.Clear();
            display.enabled = Active && first.output.faces.Length>0;
            if (!Active) TrimPatches(4);
            if (!display.enabled) return;

            var vertices = first.output.vertices.AsArray();
            mesh.SetVertexBufferParams(vertices.Length,layout);
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            var indices = first.output.faces.AsArray().Reinterpret<int>(6*sizeof(int));
            mesh.SetIndices(indices,MeshTopology.Triangles,0);
            // The raw vertex upload leaves the overall culling bounds stale.
            // SetIndices already calculated the bounds of our only submesh.
            mesh.bounds = mesh.GetSubMesh(0).bounds;
            properties.SetFloat("_Clock",clock);
            display.SetPropertyBlock(properties);
        }
    }
}
