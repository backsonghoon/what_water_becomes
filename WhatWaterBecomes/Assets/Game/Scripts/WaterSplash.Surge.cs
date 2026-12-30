using UnityEngine;

namespace WhatWaterBecomes
{
    internal sealed partial class WaterSplash
    {
        const float SurfaceClearance = .018f, TakeoffLift = 7.71f;

        // The two edges of a stretched sheet leave with different velocities.
        // With linear drag their relative velocity decays exponentially and
        // gravity cancels out of the span. Evaluate once per sheet, both for
        // the collision sweeps and for the mesh, including sub-frame releases.
        static void OpenSheet(ref Sheet s)
        {
            if (!s.stretched)
            {
                s.length *= Ease(0,s.Rise,s.age);
                return;
            }

            float travel = (1-Mathf.Exp(-Drag*s.age))/Drag;
            var span = s.along*s.length+(s.tipVelocity-s.velocity)*travel;
            var offset = terminal*s.age+(s.velocity-terminal)*travel;
            if (s.impact)
            {
                // The slowest parcels re-enter first. Clip them at the free
                // surface instead of shrinking the whole arc towards a pivot.
                float submerged = Mathf.Clamp01((-SurfaceClearance-offset.y)/Mathf.Max(.0001f,span.y));
                offset += span*submerged;
                span *= 1-submerged;
                s.width *= Mathf.Sqrt(1-submerged)*Ease(0,.047f,s.age);
            }
            s.root += offset;
            float length = span.magnitude;
            // Keep the cross-sectional area inversely proportional to stretch.
            s.width *= Mathf.Sqrt(Mathf.Min(1,Mathf.Max(.46f,s.length)/Mathf.Max(length,.001f)));
            s.length = length;
            s.along = span/Mathf.Max(.0001f,length);
            var depth = Vector3.Cross(s.across,s.along);
            if (depth.sqrMagnitude<.001f)
                depth = Vector3.Cross(Mathf.Abs(s.along.y)>.9f ? Vector3.right : Vector3.up,s.along);
            s.normal = depth.normalized;
            s.across = Vector3.Cross(s.along,s.normal);
        }

        static void StretchedSection(in Sheet s, float u, out Vector3 center, out Vector3 side, out Vector3 depth)
        {
            float t = s.age/s.life;
            float bow = 4*u*(1-u);
            float phase = s.seed+9*u-7*t;
            float wave = Mathf.Sin(phase);
            float twist = s.roll*(u-.24f)+.27f*wave;
            var across = s.across*Mathf.Cos(twist)+s.normal*Mathf.Sin(twist);
            var face = Vector3.Cross(across,s.along);
            // Keep the extents at the two ballistic endpoints. A small
            // cross-flow rolls the lip and leaves a hollow under the fold.
            float curl = bow*Mathf.Min(s.length,1.65f);
            center = s.root+s.along*(s.length*u)+curl*(s.normal*(s.bend+.045f*wave)
                     +s.across*(s.curl*(2*u-1)+.046f*Mathf.Cos(phase)));
            float lip = Ease(.76f,.94f,u);
            float neck = LiquidSurface.Pulse(.47f,.73f,.9f,u);
            float taper = Mathf.Sqrt(Mathf.Clamp01(4*bow));
            float radius = s.width*taper*(1-Ease(.58f,1,t));
            float width = Mathf.Lerp(1.06f-.63f*u,.39f,lip);
            float pinch = 1-neck*(.31f+.62f*Ease(.15f,.76f,t));
            float ripple = 1+.19f*wave+.08f*Mathf.Sin(phase*2.7f);
            side = across*(radius*width*pinch*ripple);
            depth = face*(radius*Mathf.Lerp(.24f,.39f,lip)*pinch);
        }

