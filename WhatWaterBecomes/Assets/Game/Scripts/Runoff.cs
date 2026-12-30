using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace WhatWaterBecomes
{
    // Owned by the river, not the mouth, the camera or the splash lifetime.
    internal sealed class Runoff
    {
        RunoffGrid grid;
        NativeList<RunoffGrid.Flux> plans;
        readonly RunoffSurface surface;
        readonly RaycastHit[] hits = new RaycastHit[8];
        float elapsed, sprayDistance, rippleDelay, splashDelay;
        bool immersed;
        public double ReturnedToLand => grid.returnedToLand;

        public Runoff(ValleyRiver owner,RunoffGrid ground)
        {
            grid = ground;
            plans = new NativeList<RunoffGrid.Flux>(grid.water.Capacity,Allocator.Persistent);
            surface = new RunoffSurface(owner,grid.floor.Length);
        }

        public void Pour(Vector3 p,Vector3 normal,Vector3 velocity,double volume,float radius)
        {
            if (volume<=0) return;
            // Put a wall film on the incident side. The drop to its foot
            // takes time. On a hillside preserve the tangential momentum.
            bool wall = normal!=Vector3.zero && Mathf.Abs(normal.y)<.05f;
            if (normal!=Vector3.zero)
            {
                if (wall) p += normal*(grid.dx*.72f);
                velocity = Vector3.ProjectOnPlane(velocity,normal);
            }
            velocity = Vector3.ClampMagnitude(velocity*.105f,3.6f);
            RunoffGrid.Deposit(ref grid,p,velocity,volume,Mathf.Min(.68f,radius),wall);
        }

        public bool Surface(Vector3 point,out float level,bool fromAbove=false)
        {
            float3 p = grid.local.MultiplyPoint3x4(point);
            if (!grid.Surface(p,hits,out level,fromAbove)) return false;
            level += point.y-p.y;
            return true;
        }

        public bool Sample(Vector3 foot,out float level,out Vector3 velocity)
        {
            velocity = Vector3.zero;
            if (!Surface(foot,out level)) return false;
            int k = grid.Key(grid.local.MultiplyPoint3x4(foot));
            int slot = grid.address[k];
            if (slot>0)
            {
                float2 v = grid.water[slot-1].Velocity;
                velocity = grid.world.MultiplyVector(new Vector3(v.x,0,v.y));
            }
            return true;
        }

        // The rising rim takes a bounded fraction of a wet cell. The
        // leading drop returns that volume through the usual deposit path.
        public double Lift(Vector3 point,Vector3 direction,float radius)
        {
            float3 p = grid.local.MultiplyPoint3x4(point);
            int slot = grid.address[grid.Nearest(p)]-1;
            if (slot<0) return 0;
            var cell = grid.water[slot];
            double area = grid.dx*grid.dx;
            double amount = math.min(4.188790205*radius*radius*radius,cell.depth*area*.14);
            if (amount<=0) return 0;
            cell.depth -= amount/area;
            float3 v = grid.local.MultiplyVector(direction);
            cell.push += v.xz*(radius*14);
            cell.foam = math.saturate(cell.foam+radius*4);
            grid.water[slot] = cell;
            return amount;
        }

        public void Contact(WaterPlayer actor,WaterSplash spray,float dt)
        {
            splashDelay -= dt;
            if (!actor || !actor.isActiveAndEnabled || !spray || grid.water.Length==0)
            {
                grid.body.y = RunoffGrid.Outside;
                immersed = false;
                return;
            }
            var foot = actor.WaterPoint;
            grid.body = grid.local.MultiplyPoint3x4(foot);
            bool wet = grid.Surface(grid.body,hits,out float level) &&
                       level-grid.body.y>(immersed ? .005f : .03f);
            // Water can arrive at a motionless foot or be entered before
            // landing. Walking and hard impacts already have their own kick.
            if (wet && !immersed && !actor.LandedHard && !actor.MovingOnGround && splashDelay<=0)
            {
                float force = Mathf.Clamp(.37f-actor.VerticalSpeed*.055f,.32f,.9f);
                Press(spray,foot,actor.Velocity,force,.72f,true);
                actor.SplashSound(actor.wade,.36f*force);
                splashDelay = .32f;
            }
            immersed = wet;
        }

        // Pressure pushes radially out of a footprint. Sliding entrains
        // water along the stride. Eject actual volume from the impact ring
        // and let the existing stretched beads carry it to their own landing.
        public void Press(WaterSplash spray,Vector3 contact,Vector3 motion,float strength,
                          float radius,bool burst)
        {
            if (grid.water.Length==0 || strength<=0) return;
            float3 p = grid.local.MultiplyPoint3x4(contact);
            float3 v = grid.local.MultiplyVector(motion);
            float2 along = math.normalizesafe(v.xz);
            int center = grid.Key(p);
            int span = Mathf.CeilToInt(radius/grid.dx);
            int count = 0;
            for (int z=-span;z<=span;z++)
            for (int x=-span;x<=span;x++)
            {
                int k = center+x+z*grid.width;
                if ((uint)k>=grid.address.Length || grid.address[k]<=0) continue;
                int i = grid.address[k]-1;
                var c = grid.water[i];
                var site = grid.Point(k);
                float h = (float)c.depth;
                if (h<.002f || p.y<site.y-radius*.7f || p.y>site.y+h+radius*.55f) continue;
                float2 delta = site.xz-p.xz;
                float r = math.length(delta)/radius;
                if (r>1) continue;
                float2 outwards = math.normalizesafe(delta);
                float weight = math.saturate((1-r)*1.6f)*strength;
                c.push += weight*(outwards*4.4f+along*1.7f);
                c.rate -= weight*1.65f;
                c.foam = math.saturate(c.foam+weight);
                bool toss = spray && h>.009f && r<.85f && r>.18f && (burst || sprayDistance<=0);
                if (toss)
                {
                    double amount = math.min(.0028,c.depth*(grid.dx*grid.dx)*math.min(.18f,.19f*weight));
                    c.depth -= amount/(grid.dx*grid.dx);
                    grid.water[i] = c;
                    var root = grid.world.MultiplyPoint3x4(site+new float3(0,h,0));
                    float2 kick = (outwards*spray.Range(1.7f,4.8f)+along*1.3f)*(.55f+weight);
                    var speed = grid.world.MultiplyVector(new Vector3(kick.x,spray.Range(2.6f,6.3f)*(.52f+weight),kick.y));
                    float size = Mathf.Pow((float)amount*.23873f,1f/3);
                    spray.WakeBead(root,speed,root.y,size,Vector3.zero,amount);
                    count++;
                }
                else grid.water[i] = c;
            }
            if (!burst)
            {
                if (count>0) sprayDistance = .16f;
                sprayDistance -= strength;
            }
        }

        public void Advance(float dt,Vector3 observer,WaterWake wake)
        {
            elapsed += dt;
            bool stepped = elapsed>=RunoffGrid.Step;
            while (elapsed>=RunoffGrid.Step)
            {
                elapsed -= RunoffGrid.Step;
                RunoffGrid.Advance(ref grid,ref plans);
            }
            rippleDelay -= dt;
            if (rippleDelay<=0 && grid.arrivals.Length>0)
            {
                for (int i=0;i<grid.arrivals.Length;i++)
                {
                    var a = grid.arrivals[i];
                    if (a.strength<.001f) continue;
                    var at = grid.world.MultiplyPoint3x4(grid.Point(a.key));
                    wake.Inlet(at,Mathf.Min(1.32f,a.strength));
                }
                grid.ClearArrivals();
                // Let a front clear the impact footprint before the
                // next one catches it. Mass transfer runs on every step.
                rippleDelay = .53f;
            }
            if (stepped) surface.Prepare(ref grid,observer);
        }

        public void Shape(in WaterTerrain lake) => surface.Shape(ref grid,lake);
        public void Publish() => surface.Publish(ref grid);

        public void Dispose()
        {
            surface.Dispose();
            if (plans.IsCreated) plans.Dispose();
            grid.Dispose();
        }
    }
}
