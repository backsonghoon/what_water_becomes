using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace WhatWaterBecomes
{
    internal sealed partial class WaterSplash
    {
        // The two lightest droplets have their own drag. Use exactly the same
        // paths to sweep the mist and to draw its projected ellipsoids.
        readonly struct MistPath
        {
            readonly Vector3 origin, relative;
            public readonly float life, size;

            public MistPath(in Drop d, int index)
            {
                float energy = Mathf.Clamp01((d.velocity.sqrMagnitude-8)/32);
                float seed = d.radius*317+d.stretch*12.3f;
                life = Mathf.Min(d.life,.16f+.09f*Mathf.Repeat(seed,1));
                size = (.008f+.010f*energy)*Mathf.Max(1,d.mistScale);
                if (index!=0)
                {
                    size *= .69f;
                    seed = seed*1.37f+1.3f;
                }
                var scatter = new Vector3(Mathf.Sin(seed),Mathf.Cos(1.63f*seed),Mathf.Cos(seed));
                origin = d.origin;
                relative = d.velocity+Vector3.up*4.5f+scatter*(.73f+2.08f*energy);
            }

            public Vector3 Point(float t, out Vector3 velocity)
            {
                float decay = Mathf.Exp(-4*t);
                velocity = relative*decay-Vector3.up*4.5f;
                return origin-Vector3.up*(4.5f*t)+relative*((1-decay)*.25f);
            }

            public float Radius(float t) => size*Ease(0,.023f,t)*(1-Ease(.45f,1,t/life));
        }

        // On this static course a clear chord can be reused for several
        // frames. A hit ahead of the current age only clears the path up
        // to the current position. Keep checking until actual contact.
        struct Flight
        {
            // The lip, hand or strand may cross a wall before detachment.
            public Vector3 releaseOffset;
            public float clearUntil, waterUntil;

            public Flight(Vector3 offset)
            {
                releaseOffset = offset;
                clearUntil = waterUntil = 0;
            }

            public float Horizon(float age, float life, float fall=0) =>
                Mathf.Min(life,Mathf.Max(age,clearUntil+(fall>0 ? .029f : .068f)));
        }

        enum Path { Drop, Mist, SmallerMist, Fragment, Strand, Sheet, Bead }
        struct Segment
        {
            public Path path;
            public int index;
            public float start, duration;
        }

        [BurstCompile]
        struct Sweeps : IJob
        {
            public NativeArray<Drop> drops;
            public NativeArray<Fragment> fragments;
            [ReadOnly] public NativeArray<Strand> strands;
            [ReadOnly] public NativeArray<Sheet> sheets;
            public int dropCount, fragmentCount, strandCount, sheetCount;
            public PhysicsScene scene;
            public NativeArray<RaycastCommand> rays;
            public NativeArray<RaycastHit> hits;
            public NativeArray<Segment> segments;
            public NativeArray<int> total;
            int count;

            public void Create(WaterSplash owner)
            {
                // Per drop: one releaseOffset, then either three ballistic chords
                // or one ordinary chord and two mist trails. Large drops
                // also test the four corners of their swept silhouette.
                int capacity = 8*MaxDrops+2*owner.fragments.Length+8*owner.strands.Length
                             + (4+2*WideSheetRows)*(MaxSheets+Jets);
                rays = new NativeArray<RaycastCommand>(capacity,Allocator.Persistent);
                segments = new NativeArray<Segment>(capacity,Allocator.Persistent);
                hits = new NativeArray<RaycastHit>(capacity,Allocator.Persistent);
                total = new NativeArray<int>(1,Allocator.Persistent);
                scene = Physics.defaultPhysicsScene;
            }

            public void Dispose()
            {
                if (!rays.IsCreated) return;
                rays.Dispose();
                segments.Dispose();
                hits.Dispose();
                total.Dispose();
            }

            void Cast(Path path, int index, Vector3 a, Vector3 b, float start=0, float duration=0, float margin=0)
            {
                var delta = b-a;
                float span = delta.magnitude;
                if (span<.00001f) return;
                var query = new QueryParameters(Physics.DefaultRaycastLayers,false,QueryTriggerInteraction.Ignore,false);
                // Include the curved shoulder beyond each sampled centreline.
                if (path==Path.Sheet) margin = .34f;
                if (path==Path.Strand) margin = .14f;
                rays[count] = new RaycastCommand(scene,a,delta/span,query,span+margin);
                segments[count++] = new Segment { path=path, index=index, start=start, duration=duration };
            }

            void Sweep(Path path, int i, Flight flight, Vector3 origin, Vector3 v, float end, float fall=0)
            {
                float t = flight.clearUntil;
                if (end<=t) return;
                if (t==0 && flight.releaseOffset!=Vector3.zero)
                    Cast(path,i,origin-flight.releaseOffset,origin);
                // High-gravity pieces of the jet curve sharply on slow frames.
                int parts = fall>0 ? Mathf.Min(3,Mathf.CeilToInt((end-t)/.029f)) : 1;
                var a = origin+Offset(v,t,fall);
                for (int j=1; j<=parts; j++)
                {
                    float next = Mathf.Lerp(flight.clearUntil,end,j/(float)parts);
                    var b = origin+Offset(v,next,fall);
                    Cast(path,i,a,b,t,next-t);
                    a = b;
                    t = next;
                }
            }

            public void Execute()
            {
                count = 0;
                for (int i=0; i<dropCount; i++)
                {
                    var d = drops[i];
                    float t = d.flight.clearUntil;
                    if (d.age<=t && !(t==0 && d.age==0 && d.released)) continue;
                    float horizon = d.flight.Horizon(d.age,d.life,d.fall);
                    Sweep(Path.Drop,i,d.flight,d.origin,d.velocity,horizon,d.fall);
                    // Flatten the ends of a stretched bead against the wall
                    // while its centre is still in flight. These probes
                    // share the flight interval and never cause an impact.
                    if (!d.Fine && d.age<d.life)
                    {
                        d.barrier = default;
                        var a = d.origin+Offset(d.velocity,t,d.fall);
                        var b = d.origin+Offset(d.velocity,horizon,d.fall);
                        var velocity = Velocity(d.velocity,t,d.fall);
                        float stretch = d.stretch*Mathf.Exp(-10*t)+.046f*velocity.magnitude;
                        var extension = velocity.normalized*(d.radius*(1+stretch)*(d.released ? 1.74f : 1));
                        var side = Vector3.Cross(Vector3.up,velocity).normalized*(1.35f*d.radius);
                        var source = d.origin-d.flight.releaseOffset;
                        for (int sign=-1; sign<=1; sign+=2)
                        {
                            Cast(Path.Bead,i,source,a-extension+sign*side,margin:d.radius);
                            Cast(Path.Bead,i,source,b+extension+sign*side,margin:d.radius);
                        }
                    }
                    d.flight.clearUntil = horizon;
                    drops[i] = d;
                    if (!d.HasMist || t>=.25f) continue;
                    for (int m=0; m<2; m++)
                    {
                        if ((d.spentMist & (1<<m))!=0) continue;
                        var mist = new MistPath(d,m);
                        float end = Mathf.Min(horizon,mist.life);
                        if (end<=t) continue;
                        Cast(m==0 ? Path.Mist : Path.SmallerMist,i,mist.Point(t,out _),mist.Point(end,out _),t,end-t);
                    }
                }
                for (int i=0; i<fragmentCount; i++)
                {
                    var f = fragments[i];
                    if (f.age<=f.flight.clearUntil) continue;
                    float end = f.flight.Horizon(f.age,f.life);
                    Sweep(Path.Fragment,i,f.flight,f.origin,f.velocity,end);
                    f.flight.clearUntil = end;
                    fragments[i] = f;
                }
                for (int i=0; i<strandCount; i++)
                {
                    var s = strands[i];
                    if (s.age<=0) continue;
                    var start = s.root-s.releaseOffset;
                    var path = new StrandPath(s,s.age/s.life);
                    Cast(Path.Strand,i,start,path.Sample(0,out _,out _));
                    Cast(Path.Strand,i,start,path.Sample(1,out _,out _));
                    // A bent thread can touch sideways before either end.
                    for (int j=0; j<3; j++)
                    {
                        var p = path.Sample(.16f+.34f*j,out var tangent,out _);
                        var edge = Vector3.Cross(Vector3.up,tangent).normalized*(1.2f*s.radius);
                        Cast(Path.Strand,i,start,p-edge);
                        Cast(Path.Strand,i,start,p+edge);
                    }
                }
                for (int i=0; i<sheetCount; i++)
                {
                    var s = sheets[i];
                    if (s.age<0 || s.barrier.normal!=Vector3.zero) continue;
                    bool loose = s.impact || s.airborne;
                    if (loose) s.length *= Ease(0,s.Rise,s.age);
                    var start = s.root-s.releaseOffset;
                    Section(s,0,out var basePoint,out _,out _);
                    Cast(Path.Sheet,i,start,basePoint);
                    Section(s,1,out var tip,out _,out _);
                    Cast(Path.Sheet,i,start,tip);
                    // A curled side or fork can reach a wall before the tip.
                    int samples = s.wide && !loose ? WideSheetRows : 3;
                    for (int j=1; j<=samples; j++)
                    {
                        float u = j/(samples+1f);
                        Section(s,u,out var mid,out var side,out var depth);
                        Cast(Path.Sheet,i,start,Edge(s,u,-1,mid,side,depth));
                        Cast(Path.Sheet,i,start,Edge(s,u, 1,mid,side,depth));
                    }
                    if (loose || !s.wide) continue;
                    for (int sign=-1; sign<=1; sign+=2)
                    {
                        Fork(s,sign,out var root,out var reach,out var bow);
                        Cast(Path.Sheet,i,start,root+reach+bow);
                    }
                }
                total[0] = count;
            }
        }

        Sweeps sweeps;
        readonly RaycastHit[] obstacles = new RaycastHit[8];

        // The controller shares the course layer. Only retry rays actually
        // obscured by it, so a thin wall just behind the player still wins.
        bool FirstSurface(Vector3 from, Vector3 direction, float distance, out RaycastHit hit)
        {
            hit = default;
            int count = Physics.RaycastNonAlloc(from,direction,obstacles,distance,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i=0; i<count; i++)
            {
                var h = obstacles[i];
                if (h.distance<=0 || h.distance>distance || h.collider is CharacterController) continue;
                hit = h;
                distance = h.distance;
                found = true;
            }
            return found;
        }

        // The arc is above its chord. Near the foot of a wall the chord
        // can hit the floor first while the drop still clears the floor.
        // Recover the time at the same horizontal displacement, then test
        // only the remaining arc if the corrected point is above a slope.
        bool RefineHit(Vector3 end, float span, float duration, float drag, float fall,
                       ref RaycastHit hit, out float elapsed)
        {
            elapsed = 0;
            for (int i=0; ; i++)
            {
                float u = Mathf.Clamp01(hit.distance/span);
                float t = fall>0 ? duration*u :
                    -Mathf.Log(1-u*(1-Mathf.Exp(-drag*duration)))/drag;
                elapsed += t;
                float rise = fall>0 ? fall*t*(duration-t) : (18/drag)*(duration*u-t);
                if (rise<.0002f || i==3 || hit.normal.y<-.001f) return true;
                var point = hit.point+Vector3.up*rise;
                if (hit.normal.y<=.001f)
                {
                    hit.point = point;
                    return true;
                }
                duration -= t;
                var delta = end-point;
                span = delta.magnitude;
                if (span<.00001f || !FirstSurface(point,delta/span,span,out hit)) return false;
            }
        }

        // A cached clear chord is only a promise about static colliders.
        // The water underneath it can change before the droplet arrives.
        bool Rejoin(ref Drop d,float until)
        {
            if (d.volume<=0 || until<=d.flight.waterUntil) return false;
            float start = d.flight.waterUntil;
            d.flight.waterUntil = until;
            float horizontal = new Vector2(d.velocity.x,d.velocity.z).magnitude;
            int steps = Mathf.Max(1,Mathf.CeilToInt((until-start)*horizontal/.17f));
            float low = start;
            for (int i=1;i<=steps;i++)
            {
                float time = Mathf.Lerp(start,until,(float)i/steps);
                var point = d.origin+Offset(d.velocity,time,d.fall);
                if (Velocity(d.velocity,time,d.fall).y>=0 || !Wake.SurfaceAt(point,out float y) || point.y>y)
                {
                    low = time;
                    continue;
                }
                for (int j=0;j<5;j++)
                {
                    float mid = .5f*(low+time);
                    var at = d.origin+Offset(d.velocity,mid,d.fall);
                    if (Wake.SurfaceAt(at,out float line) && at.y<=line)
                    {
                        time = mid;
                        point = at;
                        y = line;
                    }
                    else low = mid;
                }
                point.y = y;
                Wake.Pour(point,Vector3.up,Velocity(d.velocity,time,d.fall),d.volume,d.radius);
                d.volume = 0;
                d.life = time;
                if (d.settle) TouchDown(d);
                d.life = 0;
                return true;
            }
            return false;
        }

        void ResolveContacts()
        {
            geometry.PrepareFlight(this,ref sweeps);
            if (dropCount+fragmentCount+strandCount+sweeps.sheetCount==0) return;
            sweeps.Run();
            int count = sweeps.total[0];
            var pending = count==0 ? default : RaycastCommand.ScheduleBatch(sweeps.rays.GetSubArray(0,count),sweeps.hits,32,1);
            NativeArray<Drop>.Copy(sweeps.drops,drops,dropCount);
            NativeArray<Fragment>.Copy(sweeps.fragments,fragments,fragmentCount);
            pending.Complete();
            for (int i=0; i<count; i++)
            {
                var hit = sweeps.hits[i];
                if (hit.distance<=0 || !hit.collider) continue;
                var ray = sweeps.rays[i];
                if (hit.collider is CharacterController &&
                    !FirstSurface(ray.from,ray.direction,ray.distance,out hit)) continue;
                var segment = sweeps.segments[i];
                if ((segment.path==Path.Sheet || segment.path==Path.Bead) && hit.normal.y>=.7f)
                {
                    // A folded lip may dip below the floor. Follow its
                    // projection on the floor to find the adjoining wall.
                    var end = ray.from+ray.direction*ray.distance;
                    var across = Vector3.ProjectOnPlane(end-hit.point,hit.normal);
                    float length = across.magnitude;
                    if (length>.001f && FirstSurface(hit.point+.012f*hit.normal,across/length,length,out var edge)
                        && Mathf.Abs(edge.normal.y)<.7f) hit = edge;
                }
                float time = segment.start;
                if (segment.duration>0)
                {
                    float drag = segment.path==Path.Mist || segment.path==Path.SmallerMist ? 4 : Drag;
                    float fall = segment.path==Path.Drop ? drops[segment.index].fall : 0;
                    if (!RefineHit(ray.from+ray.direction*ray.distance,ray.distance,segment.duration,
                                   drag,fall,ref hit,out var elapsed)) continue;
                    time += elapsed;
                }
                Contact(segment,hit,time);
            }

            int n = 0;
            for (int i=0; i<dropCount; i++)
            {
                var d = drops[i];
                if (d.life<=0 || Rejoin(ref d,Mathf.Min(d.age,d.life))) continue;
                if (d.age<d.life) drops[n++] = d;
                else
                {
                    if (d.volume>0)
                        Wake.Pour(d.origin+Offset(d.velocity,d.life,d.fall),Vector3.zero,
                                  Velocity(d.velocity,d.life,d.fall),d.volume,d.radius);
                    if (d.settle) TouchDown(d);
                }
            }
            dropCount = n;
            n = 0;
            for (int i=0; i<fragmentCount; i++)
            {
                var f = fragments[i];
                if (f.life<=0 || f.age>=f.life) continue;
                // TouchDown can release skips after the batch was built.
                // Test their first partial frame before showing them.
                if (i>=sweeps.fragmentCount && f.age>0)
                {
                    var delta = Offset(f.velocity,f.age);
                    float span = delta.magnitude;
                    if (span>.00001f && FirstSurface(f.origin,delta/span,span,out var hit) &&
                        RefineHit(f.origin+delta,span,f.age,Drag,0,ref hit,out var time))
                    {
                        if (Mathf.Abs(hit.normal.y)<.7f)
                            RunDown(hit,Velocity(f.velocity,time),f.radius,f.age-time);
                        continue;
                    }
                    f.flight.clearUntil = f.age;
                }
                fragments[n++] = f;
            }
            fragmentCount = n;
        }

        // Distance along a chord is not elapsed time under drag. In a
        // look-ahead chord the drop can already be inside a thin wall even
        // if a linear interpolation says it has not yet arrived.
        static bool Ahead(in Segment segment, in RaycastHit hit, Vector3 position, float age, ref Flight flight)
        {
            if (age>=segment.start+segment.duration ||
                Vector3.Dot(position-hit.point,hit.normal)<=.0001f) return false;
            flight.clearUntil = age;
            return true;
        }

        void Contact(in Segment segment, RaycastHit hit, float time)
        {
            bool wall = Mathf.Abs(hit.normal.y)<.7f;
            int index = segment.index;
            if (segment.path==Path.Bead)
            {
                if (wall) drops[index].barrier = new Plane(hit.normal,hit.point+.004f*hit.normal);
                return;
            }
            if (segment.path==Path.Sheet)
            {
                var sheet = sweeps.sheets[index];
                if (wall || (!sheet.impact && sheet.barrier.normal==Vector3.zero))
                    sheet.barrier = new Plane(hit.normal,hit.point+.009f*hit.normal);
                sweeps.sheets[index] = sheet;
                return;
            }
            if (segment.path==Path.Strand)
            {
                if (!wall) return;
                var strand = sweeps.strands[index];
                strand.barrier = new Plane(hit.normal,hit.point+.009f*hit.normal);
                sweeps.strands[index] = strand;
                return;
            }

            if (segment.path==Path.Fragment)
            {
                ref var f = ref fragments[index];
                if (f.life<=0 || Ahead(segment,hit,f.origin+Offset(f.velocity,f.age),f.age,ref f.flight)) return;
                time = Mathf.Min(f.age,time);
                if (wall) RunDown(hit,Velocity(f.velocity,time),f.radius,f.age-time);
                f.life = 0;
                return;
            }

            ref var d = ref drops[index];
            if (d.life<=0) return;
            time = Mathf.Min(time,d.age);
            if (segment.path!=Path.Drop)
            {
                int m = segment.path==Path.Mist ? 0 : 1;
                var mist = new MistPath(d,m);
                if (Ahead(segment,hit,mist.Point(d.age,out _),d.age,ref d.flight)) return;
                d.spentMist |= 1<<m;
                if (wall)
                {
                    mist.Point(time,out var velocity);
                    RunDown(hit,velocity,mist.Radius(time),d.age-time);
                }
                return;
            }
            if (Ahead(segment,hit,d.origin+Offset(d.velocity,d.age,d.fall),d.age,ref d.flight)) return;
            if (Rejoin(ref d,time)) return;
            if (d.volume>0)
            {
                Wake.Pour(hit.point,hit.normal,Velocity(d.velocity,time,d.fall),d.volume,d.radius);
                d.volume = 0;
            }
            if (wall)
                RunDown(hit,Velocity(d.velocity,time,d.fall),d.radius,d.age-time);
            else if (d.settle && hit.normal.y>=.7f && segment.duration>0)
            {
                d.life = time;
                TouchDown(d,hit);
            }
            d.life = 0;
        }

        // Independent of the player's dash film and the horizontal wake. A
        // drop spreads briefly, then draws a taper behind its heavier head.
        const int MaxRuns = 320;
        struct Run
        {
            public Vector3 point, normal, down;
            public float radius, speed, acceleration, reach, slip, age, life;

            public float Travel(float t) => t*(speed+.5f*acceleration*t);
            public Vector3 Across => Vector3.Cross(down,normal);
            public Vector3 At(float distance) =>
                point+down*distance+Across*(slip*distance/(.17f+Mathf.Abs(distance)));
        }

        readonly Run[] runs = new Run[MaxRuns];
        int runCount, replaceRun;

        void AdvanceRuns(float dt)
        {
            int n = 0;
            for (int i=0; i<runCount; i++)
            {
                var run = runs[i];
                run.age += dt;
                if (run.age<run.life) runs[n++] = run;
            }
            runCount = n;
        }

        static bool Supported(in Run run, Collider wall, float distance)
        {
            var probe = new Ray(run.At(distance)+run.normal*.045f,-run.normal);
            return wall.Raycast(probe,out var hit,.086f) && Vector3.Dot(hit.normal,run.normal)>.86f;
        }

        void RunDown(RaycastHit hit, Vector3 incoming, float radius, float age)
        {
            if (radius<.005f) return;
            var down = Vector3.ProjectOnPlane(Vector3.down,hit.normal);
            float gravity = down.magnitude;
            float volume = Mathf.Clamp01(radius*6);
            float pressure = Mathf.Clamp01(-Vector3.Dot(incoming,hit.normal)*.085f);
            var run = new Run {
                point=hit.point, normal=hit.normal, down=down/gravity,
                radius=Mathf.Min(.24f,.008f+radius*1.14f), age=age,
                acceleration=gravity*(5.3f+3.8f*volume),
                life=.37f+.61f*volume+.12f*pressure
            };
            run.speed = .08f+Mathf.Clamp(Vector3.Dot(incoming,run.down)*.13f,0,1.8f);
            run.slip = Mathf.Clamp(Vector3.Dot(incoming,run.Across)*.012f,-.14f,.14f);
            run.reach = run.Travel(run.life);

            // Stop on the first tread, including raised landings. A hanging
            // arch can run out of wall before there is a floor underneath.
            var surface = run.point+run.normal*.024f;
            if (FirstSurface(surface,run.down,run.reach,out var below))
                run.reach = below.distance;
            if (Mathf.Abs(run.slip)>.005f &&
                FirstSurface(run.point+.001f*run.normal,run.Across*Mathf.Sign(run.slip),Mathf.Abs(run.slip),out var corner))
                run.slip = Mathf.Sign(run.slip)*Mathf.Max(0,corner.distance-.005f);
            var wall = hit.collider;
            if (!Supported(run,wall,run.reach))
            {
                float low = 0, high = run.reach;
                for (int i=0; i<6; i++)
                {
                    float mid = .5f*(low+high);
                    if (Supported(run,wall,mid)) low = mid;
                    else high = mid;
                }
                run.reach = low;
            }
            if (run.reach<.008f) return;
            float arrival = 2*run.reach/(run.speed+Mathf.Sqrt(run.speed*run.speed+2*run.acceleration*run.reach));
            run.life = Mathf.Min(run.life,arrival+.16f);
            if (runCount<MaxRuns) runs[runCount++] = run;
            else
            {
                // A dense hit can cover the wall with tiny flecks in one
                // frame. Keep the larger drops, reclaiming fading ones first.
                int weakest = -1;
                float size = run.radius;
                for (int k=0; k<16; k++)
                {
                    int i = replaceRun;
                    replaceRun = (replaceRun+1)%MaxRuns;
                    ref var other = ref runs[i];
                    float remaining = other.radius*(1-other.age/other.life);
                    if (remaining>=size) continue;
                    weakest = i;
                    size = remaining;
                }
                if (weakest>=0) runs[weakest] = run;
            }
        }

        partial struct SprayMesh
        {
            NativeArray<Run> runs;
            int runCount;

            void DrawRun(in Run run, int room, ref FineSpray.Buffer mist)
            {
                float t = run.age/run.life;
                float radius = run.radius*(1-Ease(.62f,1,t));
                if (radius<.001f) return;
                float slide = Ease(.012f,.115f,run.age);
                float spread = 1+.53f*(1-slide);
                float travel = Mathf.Min(run.reach,run.Travel(run.age));
                float tip = Mathf.Min(run.reach,travel+radius*(.86f+.66f*slide));
                float head = Mathf.Max(0,tip-1.28f*radius);
                float tail = Mathf.Max(-radius,head-(.19f+6*radius)*(1-Ease(.61f,1,t)));
                float width = radius*spread;
                const int rows = 8;
                if (pointCount+2+rows*SmallSides>room || width<.026f)
                {
                    // Also keep the trickle visible when the 16-bit mesh is full.
                    mist.Add(run.At(head)+run.normal*(.37f*radius),run.down,radius,1+.35f*slide);
                    float length = head-tail;
                    if (length>2*radius)
                    {
                        float ratio = Mathf.Pow(.5f*length/(.36f*radius),2f/3);
                        mist.Add(run.At(.5f*(tail+head))+.008f*run.normal,run.down,.5f*length/ratio,ratio);
                    }
                    return;
                }

                int first = pointCount;
                var side = run.Across;
                var skin = .005f*run.normal;
                points[pointCount++] = run.At(tail)+skin;
                for (int j=0; j<rows; j++)
                {
                    // Three narrowing trail sections meet a rounded bulb.
                    float u = (j+1f)/4;
                    float y, w;
                    if (j<3)
                    {
                        y = Mathf.Lerp(tail,head,u*.87f);
                        w = Mathf.Lerp(.67f,.19f+.21f*u,slide)*Mathf.Sqrt(u);
                    }
                    else
                    {
                        float a = (j-5)*.54f;
                        float s = Mathf.Sin(a);
                        y = head+s*(s<0 ? Mathf.Min(.34f*(head-tail),1.22f*radius) : tip-head);
                        w = Mathf.Cos(a)*(1+.13f*s);
                    }
                    float depth = radius*w*(.21f+.47f*slide);
                    var center = run.At(y)+skin+run.normal*(.74f*depth);
                    Ring(center,side*(width*w),run.normal*depth,smallRing);
                }
                points[pointCount++] = run.At(tip)+skin;
                Connect(first,rows,SmallSides);
                for (int i=first; i<pointCount; i++) uv[uvCount++] = new Vector2(0,radius);
            }
        }
    }
}