        // Smaller beads inherit the instantaneous velocity of the rim. A
        // split is sampled once at emission, never re-rolled while drawing.
        void ShedRim(in Sheet sheet, float floor, int count)
        {
            const float step = .004f;
            int beads = Mathf.RoundToInt(count*(1-SprayLoad));
            for (int k=0;k<beads && dropCount<MaxDrops;k++)
            {
                float release = sheet.life*Range(.13f,.55f);
                float age = sheet.age-release;
                float u = sheet.airborne ? Range(.27f,.93f) : Range(.59f,.96f);
                float edge = (k&1)==0 ? 1 : -1;
                var p = Lip(sheet,release,u,edge);
                var v = (Lip(sheet,release+step,u,edge)-p)/step;
                v = Vector3.ClampMagnitude(v,12)+sheet.across*(edge*Range(.84f,2.9f));
                v.y += Range(.47f,2.67f);
                var from = p-sheet.root+sheet.releaseOffset;
                if (k==0)
                {
                    var stem = v*.56f;
                    Fling(p,stem,v,floor,Range(.073f,.117f),age,releaseOffset:from);
                }
                else Drip(p,v,floor,Range(.024f,.066f),-age,Range(.77f,1.48f),from);
            }
        }

        // Sample the same wet contour as the ripple simulation. Keep the
        // foot of each sheet in the water on narrow banks and in puddles.
        void SurfaceSheets(Vector3 ground, float level, Vector3 carried, Vector3 facing, float strength,
                           float elapsed, bool takeoff)
        {
            float depth = Mathf.Max(.012f,level-ground.y);
            float wet = Mathf.Lerp(.26f,1,Mathf.Sqrt(Mathf.Clamp01(depth/WaterPlayer.BasinDepth)));
            ground.y = level;
            int count = random.Next(7,12);
            float offset = Range(0,2*Mathf.PI);
            int lobes = random.Next(2,5);
            float phase = Range(0,2*Mathf.PI);
            var drift = Vector3.ClampMagnitude(carried,7);
            for (int j=0;j<count;j++)
            {
                float a = offset+(j+Range(-.32f,.32f))*(2*Mathf.PI/count);
                var radial = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var across = new Vector3(-radial.z,0,radial.x);
                float reach = takeoff ? Range(.74f,1.13f) : Range(.68f,1.17f);
                if (!Wake.SheetSource(ground,radial,reach,out var root,out var current)) continue;
                var inlet = root-ground;
                float r = Vector3.ProjectOnPlane(inlet,Vector3.up).magnitude;
                float crest = .5f+.5f*Mathf.Cos(a*lobes+phase);
                float power = wet*strength*(.61f+.48f*crest)*Range(.87f,1.11f);
                if (j==0) power = wet*strength*Range(1.05f,1.16f);
                float start = takeoff ? Range(0,.042f) : Range(.006f,.052f);
                float length = Mathf.Min(.18f,.24f*r);
                float lift = takeoff ? TakeoffLift : 7.24f;
                // Shorter turnover towards the face leaves room for the eyes.
                if (!takeoff) lift *= 1-.59f*Ease(.18f,.92f,Vector3.Dot(facing,radial));
                var dir = takeoff ? -radial : radial;
                float speed = takeoff ? r*Range(1.22f,3.54f) : Range(3.12f,5.29f);
                var velocity = current*.36f+dir*(speed*.21f);
                var tip = current*.22f+drift*(takeoff ? .72f : .21f)+dir*(speed*power)
                         +across*Range(-1.38f,1.38f)+Vector3.up*(lift*power);
                float surface = root.y;
                root.y += SurfaceClearance;
                var lip = root+dir*length;
                float radius = Range(.075f,.108f)*wet;
                // Carry the volume on the leading drop. Only this drop
                // deposits it, even if its film is culled under load.
                double volume = takeoff && dropCount<MaxDrops ? Wake.Entrain(root,dir,radius) : 0;
                WakeBead(lip,tip,surface,radius,lip-ground,volume,elapsed-start);
                if (sheetCount>=MaxSheets || power<.21f) continue;
                var sheet = new Sheet {
                    stretched=true, wide=true, impact=true, root=root, releaseOffset=inlet,
                    velocity=velocity, tipVelocity=tip, across=across, along=dir, length=length,
                    age=elapsed-start, life=TimeToFloor(SurfaceClearance,tip),
                    width=Range(.39f,.62f)*wet*(.89f+.31f*crest),
                    seed=Range(0,2*Mathf.PI), roll=Range(-.9f,.9f), curl=Range(-.24f,.24f),
                    bend=Range(-.21f,.21f)
                };
                sheets[sheetCount++] = sheet;
                ShedRim(sheet,surface,takeoff ? random.Next(4,8) : random.Next(3,6));
                if (!takeoff || dropCount>1100) continue;
                // The rim converges, but its outer edge kicks some lighter
                // spray back across the surface while the foot is still low.
                int flecks = random.Next(2,5);
                for (int k=0;k<flecks;k++)
                {
                    var kick = (radial*Range(1.14f,4.41f)+across*Range(-1.67f,1.67f)
                               +Vector3.up*Range(2.82f,5.57f))*power;
                    Drip(root,kick,surface,Range(.028f,.078f)*wet,start-elapsed,1.17f,inlet);
                }
            }
        }

