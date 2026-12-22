using UnityEngine;

namespace WhatWaterBecomes
{
    // Pressure belongs to the player. The emitted water belongs to the
    // world-space splash system and can outlive both the pose and the input.
    internal sealed class WaterJet
    {
        const float Windup = .11f, RestDepth = .84f;
        const float StreamRate = 245, WallRate = 292;
        readonly WaterSplash spray;
        readonly Material water;
        JetFlight flight;
        JetSurface surface;
        float aperture, strain, age, range;
        float sprayCount, mouthCount, mouthAngle, wallCount, wash, cooldown, spill;
        bool touching;
        Vector3 nozzle = new Vector3(0,1.08f,RestDepth);
        Vector3 lastPool;
        Collider wall;
        public bool Firing { get; private set; }
        public float Open => Mathf.SmoothStep(0,1,(aperture-.14f)/.86f);
        public bool Draining => surface!=null && surface.Draining;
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
            flight ??= new JetFlight(spray);
            surface ??= new JetSurface(spray,water,flight);
            Firing = true;
            range = 3*tile;
            flight.Begin(range);
            age = 0;
            sprayCount = mouthCount = wallCount = spill = wash = 0;
        }

        void Release()
        {
            flight.Detach();
            Firing = false;
            touching = false;
            wall = null;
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
        }

        static Vector3 Aim(Transform body, in WaterSpin spin)
        {
            var turn = spin.Surface;
            return body.forward*turn.x+body.right*turn.y;
        }

        public Vector3 Reaction(WaterPlayer player, in WaterSpin spin, Vector3 move, float dt)
        {
            if (!wall || !flight.Pressurized || spin.Turning) return default;
            var hit = flight.Wall;
            var body = player.transform;
            var axis = Aim(body,spin);
            // An old tail hitting a wall behind a turning player cannot
            // push the new stream. Only carry pressure through a connected jet.
            float aligned = Mathf.SmoothStep(0,1,(Vector3.Dot(axis,flight.WallAxis)-.76f)/.21f);
            float pressure = -Vector3.Dot(hit.normal,axis);
            if (aligned<=0 || pressure<.06f) return default;
            float advance = Vector3.Dot(move,axis);
            float sweep = Mathf.Max(0,advance);
            float distance = Vector3.Dot(body.position-hit.point,hit.normal)/pressure;
            float excess = range+RestDepth+(advance>0 ? .11f : .25f)-distance;
            float push = Mathf.Min(excess,dt*(advance>0 ? 2.35f : 3.7f)*(.45f+.55f*pressure));
            push = Mathf.Max(push,-Mathf.Min(sweep,.24f*dt));
            return -axis*(aligned*(sweep+push));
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
                // When changing form the front of the drop can be a
                // breaking wave well beyond the body. Keep the face in
                // the core, but follow the full jump and dash poses.
                if (skin.GetFloat("_PlayerJump")==0 && skin.GetFloat("_DashForm")==0)
                    drop = Vector3.MoveTowards(pose,drop,.22f);
                pose = Vector3.Lerp(pose,drop,anchor.w);
            }
            nozzle = pose+Vector3.up*(center.y-body.position.y);
            nozzle.y = Mathf.Max(1.01f,nozzle.y);
            // Lift the mouth around the centre of the head. Keep the same
            // pitch for the hollow, expression and the water at the lip.
            float pitch = Mathf.SmoothStep(0,Mathf.PI*.25f,Open);
            float lift = Mathf.Sin(pitch);
            float forward = Mathf.Cos(pitch);
            skin.SetVector("_JetAim",axis*forward+Vector3.up*lift);
            nozzle.y += .79f*lift;
            nozzle.z += .55f*(forward-1);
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
            var mouth = Mouth(player,center,skin,axis);
            skin.SetVector("_Mouth",new Vector4(mouth.x,mouth.y,mouth.z,Open));
            if (!Firing || age<=Windup || dt<=0) return;

            float elapsed = Mathf.Min(dt,age-Windup);
            float turning = Mathf.Clamp(spin.End-spin.Age+dt,0,dt);
            if (spin.End<=0) turning = 0;
            bool first = flight.Count==0;
            flight.Pour(mouth,axis,age,dt,elapsed,turning*WaterSpin.AngularSpeed*Mathf.Rad2Deg,
                        player.DashStarted && !spin.Turning);
            Spit(player.FloorY,first,elapsed);
            float rate = StreamRate*spray.JetDetail;
            sprayCount += elapsed*rate;
            for (; sprayCount>=1; sprayCount--)
                Shed((sprayCount-1)/rate);

