using UnityEngine;

namespace WhatWaterBecomes
{
    // Pressure belongs to the player. The emitted water belongs to the
    // world-space splash system and can outlive both the pose and the input.
    internal sealed class WaterJet
    {
        const float Windup = .11f, Speed = 40.5f, Radius = .77f, RestDepth = .84f;
        const float StreamRate = 245, WallRate = 292;
        readonly WaterSplash spray;
        readonly Material water;
        JetSurface surface;
        float aperture, strain, age, range, reach;
        float sprayCount, mouthCount, wallCount, wash, cooldown, spill;
        bool touching;
        Vector3 nozzle = new Vector3(0,1.08f,RestDepth);
        Vector3 previousAxis;
        Collider wall;
        public bool Firing { get; private set; }
        public float Open => Mathf.SmoothStep(0,1,(aperture-.14f)/.86f);
        public bool Draining => surface!=null && surface.Draining;
        // A wet wall can hold the tip slightly beyond its free reach.
        // Measure that margin from the body so a bobbing head doesn't
        // pump the player backward on every stride, jump or dash.
        float Probe => reach+(wall && reach>=range ? Mathf.Max(0,.42f+RestDepth-nozzle.z) : 0);

        public WaterJet(WaterSplash owner, Material material)
        {
            spray = owner;
            water = material;
        }

        public void Toggle(float tile)
        {
            if (Firing)
            {
                Release();
                return;
            }
            surface ??= new JetSurface(spray,water,Radius);
            Firing = true;
            range = 3*tile;
            age = 0;
            sprayCount = mouthCount = wallCount = spill = wash = 0;
        }

        void Release()
        {
            surface?.Detach();
            Firing = false;
            touching = false;
            wall = null;
            reach = 0;
            previousAxis = default;
        }

        public void Stop()
        {
            if (Firing) Release();
            aperture = strain = 0;
        }

        public void Step(float dt)
        {
            aperture = Mathf.MoveTowards(aperture,Firing ? 1 : 0,dt/(Firing ? Windup : .15f));
            cooldown = Mathf.Max(0,cooldown-dt);
            if (!Firing)
            {
                strain = Mathf.MoveTowards(strain,0,dt*12);
                return;
            }
            age += dt;
            // Compress before the jaw opens. Peak stretch coincides with
            // the first water, followed by a smaller elastic rebound.
            strain = -Mathf.Sin(45*age)*(1-Mathf.SmoothStep(0,1,(age-.073f)/.19f));
            // After clearing an obstruction the missing section has to
            // travel out from the previous impact point, too.
            reach = Mathf.Min(range,reach+Mathf.Clamp(age-Windup,0,dt)*Speed);
        }

        static Vector3 Aim(Transform body, in WaterSpin spin)
        {
            var turn = spin.Surface;
            return body.forward*turn.x+body.right*turn.y;
        }

        // Start inside the capsule. The moving mouth can already be against
        // or slightly through a wall at point-blank range. Sample the core
        // and shoulders so that a low parapet or a narrow post also counts.
        static bool Trace(Vector3 origin, Vector3 axis, float length, out RaycastHit contact, out float distance)
        {
            const float back = .94f;
            var side = Vector3.Cross(Vector3.up,axis);
            contact = default;
            distance = length;
            for (int i=0; i<5; i++)
            {
                Vector3 offset = i==0 ? Vector3.zero : i==1 ? Vector3.down : i==2 ? Vector3.up :
                                 i==3 ? side : -side;
                var start = origin-axis*back+offset*Radius;
                if (!Physics.Raycast(start,axis,out var hit,length+back+.001f,Physics.DefaultRaycastLayers,
                                     QueryTriggerInteraction.Ignore) || hit.collider is CharacterController) continue;
                // The lower fringe may skim a ramp. Do not turn a walkable
                // slope into a wall or let the fringe stop the entire jet.
                if (i!=0 && Mathf.Abs(hit.normal.y)>.64f) continue;
                float approach = -Vector3.Dot(axis,hit.normal);
                if (approach<.06f) continue;
                float at = hit.distance-back;
                if (i!=0)
                {
                    // At a glancing angle the shoulder ray reaches the plane
                    // before the rounded head. Its centre trails the front by
                    // one radius and must come within one radius of the wall.
                    float gap = Vector3.Dot(origin-hit.point,hit.normal);
                    at = Mathf.Max(at,Radius+(gap-Radius)/approach);
                    if (at>length) continue;
                }
                if (contact.collider && at>=distance-.001f) continue;
                // Recoil at the first edge to touch. On a shared plane
                // keep the spray centred rather than jumping between rays.
                if (hit.collider!=contact.collider || Vector3.Dot(hit.normal,contact.normal)<.999f)
                    contact = hit;
                distance = Mathf.Max(0,at);
            }
            return contact.collider;
        }

