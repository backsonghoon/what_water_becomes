using UnityEngine;

namespace WhatWaterBecomes
{
    // A pulse of water leaves the chest in the plane across the dash.
    // Its frame stays at launch even if the next stroke reverses direction.
    internal struct DashWave
    {
        public const float Life = .37f;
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
            float nearest = 5;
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
            float radius = .51f+spread*(echo ? 1.31f : 2.28f);
            radius *= 1+.056f*surge+.039f*curl+.021f*tooth;
            float depth = .26f+(echo ? 1.19f : 2.36f)*t*(2-t);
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
