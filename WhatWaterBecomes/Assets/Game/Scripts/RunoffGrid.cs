using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace WhatWaterBecomes
{
    // Fixed in the course frame, with three flow intervals per terrain edge.
    // Only the height and the address of each column span the whole valley.
    // The solver and renderer iterate the sparse set of wet columns.
    [BurstCompile]
    internal struct RunoffGrid
    {
        public const float Step = 1f/60;
        const float Gravity = ValleyRiver.Gravity;
        public const float Outside = 10000;
        const float MaxSpeed = 6.5f;
        public float dx;
        public float3 body;
        public int width, rows;
        int x0, z0;
        public Matrix4x4 world, local;
        public NativeArray<float> floor;
        // Zero means dry. Positive addresses own a column. Negative addresses
        // drain directly to a wet, connected node of the authored river.
        public NativeArray<int> address;
        public NativeList<Column> water;
        public NativeList<Fall> falls;
        public NativeArray<double> inflow;
        public NativeArray<float2> momentum;
        public NativeArray<double> lakeDepth;
        NativeList<Bank> banks;
        public double returnedToLand;

        struct Bank
        {
            public int node, dry;
            public float stage;
            public float2 direction;
        }
        // Coalesce small transfers at the same inlet, independently for
        // each receiving column, including simultaneous distant streams.
        public NativeList<Arrival> arrivals;
        NativeArray<int> pending;

        public struct Arrival
        {
            public int key;
            public float strength;
        }

        public struct Column
        {
            public int key;
            public double depth, change;
            public float4 next;
            public float4 speed; // outgoing face velocities in -x,+x,-z,+z order
            public float2 push, momentum;
            public float received, pressure;
            public float foam, strain, rate, travel;
            public float2 Velocity => speed.yw-speed.xz;
        }

        // Material in transit over vertical lips is neither on the upper
        // shelf nor in the receiving puddle until the falling front arrives.
        public struct Fall
        {
            public int key;
            public double volume;
            public float3 start;
            public float2 velocity;
            public float age, duration;
        }

        public RunoffGrid(ValleyRiver owner)
        {
            this = default;
            dx = owner.spacing/3;
            body.y = Outside;
            world = owner.transform.localToWorldMatrix;
            local = owner.transform.worldToLocalMatrix;
            var bounds = owner.GetComponent<MeshFilter>().sharedMesh.bounds;
            foreach (var deck in owner.terrain)
            {
                if (!deck || !deck.sharedMesh) continue;
                var relative = local*deck.transform.localToWorldMatrix;
                var b = deck.sharedMesh.bounds;
                for (int j=0;j<8;j++)
                    bounds.Encapsulate(relative.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,
                        new Vector3((j&1)*2-1,(j&2)-1,(j&4)*.5f-1))));
            }
            x0 = Mathf.FloorToInt(bounds.min.x/dx)-3;
            z0 = Mathf.FloorToInt(bounds.min.z/dx)-3;
            width = Mathf.CeilToInt(bounds.max.x/dx)-x0+4;
            rows = Mathf.CeilToInt(bounds.max.z/dx)-z0+4;
            floor = new NativeArray<float>(width*rows,Allocator.Persistent);
            address = new NativeArray<int>(floor.Length,Allocator.Persistent);
            water = new NativeList<Column>(4096,Allocator.Persistent);
            falls = new NativeList<Fall>(128,Allocator.Persistent);
            arrivals = new NativeList<Arrival>(64,Allocator.Persistent);
            Clear(ref floor);
        }

        [BurstCompile]
        static void Clear(ref NativeArray<float> heights)
        {
            for (int i=0;i<heights.Length;i++) heights[i] = Outside;
        }

        // Reuse the collider snapshot taken for the river mask. Highest
        // upward-facing triangle wins, including box tops and shared seams.
        [BurstCompile]
        public static void Raster(ref RunoffGrid grid, in NativeArray<Vector3> points,
                                  in NativeArray<int> faces, in Matrix4x4 frame)
        {
            var m = grid.local*frame;
            for (int i=0;i<faces.Length;i+=3)
            {
                var a = m.MultiplyPoint3x4(points[faces[i]]);
                var b = m.MultiplyPoint3x4(points[faces[i+1]]);
                var c = m.MultiplyPoint3x4(points[faces[i+2]]);
                var ab = b-a;
                var ac = c-a;
                float area = ab.z*ac.x-ab.x*ac.z;
                if (area<.00001f) continue;
                var lo = Vector3.Min(a,Vector3.Min(b,c))/grid.dx;
                var hi = Vector3.Max(a,Vector3.Max(b,c))/grid.dx;
                for (int z=Mathf.CeilToInt(lo.z-.001f);z<=hi.z+.001f;z++)
                for (int x=Mathf.CeilToInt(lo.x-.001f);x<=hi.x+.001f;x++)
                {
                    float u = x*grid.dx-a.x, v = z*grid.dx-a.z;
                    float s = (v*ac.x-u*ac.z)/area;
                    float t = (u*ab.z-v*ab.x)/area;
                    if (s<-.0002f || t<-.0002f || s+t>1.0002f) continue;
                    int k = (z-grid.z0)*grid.width+x-grid.x0;
                    float y = a.y+ab.y*s+ac.y*t;
                    if (grid.floor[k]==Outside || y>grid.floor[k]) grid.floor[k] = y;
                }
            }
        }

        public float3 Point(int k) => new float3((k%width+x0)*dx,floor[k],(k/width+z0)*dx);
        public int Key(float3 p) => math.clamp((int)math.round(p.z/dx)-z0,1,rows-2)*width+
                                    math.clamp((int)math.round(p.x/dx)-x0,1,width-2);

        [BurstCompile]
        public static void Connect(ref RunoffGrid grid, in WaterTerrain bed, in NativeArray<int> drains)
        {
            grid.pending = new NativeArray<int>(drains.Length,Allocator.Persistent);
            for (int k=0;k<grid.floor.Length;k++)
            {
                if (grid.floor[k]==Outside) continue;
                var p = grid.world.MultiplyPoint3x4(grid.Point(k));
                var s = bed.Read(p);
                if (s.mm==0 || p.y>s.stage+.012f) continue;
                int sink = drains[s.node];
                if (sink>0) grid.address[k] = -sink;
            }
            grid.banks = new NativeList<Bank>(8192,Allocator.Persistent);
            for (int k=0;k<grid.address.Length;k++)
            {
                if (grid.address[k]>=0) continue;
                int4 near = k+new int4(-1,1,-grid.width,grid.width);
                for (int i=0;i<4;i++)
                {
                    int j = near[i];
                    if (grid.address[j]!=0 || grid.floor[j]==Outside) continue;
                    var p = grid.Point(k);
                    var sample = bed.Read(grid.world.MultiplyPoint3x4(p));
                    grid.banks.Add(new Bank {
                        node=-grid.address[k]-1, dry=j, stage=(float)sample.stage-grid.world.m13,
                        direction=(grid.Point(j)-p).xz/grid.dx
                    });
                }
            }
        }

        public float Depth(int k)
        {
            int slot = address[k];
            return slot>0 ? (float)water[slot-1].depth : 0;
        }

        // Extend a still pool just far enough to intersect the adjacent
        // bank at its true waterline. A negative signed depth is a clipping
        // coordinate only. It never enters the volume or pressure solve.
        float DryEdge(int k)
        {
            float y = floor[k];
            if (address[k]<0 || y==Outside) return y;
            float sum = 0, weight = 0;
            for (int j=0;j<6;j++)
            {
                int delta = j<2 ? 1 : j<4 ? width : width-1;
                int n = k+((j&1)==0 ? delta : -delta);
                if ((uint)n>=address.Length || address[n]<=0) continue;
                var c = water[address[n]-1];
                if (c.depth<.001) continue;
                float still = math.saturate(1-.32f*math.lengthsq(c.Velocity));
                float w = (float)c.depth*still;
                sum += w*math.clamp(floor[n]+(float)c.depth-y,-.32f,0);
                weight += w;
            }
            return y+sum/math.max(weight,.015f);
        }

        // Use the same damped compression in collision and geometry.
        // The stored depth remains the volume per horizontal area.
        public float Top(int k)
        {
            if (Depth(k)<.001f) return DryEdge(k);
            var c = water[address[k]-1];
            float depth = (float)c.depth;
            return floor[k]+depth+math.clamp(c.strain,-depth*.48f,depth*.8f);
        }

        // Include the height when choosing a side of an edge. Rounding the
        // footprint alone can put a hit at the foot of a cliff on its roof.
        public int Nearest(float3 p)
        {
            int key = Key(p);
            if (math.abs(p.y-floor[key])<.14f) return key;
            int best = key;
            float score = float.MaxValue;
            for (int z=-1;z<=1;z++)
            for (int x=-1;x<=1;x++)
            {
                int k = key+z*width+x;
                if (floor[k]==Outside) continue;
                float3 d = Point(k)-p;
                float sq = math.lengthsq(d.xz)+math.min(1,d.y*d.y);
                if (sq<score) { score=sq; best=k; }
            }
            return best;
        }

        // At a block edge the high point has a flat tread behind it.
        // Keep continuous, steep hillside triangles in the slope solver.
        public bool Lip(int high,int low) => floor[high]-floor[low]>.42f &&
            math.abs(floor[high]-floor[2*high-low])<.0005f;

        bool Split(int a,int b) => Lip(a,b) || Lip(b,a);

        // Use the same diagonal as the terrain, including for a stretched
        // crest whose visual position lies between four simulation points.
        public bool Triangle(float2 position,out int3 keys,out float3 weights)
        {
            keys = 0;
            weights = 0;
            float2 coord = position/dx-new float2(x0,z0);
            int2 corner = (int2)math.floor(coord);
            if (corner.x<2 || corner.y<2 || corner.x>=width-3 || corner.y>=rows-3) return false;
            float2 uv = coord-corner;
            int a = corner.y*width+corner.x, step = 1;
            if (uv.x+uv.y>1)
            {
                a += width+1;
                step = -1;
                uv = 1-uv;
            }
            keys = new int3(a,a+step,a+step*width);
            weights = new float3(1-uv.x-uv.y,uv);
            return true;
        }

        public bool Continuous(int3 k) => !Split(k.x,k.y) && !Split(k.x,k.z) && !Split(k.y,k.z);
        public float Bed(int3 k,float3 w) => math.dot(w,new float3(floor[k.x],floor[k.y],floor[k.z]));

        public bool Surface(float3 p,RaycastHit[] hits,out float level,bool fromAbove=false)
        {
            level = 0;
            if (water.Length==0 || !Triangle(p.xz,out var k,out var w)) return false;
            float3 depths = new float3(Depth(k.x),Depth(k.y),Depth(k.z));
            if (math.cmax(depths)<.006f) return false;
            float y, h;
            if (math.cmax(new float3(floor[k.x],floor[k.y],floor[k.z]))==Outside) return false;
            if (Continuous(k))
            {
                y = Bed(k,w);
                h = math.dot(w,new float3(Top(k.x),Top(k.y),Top(k.z)))-y;
            }
            else
            {
                // A single triangle can straddle a vertical step. Only here
                // query the exact collider to choose the upper or lower film.
                Vector3 from = world.MultiplyPoint3x4(p);
                from.y = 96;
                int count = Physics.RaycastNonAlloc(from,Vector3.down,hits,110,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                y = -Outside;
                for (int i=0;i<count;i++)
                    if (hits[i].collider is not CharacterController)
                        y = math.max(y,local.MultiplyPoint3x4(hits[i].point).y);
                if (y==-Outside) return false;
                int site = Nearest(new float3(p.x,y,p.z));
                if (math.abs(floor[site]-y)>.42f) return false;
                h = Top(site)-floor[site];
            }
            level = y+h;
            return h>=.006f && (fromAbove || (p.y>=y-.115f && p.y<=level+.016f));
        }

        // Model the submerged part of the lower body as a loss of available
        // cross-section. Uphill water divides around a stationary character,
        // even when there is no input to generate a footfall.
        void Displace()
        {
            if (body.y==Outside) return;
            int center = Key(body);
            const float radius = .63f;
            int span = (int)math.ceil(radius/dx);
            for (int z=-span;z<=span;z++)
            for (int x=-span;x<=span;x++)
            {
                int k = center+x+z*width;
                if ((uint)k>=address.Length || address[k]<=0) continue;
                var c = water[address[k]-1];
                float3 d = Point(k)-body;
                float immersion = math.min((float)c.depth,(float)c.depth+d.y);
                if (immersion<=0 || d.y>.6f) continue;
                float fraction = math.saturate(1-math.lengthsq(d.xz)/(radius*radius));
                c.pressure = fraction*math.min(.21f,.75f*immersion);
                water[address[k]-1] = c;
            }
        }

        public void ClearArrivals()
        {
            for (int i=0;i<arrivals.Length;i++) pending[-address[arrivals[i].key]-1]=0;
            arrivals.Clear();
        }

        void Receive(int k,double volume,float2 velocity,float air)
        {
            int slot = address[k];
            if (slot<0)
            {
                inflow[-slot-1] += volume;
                momentum[-slot-1] += velocity*(float)volume;
                int index = pending[-slot-1];
                if (index==0)
                {
                    arrivals.Add(new Arrival { key=k });
                    pending[-slot-1] = index = arrivals.Length;
                }
                var a = arrivals[index-1];
                a.strength += (float)volume*(2.1f+math.min(5,math.length(velocity))*1.13f);
                arrivals[index-1] = a;
                return;
            }
            if (slot==0)
            {
                water.Add(new Column { key=k });
                address[k] = slot = water.Length;
            }
            ref var c = ref water.ElementAt(slot-1);
            double h = volume/(dx*dx);
            c.change += h;
            c.momentum += (float)h*velocity;
            c.received += (float)h;
            float part = (float)(h/(c.received+c.depth));
            c.foam = math.max(c.foam,air*math.min(1,part*3));
        }

        // Spread a finite discharge over the footprint of the incoming jet.
        // Renormalise after excluding rocks. A cosmetic fan or a second
        // collision ray must never contribute water a second time.
        [BurstCompile]
        public static void Deposit(ref RunoffGrid grid, in Vector3 position, in Vector3 velocity,
                                   double volume,float radius,bool wall)
        {
            float3 p = grid.local.MultiplyPoint3x4(position);
            float3 v = grid.local.MultiplyVector(velocity);
            // Close the outer edge of the playable height field. Jets can
            // clear the lip and land outside the last terrain tile.
            p.x = math.clamp(p.x,(grid.x0+3)*grid.dx,(grid.x0+grid.width-4)*grid.dx);
            p.z = math.clamp(p.z,(grid.z0+3)*grid.dx,(grid.z0+grid.rows-4)*grid.dx);
            int center = grid.Key(p);
            if (!wall && grid.address[center]==0) center = grid.Nearest(p);
            if (grid.floor[center]==Outside) return;
            float head = p.y-grid.floor[center]-grid.Depth(center);
            if (grid.address[center]>=0 && head>.42f)
            {
                grid.falls.Add(new Fall { key=center, start=p, volume=volume, velocity=v.xz,
                    duration=math.sqrt(2*head/Gravity) });
                return;
            }
            if (radius<grid.dx)
            {
                grid.Receive(center,volume,v.xz,1);
                return;
            }
            int span = math.min(3,(int)math.ceil(radius/grid.dx));
            double sum = 0;
            for (int pass=0;pass<2;pass++)
            for (int z=-span;z<=span;z++)
            for (int x=-span;x<=span;x++)
            {
                int k = center+z*grid.width+x;
                float3 d = grid.Point(k)-p;
                // At the waterline use a horizontal footprint. A high
                // swell must not concentrate the whole jet at one vertex.
                if (grid.address[center]<0)
                {
                    if (grid.address[k]>=0) continue;
                    d.y = 0;
                }
                float w = math.max(0,1-math.lengthsq(d)/(radius*radius));
                if (w<=0) continue;
                w *= w;
                if (pass==0) sum += w;
                else
                {
                    float2 outwards = math.normalizesafe(d.xz);
                    grid.Receive(k,volume*(w/sum),v.xz+outwards*1.7f,1);
                }
            }
            if (sum==0) grid.Receive(center,volume,v.xz,1);
        }

        // Pressure only depends on the state at the start of the tick. Plan
        // the four faces together without touching the receiving columns.
        public struct Flux
        {
            public float4 outgoing, share;
            public float travel, curvature;
        }

        [BurstCompile]
        struct PlanFlux : IJobParallelFor
        {
            [ReadOnly] public RunoffGrid grid;
            [WriteOnly] public NativeArray<Flux> plans;

            public void Execute(int i) => plans[i] = grid.Plan(i);
        }

        Flux Plan(int i)
        {
            var c = water[i];
            if (c.depth<=0) return default;
            int k = c.key;
            float h = (float)c.depth;
            float4 outgoing = 0;
            float4 share = 0;
            int drainTo = -1;
            float best = 0, curvature = 0;
            int4 keys = k+new int4(-1,1,-width,width);
            for (int j=0;j<4;j++)
            {
                int to = keys[j];
                int slot = address[to];
                // Back pressure from the adjacent lake holds the front
                // until the surface drops and the slope drains back.
                float tail = slot<0 ? math.max(0,(float)lakeDepth[-slot-1]-.014f) : 0;
                float step = floor[to]+tail-floor[k];
                var n = slot>0 ? water[slot-1] : default;
                // Only pass short waves through the submerged part of a
                // common face. The signed curvature cancels across it.
                float shared = math.min(h-math.max(0,step),(float)n.depth+math.min(0,step));
                curvature += math.clamp(shared,0,.43f)*(n.strain-c.strain);
                if (step>=h || floor[to]==Outside) continue;
                float head = h-(float)n.depth-step+c.pressure-n.pressure;
                // Gravity projected along the slope, in game units. Limit
                // the pressure term in very deep holes, not the stored mass.
                // Keep the two-dimensional gravity wave Courant number
                // below one even when a closed depression gets very deep.
                float effective = math.min(Gravity,.36f*dx*dx/(Step*Step*math.max(h,(float)n.depth)));
                float accel = effective*math.clamp(head*math.rsqrt(dx*dx+step*step),-1.5f,1.5f);
                float u = c.speed[j]-n.speed[j^1]+Step*accel;
                if (u<=0) continue;
                // A thinning film loses momentum faster. Contact-line pinning
                // holds a shallow pool together until its leading rim breaks.
                if (slot>=0 && n.depth<=0 && h<.018f && step>-.003f && u<.5f) continue;
                float drag = .7f+.28f*u+.022f/(.006f+h);
                u = math.min(MaxSpeed,u/(1+drag*Step));
                outgoing[j] = u;
                if (head>best && (step<-.0005f || slot<0))
                {
                    best = head;
                    drainTo = j;
                }
                share[j] = u*(Step/dx)*math.saturate(1-math.max(0,step)/h);
            }
            float sum = math.csum(share);
            float factor = math.min(1,.94f/math.max(sum,.000001f));
            // A submillimetre trickle travels as a whole. Accumulate its
            // travelled distance first. Moving one cell on every tick
            // regardless of speed leaves a false wet streak far ahead.
            if (h<.0015f)
            {
                share = 0;
                if (drainTo>=0)
                {
                    c.travel += outgoing[drainTo]*(Step/dx);
                    if (c.travel>=1)
                    {
                        share[drainTo] = 1;
                        c.travel = 0;
                    }
                }
                factor = 1;
            }
            else c.travel = 0;
            return new Flux { outgoing=outgoing, share=share*factor, travel=c.travel, curvature=curvature };
        }

        // Commit in list order. Receive may create a new wet column, or
        // collect several transfers into one lake inlet in the same tick.
        void Transport(int i,in Flux plan)
        {
            var c = water[i];
            if (c.depth<=0) return;
            int k = c.key;
            int4 keys = k+new int4(-1,1,-width,width);
            double remaining = c.depth;
            for (int j=0;j<4;j++)
            {
                if (plan.share[j]<=0) continue;
                int to = keys[j];
                double amount = math.min(remaining,c.depth*plan.share[j]);
                remaining -= amount;
                float drop = floor[k]-floor[to]-Depth(to);
                float2 dir = new float2(j==0?-1:j==1?1:0,j==2?-1:j==3?1:0);
                // Crossing an x face also carries the z component of
                // momentum, and vice versa. Retain diagonal flow on a slope.
                float2 tangent = c.Velocity-dir*math.dot(c.Velocity,dir);
                float2 flow = dir*plan.outgoing[j]+tangent*.84f;
                if (drop>.08f && Lip(k,to))
                {
                    var start = Point(k);
                    start.xz += dir*(dx*.56f);
                    falls.Add(new Fall { key=to, start=start, volume=amount*(dx*dx),
                        velocity=flow, duration=math.sqrt(2*drop/Gravity) });
                }
                else Receive(to,amount*(dx*dx),flow*.87f,c.foam*.96f);
            }
            // Receive can grow the list and can have updated this column
            // through earlier neighbours. Do not keep a ref across it.
            c.change -= c.depth-remaining;
            c.next = plan.outgoing;
            c.travel = plan.travel;
            c.rate += Step*Gravity*plan.curvature/(dx*dx);
            water[i] = c;
        }

        void Settle(int i)
        {
            ref var c = ref water.ElementAt(i);
            double next = c.depth+c.change;
            if (next<=0)
            {
                address[c.key] = 0;
                water.RemoveAtSwapBack(i);
                if (i<water.Length) address[water[i].key] = i+1;
                return;
            }

            // Mix the incoming and retained momentum by mass. Adding the
            // full incoming speed each step would accelerate a level film.
            float retained = math.max(0,1-c.received/(float)next);
            float2 impulse = c.push+c.momentum/(float)next;
            c.speed = math.clamp(c.next*retained+
                new float4(-impulse.x,impulse.x,-impulse.y,impulse.y),0,MaxSpeed);
            // The vertical mode lags changes of depth and rebounds at impact.
            float squeeze = math.clamp((float)c.change,-.08f,.08f);
            float pool = math.smoothstep(.012f,.085f,(float)next);
            float spring = math.lerp(195,24,pool);
            float drag = math.lerp(12,3.4f,pool);
            c.rate += -11*squeeze-Step*(spring*c.strain+drag*c.rate);
            c.rate = math.clamp(c.rate,-2.2f,2.2f);
            float limit = math.min(.091f,(float)next*.46f);
            c.strain = math.clamp(c.strain+Step*c.rate,-limit,limit);
            c.foam = math.saturate(c.foam*.972f+math.abs(squeeze)*1.35f);
            c.depth = next;
            c.change = 0;
            c.push = c.momentum = 0;
            c.received = c.pressure = 0;
            c.next = 0;
        }

        // Broad-crested spill across a wet/dry face. Transfer only real
        // surplus, leaving the underlying spring and its resting shoreline
        // untouched. A single coarse column can serve several fine faces.
        void Overtop()
        {
            double area = 9*dx*dx;
            for (int i=0;i<banks.Length;i++)
            {
                var edge = banks[i];
                double rise = lakeDepth[edge.node];
                if (rise<=.032) continue;
                float rim = math.max(edge.stage+.032f,floor[edge.dry]+Depth(edge.dry));
                float head = (float)rise+edge.stage-rim;
                if (head<=.001f) continue;
                float speed = math.sqrt(Gravity*head);
                double volume = math.min(.55f*head*speed*dx*Step,(rise-.032)*area);
                lakeDepth[edge.node] -= volume/area;
                returnedToLand += volume;
                Receive(edge.dry,volume,edge.direction*speed,.24f);
            }
        }

        [BurstCompile]
        static void Prepare(ref RunoffGrid grid)
        {
            for (int i=grid.falls.Length-1;i>=0;i--)
            {
                var f = grid.falls[i];
                f.age += Step;
                if (f.age<f.duration) grid.falls[i] = f;
                else
                {
                    grid.Receive(f.key,f.volume,f.velocity*.38f,1);
                    grid.falls.RemoveAtSwapBack(i);
                }
            }
            grid.Overtop();
            grid.Displace();
        }

        [BurstCompile]
        static void Apply(ref RunoffGrid grid,in NativeArray<Flux> plans)
        {
            for (int i=0;i<plans.Length;i++) grid.Transport(i,plans[i]);
            for (int i=grid.water.Length-1;i>=0;i--) grid.Settle(i);
        }

        public static void Advance(ref RunoffGrid grid,ref NativeList<Flux> scratch)
        {
            Prepare(ref grid);
            int count = grid.water.Length;
            if (count==0) return;
            scratch.ResizeUninitialized(count);
            var plans = scratch.AsArray();
            var job = new PlanFlux { grid=grid, plans=plans };
            if (count<1024) job.Run(count);
            else job.Schedule(count,128).Complete();
            Apply(ref grid,plans);
        }

        public void Dispose()
        {
            if (banks.IsCreated) banks.Dispose();
            if (pending.IsCreated) pending.Dispose();
            if (arrivals.IsCreated) arrivals.Dispose();
            if (falls.IsCreated) falls.Dispose();
            if (water.IsCreated) water.Dispose();
            if (address.IsCreated) address.Dispose();
            if (floor.IsCreated) floor.Dispose();
        }
    }
}