        public Vector3 Reaction(WaterPlayer player, in WaterSpin spin, Vector3 move, float dt)
        {
            if (reach<=0) return default;
            var body = player.transform;
            var axis = Aim(body,spin);
            // A reversing dash changes heading instantly. Leave its old
            // column behind instead of swinging seven metres of water round.
            if (!spin.Turning && player.DashStarted && Vector3.Dot(previousAxis,axis)<-.35f)
            {
                surface.Detach();
                reach = Mathf.Min(range,dt*Speed);
                touching = false;
                wall = null;
            }
            var origin = Outlet(body,axis)+Vector3.up*(player.VerticalSpeed*dt);
            float advance = Vector3.Dot(move,axis);
            float sweep = Mathf.Max(0,advance);
            if (!Trace(origin,axis,Probe+sweep,out var hit,out float distance) ||
                Mathf.Abs(hit.normal.y)>.64f) return default;

            // Even a dash can only travel as far as first contact.
            float gap = distance-Probe;
            if (gap>0) return axis*Mathf.Min(0,gap-sweep);
            float pressure = Mathf.Clamp01(-Vector3.Dot(hit.normal,axis));
            float excess = range+RestDepth+(advance>0 ? .15f : .29f)-(distance+nozzle.z);
            float push = Mathf.Min(excess,dt*(advance>0 ? 2.35f : 3.7f)*(.45f+.55f*pressure));
            push = Mathf.Max(push,-Mathf.Min(sweep,.24f*dt));
            return -axis*(sweep+push);
        }

        Vector3 Outlet(Transform body, Vector3 axis) =>
            body.position+Vector3.up*nozzle.y+axis*nozzle.z+Vector3.Cross(Vector3.up,axis)*nozzle.x;

        // Late in the handoff the free surface, not the head bone, carries
        // the face. The shader and the first tube section share this point.
        Vector3 Mouth(WaterPlayer player, Vector3 center, MaterialPropertyBlock skin, Vector3 axis)
        {
            var body = player.transform;
            var shape = skin.GetVector("_Shape");
            var anchor = skin.GetVector("_FaceAnchor");
            var balance = skin.GetVector("_Balance");
            float depth = RestDepth*Mathf.Clamp((1+shape.y)/Mathf.Sqrt(1+shape.x),.82f,1.33f);
            float rise = shape.w+shape.x*(1.1f-1.29f*shape.z);
            float bob = .032f*Mathf.Sin(5*age)+.036f*balance.z;
            var pose = new Vector3(.094f*balance.x+.055f*balance.y,rise-.20f+bob,depth);
            if (anchor.w>0)
            {
                Vector3 point = (Vector3)anchor-center;
                var drop = new Vector3(Vector3.Dot(point,body.right),point.y-.27f,Vector3.Dot(point,body.forward)-.068f);
                pose = Vector3.Lerp(pose,drop,anchor.w);
            }
            nozzle = pose+Vector3.up*(center.y-body.position.y);
            nozzle.y = Mathf.Max(1.01f,nozzle.y);
            return Outlet(body,axis);
        }

        public void Pour(WaterPlayer player, in WaterSpin spin, MaterialPropertyBlock skin, Vector3 center, float dt)
        {
            skin.SetFloat("_JawStrain",strain);
            if (Open<=0)
            {
                skin.SetVector("_Mouth",Vector4.zero);
                return;
            }
            var axis = Aim(player.transform,spin);
            float lastDepth = nozzle.z;
            var mouth = Mouth(player,center,skin,axis);
            skin.SetVector("_Mouth",new Vector4(mouth.x,mouth.y,mouth.z,Open));
            if (!Firing || reach<=0 || dt<=0) return;

            previousAxis = axis;
            // A retreating mouth leaves more water in front of it.
            if (wall && nozzle.z<lastDepth) reach = Mathf.Min(range,reach+lastDepth-nozzle.z);
            // Look ahead for a wall before bending the head down to the
            // ground. Pressure and splashes still start only on contact.
            bool ahead = Trace(mouth,axis,Mathf.Max(range,Probe),out var hit,out float edge);
            bool wallAhead = ahead && Mathf.Abs(hit.normal.y)<=.64f;
            bool blocked = ahead && edge<=Probe;
            float length = reach;
            if (blocked)
            {
                // On an oblique hit a shoulder arrives before the centre.
                // Let the remaining surface keep travelling up to the wall.
                float middle = Vector3.Dot(mouth-hit.point,hit.normal)/-Vector3.Dot(axis,hit.normal);
                length = Mathf.Min(Probe,Mathf.Clamp(middle,edge,edge+Radius));
                reach = Mathf.Min(reach,length);
            }
            float bend = blocked ? 0 : spin.Turning ? -1.15f : -.56f*skin.GetVector("_Balance").x;
            bool first = surface.Length==0;
            bool landed = surface.Flow(mouth,axis,length,range,age,bend,wallAhead,
                                       blocked ? hit : default,out var ground);
            float elapsed = Mathf.Min(dt,age-Windup);
            Spit(mouth,axis,player.FloorY,first,elapsed);
            float rate = StreamRate*spray.JetDetail;
            sprayCount += elapsed*rate;
            for (; sprayCount>=1; sprayCount--)
                Shed(blocked,(sprayCount-1)/rate);

            if (blocked && wallAhead) Strike(hit,axis,dt);
            else wall = null;

            if (landed)
            {
                surface.SplashDown(ground,dt);
                spill = touching ? spill-dt : 0;
                if (spill<=0)
                {
                    spray.GroundJet(ground,axis,!touching);
                    spill += spray.Range(.057f,.092f);
                }
            }
            touching = landed;
        }

