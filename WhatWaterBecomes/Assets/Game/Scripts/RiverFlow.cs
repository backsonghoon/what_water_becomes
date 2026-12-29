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
        readonly float2 right, forward;
        readonly float spacing;
        float elapsed, time;
        bool dirty;

        struct Cell
        {
            public float bed, rest, riffle, seed;
            public float2 drift;
            public int4 neighbour;
        }

        public RiverFlow(ValleyRiver river, WaterTerrain terrain, Vector3[] v, Vector4[] data)
        {
            spacing = river.spacing;
            var frame = river.transform;
            right = new float2(frame.right.x,frame.right.z);
            forward = new float2(frame.forward.x,frame.forward.z);
            int n = v.Length;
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
                cells[i] = new Cell { bed=p.y-h, rest=h, drift=drift,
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

        public void Advance(float dt)
        {
            elapsed += Mathf.Min(.15f,dt);
            while (elapsed>=Step)
            {
                time += Step;
                elapsed -= Step;
                Integrate(cells,ref state,ref change,ref current,right,forward,spacing,time);
                dirty = true;
            }
            if (dirty) Upload();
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
            if (state.IsCreated) state.Dispose();
            if (change.IsCreated) change.Dispose();
            if (cells.IsCreated) cells.Dispose();
            if (current.IsCreated) current.Dispose();
            if (texture) Object.Destroy(texture);
        }
    }
}