        public void Takeoff(Vector3 ground, Vector3 velocity, float launchSpeed, float age)
        {
            if (draining) return;
            if (!Wake.WaterLevel(ground,out float level))
            {
                Wake.Scatter(ground,velocity,.78f,random.Next(12,21));
                return;
            }
            nextStream = 0;
            // The rising lip carries 68% of the vertical launch speed.
            float lift = Mathf.Clamp(.68f*launchSpeed,4.24f,9.4f);
            SurfaceSheets(ground,level,velocity,Vector3.zero,lift/TakeoffLift,age,true);
        }

        // Use the spin's actual ejection and breakup, without starting a
        // turn. Sample a jittered ring at the radius of the torso.
        void DashBurst(Vector3 center, float floor, float age, bool braking)
        {
            int streams = braking ? random.Next(10,16) : random.Next(16,24);
            int count = Mathf.RoundToInt(Mathf.Lerp(streams,6,SprayLoad));
            float start = Range(0,2*Mathf.PI);
            float phase = Range(0,2*Mathf.PI);
            var carry = dashBack*(braking ? -2.35f : 1.25f);
            for (int i=0;i<count;i++)
            {
                float angle = start+(i+Range(-.39f,.39f))*(2*Mathf.PI/count);
                var arm = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*Range(.61f,.84f);
                var p = center+arm+Vector3.up*Range(-.34f,.49f);
                float surge = .5f+.5f*Mathf.Sin(3*angle+phase);
                CastSpin(p,arm,carry+arm*Range(.66f,3.41f),floor,age,surge);
            }
        }

        // At pinch-off, the tip has already slowed while its shoulder still
        // shares the body's momentum. Let the severed web stretch and fall
        // between those parcels independently of subsequent steering.
        void TearDash(Vector3 origin, Vector3 tail, Vector3 stem, Vector3 tip, float floor,
                      float radius, float age, Vector3 from)
        {
            if (origin.y<=floor || draining) return;
            var root = origin+tail;
            float life = Mathf.Min(TimeToFloor(origin.y-floor,tip),TimeToFloor(root.y-floor,stem));
            // A faster separating web runs out of cross-section earlier.
            float stretch = Range(2.13f,3.44f)/Mathf.Max(1,(tip-stem).magnitude);
            life = Mathf.Min(life,Mathf.Clamp(stretch,.125f,.34f));
            if (sheetCount<MaxSheets && life>.11f && tail.sqrMagnitude>.0025f)
            {
                var across = Vector3.Cross(tip-stem,Vector3.up).normalized+Vector3.up*Range(-.87f,.87f);
                var sheet = new Sheet {
                    stretched=true, wide=true, airborne=true, root=root, releaseOffset=from+tail,
                    velocity=stem, tipVelocity=tip, across=across, along=-tail.normalized, length=tail.magnitude,
                    age=age, life=life, width=radius*Range(2.69f,3.87f),
                    seed=Range(0,2*Mathf.PI), roll=Range(-1.24f,1.24f), curl=Range(-.35f,.35f),
                    bend=Range(-.18f,.16f)
                };
                sheets[sheetCount++] = sheet;
                ShedRim(sheet,floor,random.Next(4,7));
                Drip(root,stem,floor,radius*.87f,-age,1.13f,from+tail);
                Drip(origin,tip,floor,radius,-age,1.49f,from);
            }
            else Fling(origin,stem,tip,floor,radius,age,fragment:true,tailOffset:tail,releaseOffset:from);
        }
    }
}
