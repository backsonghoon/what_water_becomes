using Unity.Burst;
using Unity.Collections;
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
        public double strongest;
        public int entry;

        public struct Column
        {
            public int key;
            public double depth, change;
            public float4 next;
            public float4 speed; // outgoing face velocities in -x,+x,-z,+z order
            public float2 push, momentum;
            public float received, pressure;
            public float foam, strain, rate;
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
            for (int k=0;k<grid.floor.Length;k++)
            {
                if (grid.floor[k]==Outside) continue;
                var p = grid.world.MultiplyPoint3x4(grid.Point(k));
                var s = bed.Read(p);
                if (s.mm==0 || p.y>s.stage+.012f) continue;
                int sink = drains[s.node];
                if (sink>0) grid.address[k] = -sink;
            }
        }

        public float Depth(int k)
        {
            int slot = address[k];
            return slot>0 ? (float)water[slot-1].depth : 0;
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

        public bool Surface(float3 p,RaycastHit[] hits,out float level)
        {
            level = 0;
            if (water.Length==0 || !Triangle(p.xz,out var k,out var w)) return false;
            float3 depths = new float3(Depth(k.x),Depth(k.y),Depth(k.z));
            if (math.cmax(depths)<.006f) return false;
            float y, h;
            if (Continuous(k))
            {
                y = Bed(k,w);
                h = math.dot(w,depths);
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
                h = Depth(site);
            }
            level = y+h;
            return h>=.006f && p.y>=y-.115f && p.y<=level+.016f;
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

        void Receive(int k,double volume,float2 velocity,float air)
        {
            int slot = address[k];
            if (slot<0)
            {
                inflow[-slot-1] += volume;
                momentum[-slot-1] += velocity*(float)volume;
                if (volume>strongest)
                {
                    entry = k;
                    strongest = volume;
                }
                return;
            }
            if (slot==0)
            {
                water.Add(new Column { key=k });
                address[k] = slot = water.Length;
            }
            var c = water[slot-1];
            double h = volume/(dx*dx);
            c.change += h;
            c.momentum += (float)h*velocity;
            c.received += (float)h;
            float part = (float)(h/(c.received+c.depth));
            c.foam = math.max(c.foam,air*math.min(1,part*3));
            water[slot-1] = c;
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
            // clear the lip and hit the hidden foundation past the last tile.
            p.x = math.clamp(p.x,(grid.x0+3)*grid.dx,(grid.x0+grid.width-4)*grid.dx);
            p.z = math.clamp(p.z,(grid.z0+3)*grid.dx,(grid.z0+grid.rows-4)*grid.dx);
            int center = grid.Key(p);
            if (!wall && grid.Depth(center)<=0) center = grid.Nearest(p);
            if (grid.floor[center]==Outside) return;
            float head = p.y-grid.floor[center]-grid.Depth(center);
            if (head>.42f)
            {
                grid.falls.Add(new Fall { key=center, start=p, volume=volume, velocity=v.xz,
                    duration=math.sqrt(2*head/Gravity) });
                return;
            }
            if (grid.address[center]<0 || radius<grid.dx)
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

        // Opposite cells compute the same signed pressure step on a face.
        // Keep the positive part on the donor only. Subtract exactly the
        // volume delivered to the other column, a waterfall or a river node.
        void Transport(int i)
        {
            var c = water[i];
            if (c.depth<=0) return;
            int k = c.key;
            float h = (float)c.depth;
            float4 outgoing = 0;
            float4 share = 0;
            int drainTo = -1;
            float best = 0;
            int4 keys = k+new int4(-1,1,-width,width);
            for (int j=0;j<4;j++)
            {
                int to = keys[j];
                int slot = address[to];
                float step = floor[to]-floor[k];
                if (step>=h || floor[to]==Outside) continue;
                var n = slot>0 ? water[slot-1] : default;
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
            // Drain the last moving film in one transfer instead of leaving
            // a trail of infinitesimal, permanently active columns.
            // Below a millimetre and a half, coalesce into one downslope
            // neighbour. Splitting again here produces exponentially many
            // sub-pixel streams without transporting appreciable volume.
            if (h<.0015f)
            {
                share = 0;
                if (drainTo>=0) share[drainTo] = 1;
                factor = 1;
            }
            double remaining = c.depth;
            for (int j=0;j<4;j++)
            {
                if (share[j]<=0) continue;
                int to = keys[j];
                double amount = math.min(remaining,c.depth*(share[j]*factor));
                remaining -= amount;
                float drop = floor[k]-floor[to]-Depth(to);
                float2 dir = new float2(j==0?-1:j==1?1:0,j==2?-1:j==3?1:0);
                float2 flow = dir*outgoing[j];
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
            c.next = outgoing;
            water[i] = c;
        }

        void Settle(int i)
        {
            var c = water[i];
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
            c.rate += -16*squeeze-Step*(320*c.strain+13*c.rate);
            c.strain = math.clamp(c.strain+Step*c.rate,-.08f,.095f);
            c.foam = math.saturate(c.foam*.972f+math.abs(squeeze)*1.35f);
            c.depth = next;
            c.change = 0;
            c.push = c.momentum = 0;
            c.received = c.pressure = 0;
            c.next = 0;
            water[i] = c;
        }

        [BurstCompile]
        public static void Advance(ref RunoffGrid grid)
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
            grid.Displace();
            int count = grid.water.Length;
            for (int i=0;i<count;i++) grid.Transport(i);
            for (int i=grid.water.Length-1;i>=0;i--) grid.Settle(i);
        }

        public void Dispose()
        {
            if (falls.IsCreated) falls.Dispose();
            if (water.IsCreated) water.Dispose();
            if (address.IsCreated) address.Dispose();
            if (floor.IsCreated) floor.Dispose();
        }
    }
}
