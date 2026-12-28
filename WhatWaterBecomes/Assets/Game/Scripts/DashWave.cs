using UnityEngine;

namespace WhatWaterBecomes
{
    // A pulse of water leaves the chest in the plane across the dash.
    // Its frame stays at launch even if the next stroke reverses direction.
    internal struct DashWave
    {
        public const float Life = .41f;
        public const float EchoDelay = .047f;
        readonly Vector3 center, right, back;
        readonly float floor, seed;
        readonly Plane barrier;
        public float age;

        public DashWave(Vector3 center, Vector3 forward, float floor, float seed, float age)
        {
            this.center = center;
            this.floor = floor;
            this.seed = seed;
            this.age = age;
            right = Vector3.Cross(Vector3.up,forward);
            back = -forward;
            // Probe the rear half of the static course just once. A dash
            // away from a wall spreads its crest along the wall instead.
            barrier = default;
            float nearest = 6.5f;
            for (int i=-2; i<=2; i++)
            {
                var ray = back*(2-Mathf.Abs(i))+right*i;
                if (!Physics.Raycast(center,ray,out var hit,nearest,Physics.DefaultRaycastLayers,
                                     QueryTriggerInteraction.Ignore) || hit.collider is CharacterController ||
                    Mathf.Abs(hit.normal.y)>.64f) continue;
                nearest = hit.distance;
                barrier = new Plane(hit.normal,hit.point);
            }
        }

        // A soft stop keeps the lip round when the water meets a surface.
        public Vector3 Confine(Vector3 p)
        {
            if (barrier.normal!=Vector3.zero)
            {
                float depth = Mathf.Max(0,.36f-barrier.GetDistanceToPoint(p));
                p += barrier.normal*(depth*depth/(depth+.33f));
            }
            float dip = Mathf.Max(0,floor+.10f-p.y);
            p.y += dip*dip/(dip+.085f);
            return p;
        }

        public readonly struct Band
        {
            public readonly Vector3 point, outward, forward;
            public readonly float width, foam;

            public Band(Vector3 point, Vector3 outward, Vector3 forward, float width, float foam)
            {
                this.point = point;
                this.outward = outward;
                this.forward = forward;
                this.width = width;
                this.foam = foam;
            }
        }

        public Band Front(Vector2 direction, float angle, float time, bool echo)
        {
            float t = (time-(echo ? EchoDelay : 0))/(echo ? Life-EchoDelay : Life);
            float spread = 1-(1-t)*(1-t)*(1-t);
            float phase = seed+(echo ? 1.82f : 0);
            float surge = Mathf.Sin(3*angle+phase)+.46f*Mathf.Cos(7*angle-phase+3*t);
            float curl = Mathf.Sin(11*angle+phase+surge-3*t)+.58f*Mathf.Sin(19*angle-phase+5*t);
            float tooth = Mathf.Cos(31*angle+curl+phase-7*t);
            float radius = .51f+spread*(echo ? 1.45f : 2.52f);
            radius *= 1+.056f*surge+.039f*curl+.021f*tooth;
            float depth = .26f+(echo ? 1.62f : 3.16f)*t*(2-t);
            depth += spread*(.21f*surge+.13f*curl+.29f*direction.y);
            var radial = right*direction.x+Vector3.up*direction.y;
            var p = center+back*depth+radial*radius;
            p.y -= 6.3f*time*time;

            // Redirect the lower arc along the waterline. In the air the
            // whole front can unfold before the lower lip reaches the floor.
            float dip = Mathf.Max(0,floor+.24f-p.y);
            float turn = dip/(dip+.19f);
            p.y += dip-.19f*turn;
            p += back*(.79f*dip*turn);
            var outward = Vector3.Lerp(radial,back,turn);
            var forward = Vector3.Lerp(-back,Vector3.down,turn);
            float density = 1.22f+.31f*surge+.43f*curl+.22f*tooth-1.44f*Mathf.SmoothStep(0,1,t);
            float foam = Mathf.Clamp01(density)*(1-Mathf.SmoothStep(0,1,(t-.46f)/.54f));
            float width = (echo ? .102f : .176f)*foam*Mathf.SmoothStep(.45f,1,t/.21f);
            return new Band(p,outward,forward,width,foam);
        }

        // Draw out a few threads from the inner lip towards the part of the
        // course already crossed. A short dash leaves a correspondingly short tail.
        public void Pull(WaterSplash spray, Vector2 direction, float angle, Vector3 chest, float elapsed)
        {
            float time = age-elapsed;
            float run = Vector3.Dot(center-chest,back);
            if (time<.024f || time>.15f || run<.57f) return;
            var band = Front(direction,angle,time,false);
            var root = Confine(band.point+band.width*(2.3f*band.forward-1.6f*band.outward));
            float pull = Mathf.Min(run*spray.Range(.38f,.84f),spray.Range(1.8f,3.65f));
            var end = center-back*pull;
            end += right*(direction.x*spray.Range(.19f,.62f));
            end.y = floor;
            float flight = Mathf.Sqrt((root.y-floor)/9)+spray.Range(.07f,.21f);
            // The lower arc skims the floor. Give it time to stretch instead
            // of shooting across the path in a single frame.
            flight = Mathf.Max(flight,(end-root).magnitude/14);
            var tip = WaterSplash.Launch(end-root,flight);
            var stem = band.outward*spray.Range(.44f,1.85f)+tip*.12f;
            spray.Fling(root,stem,tip,floor,spray.Range(.062f,.112f),elapsed,1.28f);
            for (int i=0; i<3; i++)
            {
                var flow = Vector3.Lerp(stem,tip,spray.Range(.39f,.96f));
                flow += right*spray.Range(-.83f,.83f)+Vector3.up*spray.Range(-.42f,.93f);
                spray.Drip(root,flow,floor,spray.Range(.024f,.059f),-elapsed,1.7f);
            }
        }

        // Take droplets from the crest at their own release times. The
        // pulse has already travelled for part of a frame when it is born.
        public void Break(WaterSplash spray, Vector2[] ring)
        {
            const int count = 32;
            for (int i=0; i<count; i++)
            {
                int j = (int)((i+spray.Range(.05f,.95f))*ring.Length/count);
                float a = j*(2*Mathf.PI/ring.Length);
                float delay = spray.Range(.025f,.17f);
                var band = Front(ring[j],a,delay,false);
                var origin = Confine(band.point);
                var flow = (Confine(Front(ring[j],a,delay+.008f,false).point)-origin)/.008f;
                var kick = Vector3.ClampMagnitude(flow,12)*spray.Range(.46f,.87f)
                         + back*spray.Range(.51f,3.62f)+Vector3.up*spray.Range(.37f,2.7f);
                if (origin.y<floor+.28f) kick.y = spray.Range(1.5f,4.6f);
                if (barrier.normal!=Vector3.zero)
                {
                    float speed = Vector3.Dot(kick,barrier.normal);
                    kick += barrier.normal*Mathf.Max(0,1-barrier.GetDistanceToPoint(origin)-speed);
                }
                if (i%4==0)
                    spray.Fling(origin,kick*.48f,kick,floor,spray.Range(.068f,.126f),age-delay);
                else spray.Drip(origin,kick,floor,spray.Range(.032f,.077f),delay-age);
            }
        }
    }
}