        void Spit(Vector3 mouth, Vector3 axis, float floor, bool first, float dt)
        {
            var side = Vector3.Cross(Vector3.up,axis);
            float rate = 104*spray.JetDetail;
            mouthCount += dt*rate;
            int count = (int)mouthCount;
            mouthCount -= count;
            if (first) count += 61;
            for (int i=0; i<count; i++)
            {
                float a = spray.Range(0,2*Mathf.PI);
                var radial = side*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
                var tangent = Vector3.Cross(axis,radial);
                var at = mouth+radial*spray.Range(.71f,.84f)+axis*spray.Range(-.09f,.17f);
                var speed = axis*spray.Range(-3.2f,first ? 10.3f : 5.1f)
                          + radial*spray.Range(2.3f,first ? 7.5f : 5.2f)
                          + tangent*spray.Range(-3.9f,3.9f);
                // Give the first spray a visible size on the launch frame.
                float age = first ? spray.Range(.011f,.026f) : spray.Range(0,dt);
                if (spray.Range(0,1)<.16f)
                    spray.Fling(at,.29f*speed,speed,floor,spray.Range(.072f,.139f),age);
                else spray.Drip(at,speed,floor,spray.Range(.022f,.085f),-age);
            }
        }

        void Shed(bool blocked, float elapsed)
        {
            bool end = !blocked && spray.Range(0,1)<.42f;
            float u = end ? spray.Range(.87f,.99f) : Mathf.Pow(spray.Range(.15f,.98f),1.55f);
            var root = surface.Edge(u,spray.Range(0,2*Mathf.PI),out var outward,out var tangent);
            float floor = surface.Floor(root);
            float speed = end ? spray.Range(.6f,3.7f) : spray.Range(6,15);
            if (blocked) speed = Mathf.Min(speed,(1-u)*surface.Length*1.6f);
            var velocity = tangent*speed+outward*spray.Range(1.6f,end ? 5.7f : 4.4f);
            velocity.y += end ? spray.Range(-2.2f,1.4f) : spray.Range(-.87f,1.9f);
            if (spray.Range(0,1)<(end ? .30f : .145f))
                spray.Fling(root,velocity*.38f,velocity,floor,spray.Range(.083f,end ? .18f : .127f),elapsed,1.25f);
            else spray.Drip(root,velocity,floor,spray.Range(.026f,end ? .10f : .085f),-elapsed,1.45f);
        }

        void Strike(RaycastHit hit, Vector3 axis, float dt)
        {
            var normal = new Vector3(hit.normal.x,0,hit.normal.z).normalized;
            var across = Vector3.Cross(Vector3.up,normal);
            float floor = surface.Floor(hit.point+normal*.14f);
            var strike = new WaterPlayer.Impact {
                center=hit.point, normal=normal, floor=floor, energy=1,
                tangent=Vector3.Dot(axis,across)
            };
            bool fresh = wall!=hit.collider;
            wall = hit.collider;
            if (fresh && cooldown<=0)
            {
                spray.Wall(strike,wall.GetComponent<Renderer>());
                cooldown = .32f;
            }
            wash -= dt;
            if (wash<=0)
            {
                spray.Overflow(strike,across);
                wash += spray.Range(.072f,.126f);
            }
            surface.Cascade(strike,dt,fresh);
            // Feed both the high reflected fan and the foot of the falls.
            float rate = WallRate*spray.JetDetail;
            wallCount += dt*rate;
            for (; wallCount>=1; wallCount--)
            {
                float a = spray.Range(0,2*Mathf.PI);
                var radial = across*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
                var root = hit.point+normal*.25f+radial*spray.Range(.46f,1.16f);
                var velocity = radial*spray.Range(2.8f,10.4f)+normal*spray.Range(1.6f,6.2f);
                if (root.y<floor+.24f || spray.Range(0,1)<.22f)
                {
                    root.y = floor+.09f;
                    root += across*spray.Range(-1.36f,1.36f)+normal*spray.Range(.05f,.5f);
                    velocity.y = spray.Range(.76f,4.6f);
                }
                float elapsed = (wallCount-1)/rate;
                if (spray.Range(0,1)<.17f)
                    spray.Fling(root,.27f*velocity,velocity,floor,spray.Range(.083f,.182f),elapsed);
                else spray.Drip(root,velocity,floor,spray.Range(.022f,.092f),-elapsed);
            }
        }

        public void Advance(float dt) => surface?.Advance(dt);
        public void Draw(float clock) => surface?.Draw(clock);
        public void Dispose() => surface?.Dispose();
    }
}
