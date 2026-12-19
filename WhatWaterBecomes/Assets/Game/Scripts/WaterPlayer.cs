using UnityEngine;

namespace WhatWaterBecomes
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class WaterPlayer : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] MeshRenderer ground;
        [SerializeField, Min(0)] float speed = 3.6f;
        [SerializeField, Min(1), Tooltip("Turn speed in degrees per second before the reversal boost.")]
        float turnSpeed = 450;
        [SerializeField, Min(0)] float jumpHeight = 1.65f;
        [SerializeField, Min(1)] float gravity = 26;

        const float DashDuration = .26f;
        const float RepeatDelay = .105f;
        const float Arrival = .065f;
        const float CoyoteTime = .085f;
        const float JumpBuffer = .13f;
        static readonly int WetPoint = Shader.PropertyToID("_WetPoint");
        static readonly int WetNormal = Shader.PropertyToID("_WetNormal");
        static readonly int CourseTarget = Shader.PropertyToID("_CourseTarget");
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        static readonly int Jump = Animator.StringToHash("Base Layer.Jump");
        static readonly int CoursePlayer = Shader.PropertyToID("_CoursePlayer");
        CharacterController motor;
        MaterialPropertyBlock footprints;
        static readonly int[] Trail = {
            Shader.PropertyToID("_Trail0"), Shader.PropertyToID("_Trail1"),
            Shader.PropertyToID("_Trail2"), Shader.PropertyToID("_Trail3")
        };
        readonly Vector4[] trail = new Vector4[Trail.Length];
        Vector4 launch, landing;
        readonly RaycastHit[] picks = new RaycastHit[16];
        Vector3 destination, dashTravel, blockedNormal, contactPoint, contactNormal;
        bool steering, queuedDash, tracingDash, reachedTarget;
        float repeat, blockedHeight, pace, stuck, targetAge, jumpBuffer, grace;
        float closing, wallHeight;
        Collider struck;
        Vector4 wet;

        // Snapshot the strongest side contact during Move. The controller can
        // also report a floor and several bevels in the same step.
        internal struct Impact
        {
            public Vector3 center, normal;
            public float floor, energy, tangent, curvature;
        }
        internal Impact WallHit { get; private set; }
        internal bool DashStarted { get; private set; }
        internal bool DashStep { get; private set; }
        internal float Turn { get; private set; }
        float dashProgress = 1;
        float verticalSpeed, launchSpeed, sampleAge;
        int animationState;

        public float WalkLift { get; private set; }
        // Only a jump launched by the player can produce a cascade. Reserve
        // progress 1 for actual contact, even after a low frame rate step.
        public float JumpProgress { get; private set; } = -1;
        public float LandingAge => JumpProgress==1 ? landing.z : -1;
        public Vector3 GroundPoint { get; private set; }
        internal Vector3 TakeoffPoint { get; private set; }
        // The grounded capsule rests one skin width above its support.
        // Snap the last millimetre so float noise cannot switch off field ripples.
        internal Vector3 Feet
        {
            get
            {
                var p = transform.position;
                if (Grounded)
                {
                    p.y -= motor.skinWidth;
                    float floor = ground.bounds.max.y;
                    if (p.y<=floor+.001f) p.y = floor;
                }
                return p;
            }
        }
        internal Vector3 Velocity { get; private set; }
        internal Vector3 RunVelocity => Vector3.ClampMagnitude(Velocity/Mathf.Max(.01f,speed),1);
        internal float FloorY => Grounded ? Feet.y : ground.bounds.max.y;
        internal bool Grounded => motor && motor.isGrounded;
        bool Dashing => dashProgress<1;
        internal float DashProgress => dashProgress;

        void Awake()
        {
            motor = GetComponent<CharacterController>();
            footprints = new MaterialPropertyBlock();
        }

        // isGrounded reflects the last Move, including on the first input frame.
        void Start() => motor.Move(Vector3.down*.05f);

        void OnDisable()
        {
            animationState = 0;
            WalkLift = 0;
            JumpProgress = -1;
            dashProgress = 1;
            steering = queuedDash = tracingDash = reachedTarget = DashStep = DashStarted = false;
            repeat = pace = stuck = jumpBuffer = grace = verticalSpeed = Turn = 0;
            blockedNormal = default;
            WallHit = default;
            Shader.SetGlobalVector(CourseTarget,Vector4.zero);
            wet = default;
            Shader.SetGlobalVector(WetPoint,Vector4.zero);
            Velocity = Vector3.zero;
            launch = landing = default;
            sampleAge = 0;
            System.Array.Clear(trail,0,trail.Length);
            Shader.SetGlobalVector(CoursePlayer,Vector4.zero);
            if (ground) ground.SetPropertyBlock(null);
        }

        // Pick the nearest course surface, excluding our own capsule. This
        // works in both camera projections and keeps raised pads selectable.
        internal void Aim(Camera view, Vector2 pixel, bool pressed)
        {
            var ray = view.ScreenPointToRay(pixel);
            float nearest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(ray,picks,view.farClipPlane,
                                                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for (int i=0; i<count; i++)
            {
                var hit = picks[i];
                if (hit.collider==motor || hit.distance>=nearest) continue;
                nearest = hit.distance;
            }
            if (float.IsInfinity(nearest))
            {
                var plane = new Plane(Vector3.up,-ground.bounds.max.y);
                if (!plane.Raycast(ray,out nearest)) return;
            }
            if (pressed)
            {
                reachedTarget = false;
                targetAge = stuck = 0;
            }
            destination = ray.GetPoint(nearest);
            steering = true;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!tracingDash || Mathf.Abs(hit.normal.y)>.64f) return;
            var n = new Vector3(hit.normal.x,0,hit.normal.z).normalized;
            float approach = -Vector3.Dot(n,transform.forward);
            if (approach<=Mathf.Max(.06f,closing)) return;
            closing = approach;
            contactNormal = n;
            contactPoint = hit.point;
            struck = hit.collider;
            wallHeight = struck.bounds.max.y;
        }

        // Sample both sides once on contact. A rounded post bends the film
        // around it, but a missing sample at a sharp corner releases the lip.
        float Curvature(Vector3 point, Vector3 side)
        {
            var center = point+contactNormal*.42f;
            const float span = .72f;
            if (!struck.Raycast(new Ray(center+side*span,-contactNormal),out var a,1.1f) ||
                !struck.Raycast(new Ray(center-side*span,-contactNormal),out var b,1.1f)) return 0;
            return Mathf.Clamp(Vector3.Dot(a.normal-b.normal,side)/(2*span),0,1.1f);
        }

        void HitWall(float speedFraction)
        {
            var point = contactPoint;
            float floor = ground.bounds.max.y;
            point.y = Mathf.Clamp(Feet.y+.91f,floor+.15f,Mathf.Max(floor+.15f,wallHeight-.09f));
            var side = Vector3.Cross(Vector3.up,contactNormal);
            WallHit = new Impact {
                center = point, floor = floor, normal = contactNormal,
                tangent = Vector3.Dot(transform.forward,side), curvature = Curvature(point,side),
                energy = Mathf.Lerp(.23f,1,Mathf.Sqrt(closing*speedFraction))
            };
            struck = null;
            wet = new Vector4(point.x,point.y,point.z,.001f);
            Shader.SetGlobalVector(WetNormal,new Vector4(contactNormal.x,contactNormal.z,WallHit.energy,WallHit.tangent));
            blockedNormal = contactNormal;
            blockedHeight = wallHeight;
            steering = false;
            dashProgress = 1;
            pace = 0;
        }

        // The first stroke moves at once, then gathers speed as the crest
        // forms. Integrate by difference to keep the same endpoint at any FPS.
        static float DashDistance(float phase)
        {
            float tail = 1-phase;
            float square = tail*tail;
            return Mathf.Sin(phase*Mathf.PI*.5f)-.76f*phase*tail*square*square;
        }

        void BeginDash(Vector3 direction, float remaining)
        {
            // One repeat of the prototype floor texture spans two grid squares.
            float tiling = Mathf.Abs(ground.sharedMaterial.GetTextureScale("_BaseMap").x);
            float distance = tiling>0 ? 1/tiling : 5.2f;
            transform.rotation = Quaternion.LookRotation(direction);
            dashTravel = direction*Mathf.Min(distance,remaining);
            DashStarted = true;
            queuedDash = false;
            dashProgress = sampleAge = pace = 0;
        }

        Vector3 WalkTowards(Vector3 direction, float remaining, float dt)
        {
            if (!steering)
            {
                pace = 0;
                return Vector3.zero;
            }
            float targetYaw = Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            float yaw = transform.eulerAngles.y;
            float turn = Mathf.DeltaAngle(yaw,targetYaw);
            Turn = Mathf.Clamp(turn/62,-1,1);
            // Pivot briskly on a reversal. The crown catches up after the hips.
            float step = turnSpeed*dt*(1+.86f*Mathf.Abs(Turn));
            transform.rotation = Quaternion.Euler(0,Mathf.MoveTowardsAngle(yaw,targetYaw,step),0);
            float brake = Mathf.Sqrt(2*speed*9*remaining);
            pace = Mathf.MoveTowards(pace,Mathf.Min(speed,brake),speed*dt*8);
            float forward = Mathf.Max(0,Vector3.Dot(transform.forward,direction));
            return transform.forward*(Mathf.Min(remaining,pace*dt)*forward);
        }

        // WaterMorph passes one input sample before updating water and camera.
        // Horizontal dashes never reset the jump's vertical trajectory.
        internal void Step(bool playable, float dt, bool jumpPressed, bool dashPressed, bool dashHeld)
        {
            var start = transform.position;
            launch.z += dt;
            landing.z += dt;
            targetAge += dt;
            DashStarted = false;
            WallHit = default;
            Turn = 0;
            repeat -= dt;
            grace = Grounded ? CoyoteTime : grace-dt;
            jumpBuffer = jumpPressed ? JumpBuffer : jumpBuffer-dt;
            if (!playable)
            {
                JumpProgress = -1;
                dashProgress = 1;
                steering = queuedDash = reachedTarget = false;
                jumpBuffer = pace = 0;
                blockedNormal = default;
            }

            var to = destination-start;
            to.y = 0;
            float distance = to.magnitude;
            if (steering && distance<=Arrival)
            {
                steering = false;
                reachedTarget = true;
            }
            Vector3 direction = steering ? to/distance : transform.forward;
            if (!dashHeld || dashPressed || (blockedNormal!=Vector3.zero &&
                (Feet.y>=blockedHeight || Vector3.Dot(direction,blockedNormal)>-.06f)))
                blockedNormal = default;
            if (!dashHeld || dashPressed || steering) reachedTarget = false;
            if (playable)
            {
                if (jumpBuffer>0 && grace>0 && jumpHeight>0)
                {
                    verticalSpeed = launchSpeed = Mathf.Sqrt(2*gravity*jumpHeight);
                    JumpProgress = 0;
                    TakeoffPoint = Feet;
                    launch = new Vector4(start.x,start.z,0,TakeoffPoint.y<=ground.bounds.max.y ? 1 : 0);
                    jumpBuffer = grace = 0;
                }
                // A fresh press can chain out of a dash. Holding repeats after
                // recovery, except against the same wall or at the clicked goal.
                queuedDash |= dashPressed;
                bool repeatDash = dashHeld && repeat<=0 && !reachedTarget && blockedNormal==Vector3.zero;
                if (!Dashing && (queuedDash || repeatDash))
                    BeginDash(direction,steering ? distance : float.PositiveInfinity);
            }

            DashStep = Dashing;
            var next = start;
            float speedFraction = 0;
            if (DashStep)
            {
                float from = DashDistance(dashProgress);
                dashProgress = Mathf.Min(1,dashProgress+dt/DashDuration);
                float step = DashDistance(dashProgress)-from;
                next += dashTravel*step;
                speedFraction = Mathf.Clamp01(dashTravel.magnitude*step/(dt*31.4f));
            }
            else next += WalkTowards(direction,distance,dt);

            var bounds = ground.bounds;
            float margin = motor.radius+.4f;
            var intended = next;
            next.x = Mathf.Clamp(next.x,bounds.min.x+margin,bounds.max.x-margin);
            next.z = Mathf.Clamp(next.z,bounds.min.z+margin,bounds.max.z-margin);
            if (next!=intended)
            {
                dashProgress = 1;
                steering = false;
                reachedTarget = true;
            }
            next.y += (verticalSpeed - .5f*gravity*dt)*dt;
            bool falling = !Grounded && verticalSpeed < 0;
            closing = 0;
            tracingDash = DashStep;
            CollisionFlags hits = motor.Move(next-start);
            tracingDash = false;
            var delta = transform.position-start;
            Velocity = new Vector3(delta.x,0,delta.z)/dt;
            if (closing>0) HitWall(speedFraction);
            if (DashStep && !Dashing) repeat = RepeatDelay;
            if (steering)
            {
                // A single click should not keep pushing a blocked capsule.
                stuck = !DashStep && Mathf.Abs(Turn)<.05f && Velocity.sqrMagnitude<.01f ? stuck+dt : 0;
                if (stuck>.14f) steering = false;
            }
            verticalSpeed -= gravity*dt;
            bool below = (hits & CollisionFlags.Below)!=0;
            if (JumpProgress>=0 && JumpProgress<1)
            {
                var point = Feet;
                if (below && falling)
                {
                    landing = new Vector4(point.x,point.z,0,point.y<=bounds.max.y ? 1 : 0);
                    JumpProgress = 1;
                }
                else
                {
                    // Keep the stream relative to its launch plane until contact.
                    // If the jump drops below that plane, follow the falling feet.
                    point.y = Mathf.Min(point.y,TakeoffPoint.y);
                    JumpProgress = Mathf.Clamp(.5f*(1-verticalSpeed/launchSpeed),0,.999f);
                }
                GroundPoint = point;
            }
            if (below) verticalSpeed = -2;
            else if ((hits & CollisionFlags.Above)!=0) verticalSpeed = 0;

            bool moving = Velocity.sqrMagnitude>.01f;
            int state = !motor.isGrounded ? Jump : moving ? Walk : Idle;
            if (!animator.isActiveAndEnabled) animationState = 0;
            else if (state!=animationState)
            {
                animator.CrossFadeInFixedTime(state,state==Jump ? .09f : .13f,0,0);
                animationState = state;
            }
            // The stride poses put the toes slightly lower than the idle pose.
            WalkLift = Mathf.MoveTowards(WalkLift,state==Walk ? .07f : 0,dt*.6f);
        }

        // Keep old wave centres in world space after a jump, turn or morph.
        internal void DrawGround(float t, float dt, bool playable, float contact, float run)
        {
            if (dt<=0) return;
            float interval = DashStep ? .05f : .14f;
            Vector3 p = Feet;
            // The course only cuts away surfaces between the camera and the player.
            Shader.SetGlobalVector(CoursePlayer,new Vector4(p.x,p.y,p.z,1));
            if (wet.w>0)
            {
                wet.w += dt;
                if (wet.w>1.65f) wet.w = 0;
                Shader.SetGlobalVector(WetPoint,wet);
            }
            Shader.SetGlobalVector(CourseTarget,steering ?
                new Vector4(destination.x,destination.y,destination.z,.001f+targetAge) : Vector4.zero);
            float height = Mathf.Max(0,p.y-ground.bounds.max.y);
            if (height>0) contact = 0;
            for (int i=0; i<trail.Length; i++) trail[i].z += dt;
            sampleAge += dt;
            while (sampleAge>=interval)
            {
                sampleAge -= interval;
                for (int i=trail.Length-1; i>0; i--) trail[i] = trail[i-1];
                Vector3 q = p-Velocity*sampleAge;
                trail[0] = new Vector4(q.x,q.z,sampleAge,contact*run*(DashStep ? 1.6f : 1));
            }
            for (int i=0; i<trail.Length; i++) footprints.SetVector(Trail[i],trail[i]);
            footprints.SetVector("_Player",new Vector4(p.x,p.z,height,playable ? 1 : 0));
            footprints.SetVector("_Contact",new Vector4(t,contact,run,0));
            footprints.SetVector("_Takeoff",launch);
            footprints.SetVector("_Landing",landing);
            ground.SetPropertyBlock(footprints);
        }
    }
}
