using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace WhatWaterBecomes
{
    // Cell-centred shallow water on the wet portion of the authored mesh.
    // Audusse et al. (2004), hydrostatic reconstruction at each common face.
    // Conserved variables: h, h*u, h*v, h*foam. Velocities here are local
    // to the valley. No dependency on the player, camera or visible region.
    [BurstCompile]
    internal sealed class RiverFlow : System.IDisposable
    {
        public const float Step = 1f/30;
        const float G = ValleyRiver.Gravity;
        const int Open = -2;
        public const int TextureWidth = 256;
        public readonly Texture2D texture;
        public NativeArray<float4> current; // world vx, vz, change of level, foam
        NativeArray<float4> state, change;
        NativeArray<Cell> cells;
        // The spring replaces base water. Jet water has a separate continuity
        // equation with no recharge, sink or clamp. Depth is in metres.
        NativeArray<double> pulse, exchange;
        NativeArray<float> rise;
        NativeArray<float2> discharge;
        NativeArray<float> displacement;
        readonly Transform frame;
        NativeArray<double> inflow;
        NativeArray<float2> momentum;
        public double AddedVolume { get; private set; }
        readonly float2 right, forward;
        readonly float spacing;
        float elapsed, time;
        bool dirty;

        struct Cell
        {
            public float bed, rest, riffle, seed;
            public float2 drift, site;
            public int4 neighbour;
        }

        public RiverFlow(ValleyRiver river, WaterTerrain terrain, Vector3[] v, Vector4[] data, ref RunoffGrid ground)
        {
            spacing = river.spacing;
            frame = river.transform;
            right = new float2(frame.right.x,frame.right.z);
            forward = new float2(frame.forward.x,frame.forward.z);
            int n = v.Length;
            rise = terrain.rise;
            pulse = new NativeArray<double>(n,Allocator.Persistent);
            exchange = new NativeArray<double>(n,Allocator.Persistent);
            inflow = new NativeArray<double>(n,Allocator.Persistent);
            discharge = new NativeArray<float2>(n,Allocator.Persistent);
            displacement = new NativeArray<float>(n,Allocator.Persistent);
            current = new NativeArray<float4>(n,Allocator.Persistent);
            state = new NativeArray<float4>(n,Allocator.Persistent);
            change = new NativeArray<float4>(n,Allocator.Persistent);
            cells = new NativeArray<Cell>(n,Allocator.Persistent);
            var lo = Vector3.positiveInfinity;
            var hi = Vector3.negativeInfinity;
            foreach (var p in v) { lo = Vector3.Min(lo,p); hi = Vector3.Max(hi,p); }
            int width = Mathf.RoundToInt((hi.x-lo.x)/spacing)+3;
            int rows = Mathf.RoundToInt((hi.z-lo.z)/spacing)+3;
            using var scratch = new NativeArray<int>(width*rows,Allocator.Temp);
            var lookup = scratch;
            int Key(Vector3 p) => (1+Mathf.RoundToInt((p.z-lo.z)/spacing))*width+
                1+Mathf.RoundToInt((p.x-lo.x)/spacing);
            for (int i=0;i<n;i++)
            {
                var p = v[i];
                if (data[i].z<WaterTerrain.MinDepth) continue;
                float h = math.min(data[i].z,terrain.ColumnAtNode(frame.TransformPoint(p),i));
                if (h<=0) continue;
                var drift = new float2(data[i].x,data[i].y);
                lookup[Key(p)] = i+1;
                cells[i] = new Cell { bed=p.y-h, rest=h, drift=drift, site=new float2(p.x,p.z),
                    riffle=data[i].w, seed=p.x*1.53f+p.z*2.51f };
                state[i] = new float4(h,h*drift.x,h*drift.y,0);
                current[i] = new float4(right*drift.x+forward*drift.y,0,0);
            }
            for (int i=0;i<n;i++)
            {
                var c = cells[i];
                if (c.rest<=0) continue;
                int k = Key(v[i]);
                c.neighbour = new int4(k%width==1 ? Open:lookup[k-1]-1,
                    k%width==width-2 ? Open:lookup[k+1]-1,
                    k/width==1 ? Open:lookup[k-width]-1,
                    k/width==rows-2 ? Open:lookup[k+width]-1);
                // A sliver between rocks with no wet face has no transport.
                // Keep its local surface, without injecting a false current.
                if (math.all(c.neighbour<0))
                {
                    cells[i] = default;
                    state[i] = current[i] = default;
                }
                else cells[i] = c;
            }
            // A wet triangle can have a dry vertex nearest the hit. Redirect
            // those shoreline samples to the nearest transporting column.
            using var drains = new NativeArray<int>(n,Allocator.Temp);
            var outlets = drains;
            for (int i=0;i<n;i++)
            {
                if (cells[i].rest>0)
                {
                    outlets[i] = i+1;
                    continue;
                }
                int k = Key(v[i]), best = int.MaxValue;
                for (int z=-2;z<=2;z++)
                for (int x=-2;x<=2;x++)
                {
                    int d = x*x+z*z;
                    int j = k+z*width+x;
                    if (d>=best || (uint)j>=lookup.Length || math.abs(j%width-k%width)>2) continue;
                    int slot = lookup[j];
                    if (slot>0 && cells[slot-1].rest>0)
                    {
                        best = d;
                        outlets[i] = slot;
                    }
                }
            }
            momentum = new NativeArray<float2>(n,Allocator.Persistent);
            ground.lakeDepth = pulse;
            ground.inflow = inflow;
            ground.momentum = momentum;
            RunoffGrid.Connect(ref ground,terrain,drains);
            texture = new Texture2D(TextureWidth,(n+TextureWidth-1)/TextureWidth,TextureFormat.RGBAHalf,false,true) {
                name = "River velocity, stage and foam", hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point
            };
            Upload();
        }

        // Equal and opposite mass transport. Subtracting the reconstructed
        // pressure separately for each side includes the bed-slope source
        // and cancels exactly at a still, level surface over irregular ground.
        static void Face(int a,int b,float2 normal, in NativeArray<Cell> nodes,
                         in NativeArray<float4> water, ref NativeArray<float4> delta)
        {
            var l = nodes[a]; var r = nodes[b];
            var q = water[a]; var t = water[b];
            float2 vl = q.yz/q.x, vr = t.yz/t.x;
            float bed = math.max(l.bed,r.bed);
            float hl = math.max(0,q.x+(l.bed-bed)), hr = math.max(0,t.x+(r.bed-bed));
            float ul = math.dot(vl,normal), ur = math.dot(vr,normal);
            float speed = math.max(math.abs(ul)+math.sqrt(G*hl),math.abs(ur)+math.sqrt(G*hr));
            // Local Lax-Friedrichs (Rusanov) flux.
            float mass = .5f*(hl*(ul+speed)+hr*(ur-speed));
            float2 advection = .5f*(hl*(ul+speed)*vl+hr*(ur-speed)*vr);
            float2 pressure = normal*(.25f*G*(hr*hr-hl*hl));
            float2 left = advection+pressure;
            float2 right = advection-pressure;
            float foam = mass*(mass>0?q.w/q.x:t.w/t.x);
            delta[a] -= new float4(mass,left,foam);
            delta[b] += new float4(mass,right,foam);
        }

        static float4 Boundary(int type,float2 outward,float4 q)
        {
            float2 v = q.yz/q.x;
            float u = math.dot(v,outward);
            if (type==Open) return q*u;
            // Mirrored normal momentum at dry solid faces.
            float reflected = u*(u+math.abs(u)+math.sqrt(G*q.x))*q.x;
            return new float4(0,outward*reflected,0);
        }

        [BurstCompile(FloatMode=FloatMode.Fast)]
        static void Integrate(in NativeArray<Cell> nodes, ref NativeArray<float4> water,
                              ref NativeArray<float4> delta, ref NativeArray<float4> output,
                              in float2 right, in float2 forward, float dx, float time)
        {
            float2 x = new float2(1,0), z = new float2(0,1);
            for (int i=0;i<nodes.Length;i++)
            {
                var c = nodes[i];
                if (c.rest<=0) continue;
                var n = c.neighbour;
                float4 q = water[i];
                if (n.x<0) delta[i] -= Boundary(n.x,-x,q);
                if (n.z<0) delta[i] -= Boundary(n.z,-z,q);
                if (n.y<0) delta[i] -= Boundary(n.y,x,q);
                else Face(i,n.y,x,nodes,water,ref delta);
                if (n.w<0) delta[i] -= Boundary(n.w,z,q);
                else Face(i,n.w,z,nodes,water,ref delta);
            }
            // Spring-fed open system. Distributed recharge and river drag
            // maintain the designed ankle-depth stage.
            // With dx=.75 and |u|<=2.7, h<=.238, the two-axis CFL is <.47.
            for (int i=0;i<nodes.Length;i++)
            {
                var c = nodes[i];
                if (c.rest<=0) continue;
                float4 next = water[i]+delta[i]*(Step/dx);
                delta[i] = 0;
                float h = math.lerp(next.x,c.rest,Step*2.32f);
                h = math.clamp(h,math.max(.008f,c.rest*.56f),math.min(.238f,c.rest*1.34f));
                float2 v = next.yz/math.max(.012f,next.x);
                float turbulence = c.riffle;
                float eddy = math.sin(time*3.7f+c.seed);
                float2 forcing = c.drift + turbulence*.32f*eddy*new float2(c.drift.y,-c.drift.x);
                v = math.lerp(v,forcing,Step*(3.2f+1.6f*turbulence));
                v *= math.min(1,2.7f*math.rsqrt(math.max(.001f,math.lengthsq(v))));
                float air = next.w/math.max(.012f,next.x);
                float breaking = math.max(0,math.length(v)-1.43f)*.18f;
                float bubbles = math.saturate(air*(1-Step*.93f)+Step*(breaking+
                    turbulence*turbulence*(1.5f+.55f*eddy)));
                water[i] = new float4(h,v*h,bubbles*h);
                output[i] = new float4(right*v.x+forward*v.y,h-c.rest,bubbles);
            }
        }

        // The spring maintains its base discharge. Transport the perturbation
        // separately so recharge cannot erase a bucket of delivered water.
        // Each face stores one signed discharge (m²/s). Pressure accelerates
        // it out of a mound and inertia carries it through equilibrium.
        // Local negative anomalies mean displaced *existing* water, never
        // negative total depth. There is no global mixing or height reset.
        static float Flux(int i,int j,float velocity,ref float old,float dx,
                          in NativeArray<double> extra,in NativeArray<Cell> nodes,
                          in NativeArray<float4> water,in NativeArray<float> solid)
        {
            if (j<0) return 0;
            float a = (float)extra[i], b = (float)extra[j];
            float left = water[i].x+a, right = water[j].x+b;
            float step = nodes[j].bed-nodes[i].bed;
            float h = .5f*(math.max(0,left-math.max(0,step))+math.max(0,right+math.min(0,step)));
            // Limit the explicit wave speed in a deep, continually fed basin.
            // This bound affects acceleration only, not stored volume.
            h = math.min(h,.29f*dx*dx/(Step*Step*G));
            float slope = (a-b+solid[i]-solid[j])/dx;
            float drag = .95f+.61f*math.abs(old)/math.max(.045f,h);
            float inertia = (old+Step*G*h*slope)/(1+drag*Step);
            float transport = velocity*math.max(0,velocity>0?a:b);
            // At most a quarter of the mobile column can leave on one
            // face. Four outgoing faces together cannot drain below bed.
            float limit = .24f*dx/Step;
            // Only pressure-driven inertia persists. Carrying the spring's
            // drift or the diffusion flux forward as momentum would add the
            // same current every tick and pump water into distant banks.
            float flux = inertia+transport+.17f*(a-b)/dx;
            float clipped = math.clamp(flux,-math.max(0,right-.006f)*limit,math.max(0,left-.006f)*limit);
            old = inertia+(clipped-flux);
            return clipped;
        }

        [BurstCompile]
        static double Transport(in NativeArray<Cell> cells,ref NativeArray<float4> state,
                                ref NativeArray<double> source,ref NativeArray<float2> momentum,ref NativeArray<double> amount,
                                ref NativeArray<double> change,ref NativeArray<float> stage,
                                ref NativeArray<float4> output,ref NativeArray<float2> faces,
                                ref NativeArray<float> solid,in float3 foot,in float2 right,in float2 forward,float dx)
        {
            double received = 0;
            double area = dx*dx;
            for (int i=0;i<cells.Length;i++)
            {
                var c = cells[i];
                if (c.rest<=0) continue;
                float4 q = state[i];
                // The immersed cross section removes space, not water.
                // Its motion accelerates the columns next to it, and the
                // hollow refills when the player jumps or moves away.
                float falloff = math.saturate(1-math.distancesq(c.site,foot.xz)/.81f);
                float depth = math.max(0,q.x+(float)amount[i]);
                solid[i] = falloff*.64f*math.clamp(depth+c.bed-foot.y,0,math.min(.35f,depth));
                if (source[i]<=0) continue;
                received += source[i];
                float mass = depth*(float)area;
                float2 v = (q.yz*(mass/q.x)+momentum[i])/(mass+(float)source[i]);
                v *= math.min(1,2.7f*math.rsqrt(math.max(.001f,math.lengthsq(v))));
                q.yz = v*q.x;
                q.w = math.min(q.x,q.w+(float)(source[i]/area)*1.9f);
                state[i] = q;
                amount[i] += source[i]/area;
                source[i] = 0;
                momentum[i] = 0;
            }

            for (int i=0;i<cells.Length;i++)
            {
                if (cells[i].rest<=0) continue;
                int4 n = cells[i].neighbour;
                float2 v = state[i].yz/state[i].x;
                var f = faces[i];
                if (n.y>=0)
                {
                    float u = .5f*(v.x+state[n.y].y/state[n.y].x);
                    double moved = Flux(i,n.y,u,ref f.x,dx,amount,cells,state,solid)*(Step/dx);
                    change[i] -= moved;
                    change[n.y] += moved;
                }
                if (n.w>=0)
                {
                    float u = .5f*(v.y+state[n.w].z/state[n.w].x);
                    double moved = Flux(i,n.w,u,ref f.y,dx,amount,cells,state,solid)*(Step/dx);
                    change[i] -= moved;
                    change[n.w] += moved;
                }
                faces[i] = f;
            }

            for (int i=0;i<cells.Length;i++)
            {
                if (cells[i].rest<=0) continue;
                double h = amount[i]+change[i];
                amount[i] = h;
                int4 n = cells[i].neighbour;
                var q = output[i];
                float2 incoming = new float2(n.x<0 ? 0:faces[n.x].x,n.z<0 ? 0:faces[n.z].y);
                float2 surge = (incoming+faces[i])*(.5f/math.max(.05f,state[i].x+(float)h));
                float2 v = q.xy+right*surge.x+forward*surge.y;
                q.xy = v*math.min(1,2.7f*math.rsqrt(math.max(.001f,math.lengthsq(v))));
                q.z += (float)h+solid[i];
                q.w = math.saturate(state[i].w/state[i].x+1.8f*math.abs((float)change[i]));
                output[i] = q;
                stage[i] = q.z;
                change[i] = 0;
            }
            return received;
        }

        public void Advance(float dt,WaterPlayer actor)
        {
            float3 foot = actor && actor.isActiveAndEnabled ?
                frame.InverseTransformPoint(actor.WaterPoint) : Vector3.up*RunoffGrid.Outside;
            elapsed += Mathf.Min(.15f,dt);
            while (elapsed>=Step)
            {
                time += Step;
                elapsed -= Step;
                Integrate(cells,ref state,ref change,ref current,right,forward,spacing,time);
                AddedVolume += Transport(cells,ref state,ref inflow,ref momentum,ref pulse,ref exchange,
                                         ref rise,ref current,ref discharge,ref displacement,foot,right,forward,spacing);
                dirty = true;
            }
            if (dirty) Upload();
        }

        // Remove the water in a detached bead now. The flight owns that
        // volume until the next impact, even when it lands on a dry bank.
        public double Lift(int node,float radius)
        {
            if (cells[node].rest<=0) return 0;
            double area = spacing*spacing;
            double available = math.max(0,state[node].x+pulse[node]-.012)*area;
            double volume = math.min(available*.09,4.188790205*radius*radius*radius);
            if (volume<=0) return 0;
            pulse[node] -= volume/area;
            AddedVolume -= volume;
            return volume;
        }

        // Small return fluxes from spray introduce local momentum and bubbles
        // into the next coarse step without changing the mean water level.
        public void Stir(int node, Vector3 speed, float strength)
        {
            var q = state[node];
            if (q.x<=0) return;
            float2 v = new float2(speed.x,speed.z);
            float s = q.x*math.saturate(strength);
            q.y += math.dot(v,right)*s*.11f;
            q.z += math.dot(v,forward)*s*.11f;
            q.w = math.min(q.x,q.w+s);
            state[node] = q;
        }

        [BurstCompile]
        static void Pack(in NativeArray<float4> src, ref NativeArray<half4> dst)
        {
            for (int i=0;i<src.Length;i++) dst[i] = (half4)src[i];
        }

        void Upload()
        {
            var raw = texture.GetRawTextureData<half4>();
            Pack(current,ref raw);
            texture.Apply(false,false);
            dirty = false;
        }

        public void Dispose()
        {
            if (inflow.IsCreated) inflow.Dispose();
            if (momentum.IsCreated) momentum.Dispose();
            if (discharge.IsCreated) discharge.Dispose();
            if (displacement.IsCreated) displacement.Dispose();
            if (pulse.IsCreated) pulse.Dispose();
            if (exchange.IsCreated) exchange.Dispose();
            if (state.IsCreated) state.Dispose();
            if (change.IsCreated) change.Dispose();
            if (cells.IsCreated) cells.Dispose();
            if (current.IsCreated) current.Dispose();
            if (texture) Object.Destroy(texture);
        }
    }
}
