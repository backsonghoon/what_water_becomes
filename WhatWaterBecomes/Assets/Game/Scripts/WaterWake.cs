using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace WhatWaterBecomes
{
    // Fine perturbations live on the river, in fixed world coordinates.
    // Unrelated splashes can overlap or outlive the collider that caused them.
    internal sealed class WaterWake
    {
        // With h <= .24 and |u| <= 2.7, the gravity-wave step is <= .417
        // cells and the two-axis upwind step is <= .637 cells at 60 Hz.
        const float Cell = WaterTerrain.Cell, Step = 1f/60;
        // Use the same length and time units as the character's jump.
        const float Gravity = ValleyRiver.Gravity, Depth = WaterTerrain.Depth;
        const float Courant2 = Gravity*Depth*Step*Step/(Cell*Cell);
        static readonly float Speed = Mathf.Sqrt(Gravity*Depth);
        static readonly float Loss = Mathf.Exp(-.48f*Step);
        static readonly float FoamLoss = Mathf.Exp(-1.96f*Step);

        sealed class Surface
        {
            public Grid grid;
            public JobHandle job;
            public NativeReference<int4> bounds = new NativeReference<int4>(Allocator.Persistent);

            public Surface(WaterTerrain terrain, NativeArray<float4> current) =>
                grid = new Grid(terrain,current);
        }

        // Patches share a read-only current but never each other's buffers.
        // Only the new active bounds need to be copied back from a worker.
        [BurstCompile(FloatMode=FloatMode.Fast)]
        struct Propagate : IJob
        {
            public Grid grid;
            public int ticks;
            [WriteOnly] public NativeReference<int4> bounds;

            public void Execute()
            {
                Grid.Advance(ref grid,ticks);
                bounds.Value = grid.Bounds;
            }
        }

        [BurstCompile]
        struct Grid
        {
            // Addresses wrap, world positions do not. Leave a dry guard
            // band so a far edge can never feed the opposite side.
            readonly int pitch, mask;
            [ReadOnly] readonly WaterTerrain terrain;
            [ReadOnly] readonly NativeArray<float4> current;
            NativeArray<float3> now, predicted; // stage perturbation, vertical speed * dt, foam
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
                public Span active;
            }

            int left, right, bottom, top;
            public bool Active => left<=right;
            public int4 Bounds
            {
                get => new int4(left,right,bottom,top);
                set { left=value.x; right=value.y; bottom=value.z; top=value.w; }
            }

            public Grid(WaterTerrain terrain, NativeArray<float4> current)
            {
                this = default;
                this.terrain = terrain;
                this.current = current;
                pitch = 256;
                mask = pitch-1;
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

            // A pressure ridge with a compensating trough has zero net
            // volume on open water. Setting dh/dt = -c dh/ds launches it
            // away from the hull instead of mirroring it under the body.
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
                        Inject(x,z,p.y,push*(1-q*q),push*(Speed*inv)*q*(3-q*q),push);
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
                        Inject(x,z,p.y,h,h*5,push);
                    }
            }

            // A compact pressure pulse launches a displaced rim and an
            // opposing trough. The volume itself enters RiverFlow exactly
            // once. Integrate pressure over arriving mass, not frame count.
            [BurstCompile]
            public static void Impact(ref Grid grid,in Vector3 p,float radius,float strength)
            {
                int cx = Mathf.RoundToInt(p.x/Cell), cz = Mathf.RoundToInt(p.z/Cell);
                // Differentiate a radial displacement, r² exp(-q²/2).
                // Its divergence has a raised outer rim and a compensating
                // trough. The time derivative launches the pair outwards
                // rather than constantly pushing down the point of entry.
                float band = .19f+.12f*radius;
                float front = radius+.21f;
                int span = Mathf.CeilToInt((front+3.75f*band)/Cell);
                for (int z=cz-span;z<=cz+span;z++)
                for (int x=cx-span;x<=cx+span;x++)
                {
                    float dx = x*Cell-p.x, dz = z*Cell-p.z;
                    float r = math.sqrt(dx*dx+dz*dz);
                    float q = (r-front)/band;
                    if (q>3.75f) continue;
                    float w = strength*math.exp(-.5f*q*q);
                    float ridge = q*r/band-2;
                    float speed = (q*ridge-r/band)*(Speed/band);
                    grid.Inject(x,z,p.y,.014f*w*ridge,.014f*w*speed,.079f*w);
                }
            }

            public float Height(int x,int z)
            {
                if (x<left || x>right || z<bottom || z>top) return 0;
                return now[At(x,z)].x;
            }

            void Inject(int x,int z,float level,float height,float speed,float air)
            {
                var cell = terrain.Read(x,z);
                if (cell.mm==0 || Mathf.Abs(level-terrain.Level(cell))>.72f) return;
                int i = At(x,z);
                float weight = math.saturate(cell.Column*9);
                float3 old = now[i];
                now[i] = math.clamp(old+new float3(height,speed*Step,air*2.26f)*weight,
                    new float3(-.075f,-.055f,0),new float3(.125f,.055f,1));
                Include(x,z);
                var line = rows[z&mask];
                line.active.Include(x);
                rows[z&mask] = line;
            }

            // Linearised SWE about the current depth. The same face depth
            // on both sides makes dry rock impermeable and slows the wave on
            // a gravel bar. Diagonal neighbours soften grid anisotropy.
            float Laplacian(int x,int z,float h,WaterTerrain.Sample s)
            {
                if (s.shore==0)
                {
                    int row = (z&mask)*pitch, north = ((z+1)&mask)*pitch, south = ((z-1)&mask)*pitch;
                    int west = (x-1)&mask, east = (x+1)&mask, col = x&mask;
                    float axial = now[row+west].x+now[row+east].x+now[north+col].x+now[south+col].x;
                    float diagonal = now[north+west].x+now[north+east].x+now[south+west].x+now[south+east].x;
                    return (4*axial+diagonal-20*h)*(1f/6);
                }
                float flux = 0;
                for (int j=-1;j<=1;j++)
                for (int i=-1;i<=1;i++)
                {
                    if (i==0 && j==0) continue;
                    float face = math.min(s.Column,terrain.Read(x+i,z+j).Column);
                    flux += (i*j==0 ? 4:1)*face*(now[At(x+i,z+j)].x-h);
                }
                return flux/(6*math.max(.01f,s.Column));
            }

            [BurstCompile(FloatMode=FloatMode.Fast)]
            public static void Advance(ref Grid grid,int ticks)
            {
                for (int i=0;i<ticks && grid.Active;i++) grid.Integrate();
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
                        var s = terrain.Read(x,z);
                        if (s.mm==0) continue;
                        int i = At(x,z);
                        var q = now[i];
                        float lap = Laplacian(x,z,q.x,s);
                        float depth = math.clamp(s.Column+current[s.node].z,.01f,.24f);
                        float v = Loss*(q.y+Courant2*lap*depth/Depth);
                        float h = (q.x+v)*Loss;
                        float foam = math.max(FoamLoss*q.z,math.saturate(-lap*3.9f-.025f));
                        predicted[i] = new float3(h,v,foam);
                    }
                }
                // Upwind transport of height, vertical speed and foam by
                // the world velocity. |ux|dt/dx+|uz|dt/dz stays below .64.
                Span cleanup = default;
                for (int z=z0;z<=z1;z++)
                {
                    var span = rows[z&mask].active;
                    Row live = default;
                    for (int x=span.first;x<span.end;x++)
                    {
                        var s = terrain.Read(x,z);
                        if (s.mm==0) continue;
                        int k = At(x,z);
                        var f = current[s.node].xy*(Step/Cell);
                        var p = predicted[k];
                        int upX = x+(f.x>0?-1:1), upZ = z+(f.y>0?-1:1);
                        if (s.shore!=0)
                        {
                            if (terrain.Read(upX,z).mm==0) f.x = 0;
                            if (terrain.Read(x,upZ).mm==0) f.y = 0;
                        }
                        var next = p+math.abs(f.x)*(predicted[At(upX,z)]-p)
                                    +math.abs(f.y)*(predicted[At(x,upZ)]-p);
                        // Sleep the submillimetre tail after it has lost
                        // both its height and its remaining momentum.
                        float energy = math.abs(next.x)+math.abs(next.y)*2.4f;
                        if (energy<.0012f) next.xy *= .96f;
                        bool weak = energy<.00027f && next.z<.004f;
                        now[k] = weak ? default:next;
                        if (!weak) live.active.Include(x);
                    }
                    ClearRow(z-1,cleanup);
                    cleanup = span;
                    rows[z&mask] = live;
                    if (live.active.Empty) continue;
                    Include(live.active.first,z);
                    Include(live.active.end-1,z);
                }
                ClearRow(z1,cleanup);
            }

            void ClearRow(int z,Span span)
            {
                for (int x=span.first;x<span.end;x++) predicted[At(x,z)] = default;
            }

            public bool Overlaps(int x0,int z0,int size) =>
                left<x0+size && right>=x0 && bottom<z0+size && top>=z0;

            [BurstCompile]
            public static void Collect(ref Grid grid, ref NativeArray<half2> image,int x0,int z0)
            {
                const int size = ShallowBasin.Resolution;
                int last = Mathf.Min(grid.top,z0+size-1);
                for (int z=Mathf.Max(grid.bottom,z0);z<=last;z++)
                {
                    var span = grid.rows[z&grid.mask].active;
                    int end = Mathf.Min(span.end,x0+size);
                    for (int x=Mathf.Max(span.first,x0);x<end;x++)
                    {
                        int pixel = (z-z0)*size+x-x0;
                        float2 here = image[pixel];
                        image[pixel] = (half2)(here+grid.now[grid.At(x,z)].xz);
                    }
                }
            }
        }

        readonly List<Surface> surfaces = new List<Surface>(4);
        public readonly WaterTerrain Terrain;
        readonly RiverFlow river;
        readonly Runoff runoff;
        readonly ShallowBasin basin;
        WaterSplash spray;
        float remainder, distance, nextFleck, nextDry;
        public bool Active { get; private set; }

        public WaterWake(WaterSplash source) => spray = source;

        public WaterWake(WaterTerrain terrain, RiverFlow flow, MeshRenderer renderer, Runoff runoff)
        {
            Terrain = terrain;
            river = flow;
            this.runoff = runoff;
            basin = new ShallowBasin(renderer,flow.texture);
            surfaces.Add(new Surface(terrain,flow.current));
        }

        public void Connect(WaterSplash source) => spray = source;
        public void Contact(WaterPlayer actor,float dt) => runoff?.Contact(actor,spray,dt);
        public void Disconnect(WaterSplash source)
        {
            if (spray==source) spray = null;
        }

        public void Dispose()
        {
            foreach (var surface in surfaces)
            {
                surface.job.Complete();
                surface.bounds.Dispose();
                surface.grid.Dispose();
            }
            surfaces.Clear();
            basin.Dispose();
        }

        Surface Waterline(Vector3 p)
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
            free = new Surface(Terrain,river.current);
            surfaces.Add(free);
            return free;
        }

        public void Pour(Vector3 p,Vector3 normal,Vector3 velocity,double volume,float radius)
        {
            if (volume<=0 || runoff==null) return;
            if (Lake(p,out var level))
            {
                // Landing at the free surface must not first fall to the
                // bed, even if the new column is over the old bank height.
                p.y = level;
                normal = Vector3.up;
            }
            runoff.Pour(p,normal,velocity,volume,radius);
        }

        public void Inlet(Vector3 p,float strength)
        {
            var column = Terrain.Read(p);
            if (column.mm==0) return;
            p.y = Terrain.Level(column);
            Grid.Impact(ref Waterline(p).grid,p,.63f,strength);
        }

        float Crest(Vector3 point,float depth)
        {
            if (!Active) return 0;
            // Bilinear interpolation matches the surface texture, also
            // across a fine-cell boundary swept by a fast incoming jet.
            float u = point.x/Cell, v = point.z/Cell;
            int x = Mathf.FloorToInt(u), z = Mathf.FloorToInt(v);
            u -= x;
            v -= z;
            float h = 0;
            foreach (var patch in surfaces)
            {
                ref var grid = ref patch.grid;
                h += math.lerp(math.lerp(grid.Height(x,z),grid.Height(x+1,z),u),
                               math.lerp(grid.Height(x,z+1),grid.Height(x+1,z+1),u),v);
            }
            float k = h<0 ? 6.49f : 3.33f;
            return Mathf.Max(.004f-depth,h/Mathf.Sqrt(1+k*k*h*h)*Mathf.SmoothStep(0,1,(depth-.016f)/.084f));
        }

        public bool Lake(Vector3 point,out float level)
        {
            var s = Terrain.Read(point);
            level = Terrain.Level(s);
            if (s.mm==0) return false;
            float bottom = (float)s.stage-s.Column;
            level += Crest(point,level-bottom);
            return point.y>=bottom-.115f && point.y<=level+.016f;
        }

        // Height query for falling particles and the leading edge of the
        // jet. No dependency on the camera window or current render mesh.
        public bool SurfaceAt(Vector3 point,out float level)
        {
            level = 0;
            if (river==null) return false;
            var s = Terrain.Read(point);
            if (s.mm==0) return runoff.Surface(point,out level,true);
            level = Terrain.Level(s);
            level += Crest(point,level-(float)s.stage+s.Column);
            return true;
        }

        public bool WaterLevel(Vector3 point,out float level) =>
            Lake(point,out level) || (runoff!=null && runoff.Surface(point,out level));

        public bool InPool(Vector3 point) => WaterLevel(point,out _);

        // Trace outwards only through connected water. A shoreline clips
        // the feeding sheet, not the free droplets which may land beyond it.
        public bool SheetSource(Vector3 center,Vector3 dir,float reach,out Vector3 root,out Vector3 current)
        {
            current = default;
            root = center;
            if (Terrain.Read(center).mm>0)
            {
                float span = Terrain.Spread(center,dir,reach,.08f);
                if (span<.14f) return false;
                root += dir*span;
                var cell = Terrain.Read(root);
                if (cell.mm==0) return false;
                var v = river.current[cell.node];
                current = new Vector3(v.x,0,v.y);
                float level = Terrain.Level(cell);
                root.y = level+Crest(root,level-(float)cell.stage+cell.Column);
                return true;
            }
            if (runoff==null) return false;
            // The film has its own wet mask and may be narrower than a foot.
            for (float s=.12f;s<reach+.12f;s+=.12f)
            {
                var p = center+dir*Mathf.Min(reach,s);
                p.y = root.y-.06f;
                if (!runoff.Sample(p,out float y,out var flow) || Mathf.Abs(y-root.y)>.14f) break;
                p.y = y;
                root = p;
                current = flow;
            }
            return root!=center;
        }

        public double Entrain(Vector3 point,Vector3 inward,float radius)
        {
            var cell = Terrain.Read(point);
            if (cell.mm==0) return runoff.Lift(point,inward,radius);
            var amount = river.Lift(cell.node,radius);
            if (amount>0)
            {
                river.Stir(cell.node,inward*2,.14f);
                Waterline(point).grid.Displace(point,inward,.61f*radius,.19f);
            }
            return amount;
        }

        public bool Submerged(Vector3 sole,bool planted)
        {
            sole.y += planted ? -.022f:.022f;
            return InPool(sole);
        }

        public void StepIn(Vector3 sole,Vector3 stride,int side)
        {
            if (!Lake(sole,out float level))
            {
                if (runoff!=null && runoff.Surface(sole,out _))
                    runoff.Press(spray,sole,stride,.52f,.48f,true);
                return;
            }
            var forward = stride.normalized;
            var lateral = Vector3.Cross(Vector3.up,forward)*side;
            float force = stride.magnitude;
            sole.y = level;
            var surface = Waterline(sole);
            surface.grid.Dent(sole,.19f,8*force);
            surface.grid.Displace(sole+lateral*.23f,lateral,.058f*force,.15f);
            river.Stir(Terrain.Read(sole).node,stride,.085f);
            if (!spray) return;
            for (int j=0;j<12;j++)
            {
                var dir = (lateral+forward*spray.Range(-1.1f,1.35f)).normalized;
                var release = dir*spray.Range(.05f,.3f)+Vector3.up*.035f;
                float size = spray.Range(.033f,.079f);
                float lift = spray.Range(3.2f,6.6f)-size*17;
                var kick = dir*spray.Range(2,4.2f)+Vector3.up*lift+forward*.48f;
                double amount = river.Lift(Terrain.Read(sole).node,size);
                spray.WakeBead(sole+release,kick*force,level,size,release,amount);
            }
        }

        // Jump, dash, jet and returning spray share one pressure profile and
        // one source of foam. Neither input nor the rig can paint a decal.
        public void Impulse(Vector3 point,float force,Vector3 normal=default)
        {
            if (!Lake(point,out float level))
            {
                if (runoff!=null && runoff.Surface(point,out _))
                    runoff.Press(spray,point,normal,Mathf.Clamp(force,.2f,1.35f),1.04f,true);
                return;
            }
            point.y = level;
            var surface = Waterline(point);
            float phase = point.x*3.14f+point.z*5.71f;
            const int sectors = 30;
            force = Mathf.Clamp(force,.12f,1.28f);
            float radius = .54f+.22f*force;
            surface.grid.Dent(point,.39f,4.2f*force);
            river.Stir(Terrain.Read(point).node,normal*3,.22f*force);
            for (int i=0;i<sectors;i++)
            {
                float a = 2*Mathf.PI*i/sectors;
                var dir = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float alignment = normal==Vector3.zero ? 1:Vector3.Dot(dir,normal);
                if (alignment<=0) continue;
                float surge = 1+.13f*Mathf.Sin(3*a+phase)+.11f*Mathf.Cos(7*a-phase);
                float strength = .052f*force*(.46f+.54f*alignment)*surge;
                float reach = Terrain.Spread(point,dir,radius+.25f*(surge-1),.05f);
                if (reach<=.14f) continue;
                var rim = point+dir*reach;
                surface.grid.Displace(rim,dir,strength,.195f);
                // A breaking crest throws a few mass-carrying drops. The
                // smaller white spray is optical and never supplies water.
                if (!spray || (i&1)!=0 || force<.32f) continue;
                var cell = Terrain.Read(rim);
                if (cell.mm==0) continue;
                float size = (.059f+.034f*force)*(.84f+.16f*surge);
                double amount = river.Lift(cell.node,size);
                if (amount<=0) continue;
                float ground = Terrain.Level(cell);
                rim.y = Mathf.Max(ground,level)+.051f;
                var speed = dir*((1.65f+force*2.7f)*surge)+Vector3.up*((2+force*3.1f)*surge);
                spray.WakeBead(rim,speed,ground,size,rim-point,amount);
            }
        }

        public void Drop(RaycastHit hit,float radius,float speed)
        {
            if (radius<.062f || speed<.5f || hit.normal.y<.35f) return;
            Return(hit.point,radius,speed);
        }

        public void Return(Vector3 point,float radius,float speed)
        {
            if (!Lake(point,out float level))
            {
                if (runoff!=null && radius>.08f && runoff.Surface(point,out _))
                    runoff.Press(null,point,Vector3.zero,Mathf.Min(.32f,radius*speed*.2f),.38f,false);
                return;
            }
            point.y = level;
            Waterline(point).grid.Dent(point,radius,speed);
        }

        // Drops shed by a wet body on dry ground. Their trajectories may
        // happen to reach a stream, but the floor itself receives no wake.
        public void Scatter(Vector3 ground,Vector3 carried,float force,int count)
        {
            if (!spray) return;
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
            if (speed<=.01f || !spray) return;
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
                var s = Terrain.Read(at);
                // Check the whole sweep. A dash can enter and leave water
                // between two rendered frames, especially on a low bank.
                if (back>.15f && s.mm>0 && Mathf.Abs((float)s.stage-at.y)<back+.23f)
                    at.y = (float)s.stage-s.Column;
                if (!Lake(at,out float level))
                {
                    // Apply pressure over the swept path even on a dash
                    // that starts and ends outside a narrow rivulet.
                    runoff?.Press(spray,at,velocity,interval*(1.55f+1.9f*rush),.78f,false);
                    if (runoff!=null && runoff.Surface(at,out _)) continue;
                    nextDry -= interval;
                    if (nextDry<=0)
                    {
                        if (back>.27f) at.y = Terrain.Height(at,at.y);
                        Scatter(at,velocity,.24f+.52f*rush,Mathf.RoundToInt(spray.Range(1,dashing?6:4)));
                        nextDry = spray.Range(.13f,.58f)*(dashing?.65f:1);
                    }
                    continue;
                }

                at.y = level;
                var water = Waterline(at);
                nextFleck -= interval;
                if (j==steps-1) river.Stir(s.node,Vector3.ClampMagnitude(velocity,8),travel*.12f);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    var side = right*sign;
                    float swell = Mathf.Sin(3.72f*distance+sign*1.83f);
                    float chop = Mathf.Sin(8.91f*distance+sign*3.76f);
                    float offset = .68f+.12f*rush+.073f*swell+.036f*chop;
                    offset = Terrain.Spread(at,side,offset,.04f);
                    if (offset<.1f) continue;
                    var source = at+forward*(.14f+.047f*chop)+side*offset;
                    if (Terrain.Read(source).mm==0) continue;
                    float pulse = 1+.24f*swell+.15f*chop+.11f*Mathf.Cos(14*distance+sign);
                    water.grid.Displace(source,side,pressure*pulse,.177f);
                    float wash = Mathf.Max(0,.53f-.52f*swell+.31f*chop);
                    if (wash>.08f && offset>.42f)
                    {
                        var aft = at-forward*(.48f+.22f*rush)+side*(offset*.72f);
                        water.grid.Displace(aft,(side-.32f*forward).normalized,pressure*.47f*wash,.16f);
                    }
                    if (nextFleck>0 || spray.Range(0,1)>.84f) continue;
                    int count = dashing ? WaterSplash.DashDensity:1;
                    for (int k=0;k<count;k++)
                    {
                        var kick = side*spray.Range(.81f,2.45f)+forward*spray.Range(-.39f,.98f);
                        kick.y = spray.Range(1.62f,3.26f)+1.23f*rush;
                        float size = spray.Range(.025f,.063f);
                        double amount = k==0 ? river.Lift(Terrain.Read(source).node,size) : 0;
                        spray.WakeBead(source+Vector3.up*.061f,kick,level,size,source-at,amount);
                    }
                }
                if (nextFleck<=0) nextFleck = spray.Range(.071f,.16f)*(1+.73f*rush);
            }
        }

        void StepWaves(int ticks)
        {
            // Run one patch directly, including the common single-impact case.
            Surface first = null;
            bool parallel = false;
            foreach (var surface in surfaces)
            {
                if (!surface.grid.Active) continue;
                if (first==null) { first = surface; continue; }
                surface.job = new Propagate {
                    grid=surface.grid, ticks=ticks, bounds=surface.bounds
                }.Schedule();
                parallel = true;
            }

            Active = false;
            if (first==null) return;
            if (parallel) JobHandle.ScheduleBatchedJobs();
            Grid.Advance(ref first.grid,ticks);
            Active = first.grid.Active;
            if (!parallel) return;
            foreach (var surface in surfaces)
            {
                if (surface==first || !surface.grid.Active) continue;
                surface.job.Complete();
                surface.grid.Bounds = surface.bounds.Value;
                Active |= surface.grid.Active;
            }
        }

        public void Advance(float dt,Vector3 focus)
        {
            if (!Active && !basin.Drawing) return;
            remainder += dt;
            // The shader uses the world origin of the last published image.
            // No need to clear, assemble or upload it twice between wave ticks.
            if (remainder<Step && basin.Drawing) return;
            int ticks = 0;
            while (remainder>=Step) { remainder -= Step; ticks++; }
            if (ticks>0) StepWaves(ticks);
            bool draw = false;
            basin.Follow(focus);
            foreach (var surface in surfaces)
            {
                if (!surface.grid.Active || !surface.grid.Overlaps(basin.X,basin.Z,ShallowBasin.Resolution)) continue;
                if (!draw) basin.Begin();
                Grid.Collect(ref surface.grid,ref basin.image,basin.X,basin.Z);
                draw = true;
            }
            basin.Draw(draw);
        }
    }
}