            if (flight.Wall.collider) Strike(flight.Wall,flight.WallAxis,dt);
            else wall = null;

            var ground = flight.Ground;
            if (ground.collider)
            {
                surface.SplashDown(ground,dt);
                spill = touching ? spill-dt : 0;
                // Rapid turns spread the landing zone over several tiles.
                // Keep the resulting foam on the ground it actually hit.
                if (spill<=0 || (ground.point-lastPool).sqrMagnitude>2.25f)
                {
                    spray.GroundJet(ground,flight.GroundAxis,!touching);
                    spill = spray.Range(.057f,.092f);
                    lastPool = ground.point;
                }
            }
            touching = ground.collider;
        }

        void Spit(float floor, bool first, float dt)
        {
            float rate = 104*spray.JetDetail;
            mouthCount += dt*rate;
            int count = (int)mouthCount;
            mouthCount -= count;
            int burst = first ? 61 : 0;
            if (first) mouthAngle = spray.Range(0,2*Mathf.PI);
            for (int i=0; i<burst+count; i++)
            {
                // Time releases between frames, even during a fast spin.
                float elapsed = i<burst ? dt : (i-burst+mouthCount)/rate;
                var (mouth,heading,crest) = flight.LaunchAt(elapsed);
                var axis = (heading+Vector3.up)*.70710678f;
                var side = Vector3.Cross(Vector3.up,heading);
                var up = Vector3.Cross(axis,side);
                // Spread consecutive openings around the rim, with enough
                // jitter to let an occasional pair merge into a wider fan.
                mouthAngle = Mathf.Repeat(mouthAngle+spray.Range(1.93f,2.88f),2*Mathf.PI);
                var radial = side*Mathf.Cos(mouthAngle)+up*Mathf.Sin(mouthAngle);
                var tangent = Vector3.Cross(axis,radial);
                // Let the spray show on the very first frame, but keep the
                // stretching sheets behind the advancing nose of the jet.
                if (i<burst) elapsed += spray.Range(.003f,.008f);
                if (i>=burst || i<18)
                    spray.OutletFan(mouth,axis,radial,tangent,first ? 1 : Mathf.Clamp01(.5f+.36f*crest),elapsed);
                var at = mouth+radial*spray.Range(.71f,.84f)+axis*spray.Range(-.09f,.17f);
                var speed = axis*spray.Range(-3.2f,first ? 10.3f : 5.1f)
                          + radial*spray.Range(2.3f,first ? 7.5f : 5.2f)
                          + tangent*spray.Range(-3.9f,3.9f);
                if (i<burst) elapsed += .009f;
                if (spray.Range(0,1)<.16f)
                    spray.Fling(at,.29f*speed,speed,floor,spray.Range(.072f,.139f),elapsed);
                else spray.Drip(at,speed,floor,spray.Range(.022f,.085f),-elapsed);
            }
        }

        void Shed(float elapsed)
        {
            if (flight.Count<3) return;
            bool end = !flight.Wall.collider && spray.Range(0,1)<.32f;
            float u = end ? spray.Range(.86f,1) : spray.Range(0,1);
            ref var row = ref flight.rows[2+Mathf.RoundToInt(u*(flight.Count-3))];
            float a = spray.Range(0,2*Mathf.PI);
            var outward = row.side*Mathf.Cos(a)+row.up*Mathf.Sin(a);
            var root = row.center+outward*row.radius;
            float floor = flight.Floor(root);
            float speed = end ? spray.Range(.6f,3.7f) : spray.Range(5,11);
            var velocity = row.flow*speed+outward*spray.Range(1.6f,end ? 5.7f : 4.4f);
            velocity.y += end ? spray.Range(-2.2f,1.4f) : spray.Range(-.87f,1.9f);
            if (spray.Range(0,1)<(end ? .30f : .145f))
                spray.Fling(root,velocity*.38f,velocity,floor,spray.Range(.083f,end ? .18f : .127f),elapsed,1.25f);
            else spray.Drip(root,velocity,floor,spray.Range(.026f,end ? .10f : .085f),-elapsed,1.45f);
        }

        void Strike(RaycastHit hit, Vector3 axis, float dt)
        {
            var normal = new Vector3(hit.normal.x,0,hit.normal.z).normalized;
            var across = Vector3.Cross(Vector3.up,normal);
            float floor = flight.Floor(hit.point+normal*.14f);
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
