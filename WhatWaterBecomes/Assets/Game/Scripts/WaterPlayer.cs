using UnityEngine;

namespace WhatWaterBecomes
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class WaterPlayer : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] Vector2 fieldSize = new Vector2(265.6f,297.6f);
        public const float BasinDepth = .17f;
        public const float FoundationHeight = -9;
        [SerializeField] MeshRenderer basin;
        internal MeshRenderer Basin => basin;
        [SerializeField] AudioSource splashes;
        [SerializeField] internal AudioClip wade, rush, land;

        internal void SplashSound(AudioClip clip, float volume)
        {
            if (clip && splashes && splashes.isActiveAndEnabled) splashes.PlayOneShot(clip,volume);
        }

        [SerializeField, Min(0)] float speed = 7.2f;
        [SerializeField, Min(1), Tooltip("Turn speed in degrees per second before the reversal boost.")]
        float turnSpeed = 450;
        [SerializeField, Min(0)] float jumpHeight = 2.475f;
        [SerializeField, Min(1)] float gravity = 26;

        const float DashDuration = .26f;
        const float DashTiles = 4;
        internal const float DashSettleTime = .382f;
        const float RepeatDelay = .105f;
        const float CoyoteTime = .085f;
        const float JumpBuffer = .13f;
        const float UphillLoss = .25f;
        // Allow even near-vertical terrain, but reject roundoff on the sides of boxes.
        const float MinGroundY = .00001f;
        const float FlatGroundY = .999999f;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        static readonly int Jump = Animator.StringToHash("Base Layer.Jump");
        static readonly int CoursePlayer = Shader.PropertyToID("_CoursePlayer");
        CharacterController motor;
        ValleyRiver river;
        float landingAge;
        Vector3 dashStart, dashTravel, blockedNormal, contactPoint, contactNormal;
        bool queuedDash, tracingDash, againstWall;
        float repeat, blockedHeight, jumpBuffer, grace;
        float closing, wallHeight, wallTravel;
        Vector3 supportPoint, supportNormal;
        Collider struck;
        internal Renderer WallSurface { get; private set; }

        // Snapshot the strongest side contact during Move. The controller can
        // also report a floor and several bevels in the same step.
        internal struct Impact
        {
            public Vector3 center, normal;
            public float floor, energy, travel, tangent, curvature;
        }
        internal Impact WallHit { get; private set; }
        internal bool JumpStarted { get; private set; }
        internal bool DashStarted { get; private set; }
        internal bool DashStep { get; private set; }
        internal float DashFloor { get; private set; }

        // Signed time from the stop, negative while approaching it. Drive
        // the body and the spray from the same instant between frames.
        internal float DashExit { get; private set; } = 1;
        internal float Turn { get; private set; }
        float dashProgress = 1;
        float verticalSpeed, launchSpeed;
        int animationState;
        AnimatorCullingMode cullingMode;

        public float WalkLift { get; private set; }
        // Only a jump launched by the player tucks the rig into a drop.
        // Reserve progress 1 for contact, including on a short landing.
        public float JumpProgress { get; private set; } = -1;
        public float LandingAge => JumpProgress==1 ? landingAge : -1;
        public Vector3 GroundPoint { get; private set; }
        internal Vector3 TakeoffPoint { get; private set; }
        internal Vector3 DashPoint { get; private set; }
        internal bool DashPlanted { get; private set; }
        // The grounded capsule rests one skin width above its support.
        // Keep the contact plane stable across tiny changes in capsule height.
        internal Vector3 Feet
        {
            get
            {
                var p = transform.position;
                if (Grounded)
                {
                    p.y -= motor.skinWidth;
                    float floor = FoundationHeight;
                    if (p.y<=floor+.001f) p.y = floor;
                }
                return p;
            }
        }
        // At a lip the capsule's centre can be beyond the platform. Put
        // the source on the point still touching the rounded lower cap.
        internal Vector3 WaterPoint
        {
            get
            {
                var feet = Feet;
                float rise = supportPoint.y-feet.y;
                return Grounded && Support && rise>.01f && rise<motor.radius ? supportPoint : feet;
            }
        }
        internal Vector3 Velocity { get; private set; }
        internal float VerticalSpeed => Grounded ? 0 : verticalSpeed;
        internal float ImpactSpeed { get; private set; }
        internal float ImpactAge { get; private set; }
        internal bool LandedHard => ImpactSpeed>2.1f;
        internal float LaunchSpeed => launchSpeed;
        internal float SoleY => transform.position.y-motor.skinWidth;
        Vector3 LowerCap => transform.TransformPoint(motor.center)
                          - Vector3.up*(motor.height*.5f-motor.radius);

        // Orient the visible body around the lower sphere. The capsule,
        // steering and jump axis stay upright.
        internal Vector3 PoseUp { get; private set; } = Vector3.up;
        internal Vector3 PoseOrigin => PoseUp==Vector3.up ? transform.position : LowerCap-PoseUp*motor.radius;

        // An uphill Move can report Sides or no hit at all. Check along the
        // contact normal: the ground directly below can be many metres away.
        bool TouchingSlope(Collider surface, Vector3 normal)
        {
            if (normal.y<=MinGroundY || normal.y>=FlatGroundY) return false;
            float skin = motor.skinWidth;
            float radius = motor.radius-skin;
            // At a crest the lower cap rolls around the edge. Sweep a
            // slightly smaller sphere to follow that arc across triangles.
            float reach = skin*2+motor.stepOffset*motor.stepOffset/(2*radius);
            if (!Physics.SphereCast(LowerCap,radius,-normal,out var hit,reach,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.collider==motor || hit.normal.y<=MinGroundY)
            {
                // Where a wall meets the slope, it can win the sweep by
                // a fraction of a skin width. Check the previous face too.
                if (!surface || !surface.Raycast(new Ray(LowerCap,-normal),out hit,motor.radius+skin+.001f)
                    || hit.normal.y<=MinGroundY) return false;
            }
            Support = hit.collider;
            supportPoint = hit.point;
            supportNormal = hit.normal;
            return true;
        }

        // The gas cushion vents sideways at a lip. A glancing contact
        // should not load the entire underside as we clear a platform.
        float Coverage(Vector3 point)
        {
            var offset = point-transform.position;
            offset.y = 0;
            return 1-Mathf.SmoothStep(0,1,(offset.magnitude/motor.radius-.05f)/.77f);
        }

        // Probe the same lower cap that will land. This is a visual
        // pressure sample only. Move still owns every collision.
        internal float FilmSupport(float reach)
        {
            if (Grounded) return Support ? Coverage(supportPoint) : 1;
            float floor = 1-Mathf.SmoothStep(0,1,(SoleY-FoundationHeight)/reach);
            if (Physics.SphereCast(LowerCap,motor.radius,Vector3.down,out var hit,reach+motor.skinWidth,
                                   Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && hit.collider!=motor && hit.normal.y>.38f)
            {
                float near = 1-Mathf.SmoothStep(0,1,(hit.distance-motor.skinWidth)/reach);
                return Mathf.Lerp(floor,near,Coverage(hit.point));
            }
            return floor;
        }

        internal Vector3 RunVelocity => Vector3.ClampMagnitude(Velocity/Mathf.Max(.01f,speed),1);
        // Course measurements survive without a hidden cube. Distance
        // per tile is independent of the visual detail on the ground.
        internal float TileSize => 2.6f;
        internal float FloorY
        {
            get
            {
                if (Grounded) return WaterPoint.y;
                // Cast from inside the capsule, below any overhead crossing.
                if (Physics.Raycast(transform.position+Vector3.up*.1f,Vector3.down,out var hit,
                                    Mathf.Infinity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    && hit.collider!=motor) return hit.point.y;
                return FoundationHeight;
            }
        }
        internal Collider Support { get; private set; }
        internal bool Grounded => motor && (motor.isGrounded || Support);
        internal bool MovingOnGround { get; private set; }
        bool Dashing => dashProgress<1;
        internal float DashProgress => dashProgress;

        void Awake()
        {
            motor = GetComponent<CharacterController>();
            if (basin) river = basin.GetComponent<ValleyRiver>();
        }

        void OnEnable()
        {
            // Keep sampling the head and eyes even when the rest of
            // the rig is tucked inside a jumping or dashing drop.
            if (!animator) return;
            cullingMode = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        // isGrounded reflects the last Move, including on the first input frame.
        void Start() => motor.Move(Vector3.down*.05f);

        void OnDisable()
        {
            if (animator) animator.cullingMode = cullingMode;
            animationState = 0;
            WalkLift = 0;
            PoseUp = Vector3.up;
            JumpProgress = -1;
            dashProgress = DashExit = 1;
            queuedDash = tracingDash = DashStep = DashStarted = JumpStarted = false;
            repeat = jumpBuffer = grace = verticalSpeed = Turn = 0;
            blockedNormal = default;
            WallHit = default;
            WallSurface = null;
            Velocity = Vector3.zero;
            ImpactSpeed = ImpactAge = 0;
            Support = null;
            supportNormal = default;
            MovingOnGround = false;
            landingAge = 0;
            Shader.SetGlobalVector(CoursePlayer,Vector4.zero);
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            // Keep the most upward contact, including a glancing edge
            // reported as Below. Preserve the wall test for side impacts.
            if (hit.normal.y>Mathf.Max(MinGroundY,supportNormal.y))
            {
                supportNormal = hit.normal;
                supportPoint = hit.point;
                Support = hit.collider;
            }
            if (hit.normal.y>MinGroundY || hit.normal.y<-.64f) return;
            againstWall = true;
            if (!tracingDash) return;
            var n = new Vector3(hit.normal.x,0,hit.normal.z).normalized;
            float approach = -Vector3.Dot(n,transform.forward);
            if (approach<=Mathf.Max(.06f,closing)) return;
            if (closing==0)
            {
                // A long frame can slide the capsule along the wall after it
                // hits. Measure the run to first contact in the horizontal plane.
                var center = hit.point+hit.normal*(motor.radius+motor.skinWidth);
                float gap = Vector3.Dot(dashStart-center,n);
                wallTravel = Mathf.InverseLerp(0,-Vector3.Dot(dashTravel,n),gap);
            }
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
            float floor = FloorY;
            // The high end of an incline can be far above the struck edge.
            var above = contactPoint-contactNormal*.04f;
            above.y = wallHeight+.1f;
            if (struck.Raycast(new Ray(above,Vector3.down),out var wall,wallHeight-floor+.2f))
                wallHeight = wall.point.y;
            point.y = Mathf.Clamp(Feet.y+.91f,floor+.15f,Mathf.Max(floor+.15f,wallHeight-.09f));
            var side = Vector3.Cross(Vector3.up,contactNormal);
            WallHit = new Impact {
                center = point, floor = floor, normal = contactNormal, travel = wallTravel,
                tangent = Vector3.Dot(transform.forward,side), curvature = Curvature(point,side),
                energy = Mathf.Lerp(.23f,1,Mathf.Sqrt(closing*speedFraction))
            };
            WallSurface = struck.GetComponent<Renderer>();
            struck = null;
            blockedNormal = contactNormal;
            blockedHeight = wallHeight;
            dashProgress = 1;
        }

        // The first stroke moves at once, then gathers speed as the crest
        // forms. Integrate by difference to keep the same endpoint at any FPS.
        static float DashDistance(float phase)
        {
            float tail = 1-phase;
            float square = tail*tail;
            return Mathf.Sin(phase*Mathf.PI*.5f)-.76f*phase*tail*square*square;
        }

        void BeginDash(Vector3 direction)
        {
            transform.rotation = Quaternion.LookRotation(direction);
            dashStart = transform.position;
            dashTravel = direction*(DashTiles*TileSize);
            DashFloor = FloorY;
            DashPoint = WaterPoint;
            DashPlanted = Grounded;
            DashStarted = true;
            queuedDash = false;
            dashProgress = 0;
        }

        Vector3 WalkTowards(Vector3 direction, float dt)
        {
            if (direction==Vector3.zero) return Vector3.zero;
            float targetYaw = Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            float yaw = transform.eulerAngles.y;
            float turn = Mathf.DeltaAngle(yaw,targetYaw);
            Turn = Mathf.Clamp(turn/62,-1,1);
            // Pivot briskly on a reversal. The crown catches up after the hips.
            float step = turnSpeed*dt*(1+.86f*Mathf.Abs(Turn));
            transform.rotation = Quaternion.Euler(0,Mathf.MoveTowardsAngle(yaw,targetYaw,step),0);
            float forward = Mathf.Max(0,Vector3.Dot(transform.forward,direction));
            Vector3 stride = transform.forward*speed;
            if (Grounded && !JumpStarted && river && river.SampleWater(WaterPoint,out float level,out var current))
            {
                // Wading entrains part of the horizontal flow. A thin film
                // barely resists the foot. A still player can brace against
                // the current, and a dash keeps its four-tile stroke.
                float immersion = Mathf.SmoothStep(0,1,(level-WaterPoint.y)/.67f);
                stride += (current-stride)*(.29f*immersion);
            }
            return stride*(dt*forward);
        }

        bool StepBelow(float reach)
        {
            return Physics.SphereCast(LowerCap,motor.radius,Vector3.down,out var hit,reach,
                       Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && hit.collider!=motor && hit.normal.y>MinGroundY;
        }

        // Preserve the input heading in plan view. Spend the movement budget
        // along the slope so a steeper climb cannot multiply the travel speed.
        static Vector3 AlongSlope(Vector3 heading, float distance, Vector3 normal)
        {
            float rise = -Vector3.Dot(heading,normal);
            if (rise>0)
                distance *= 1-UphillLoss*Mathf.Atan2(rise,normal.y)/(Mathf.PI*.5f);
            var tangent = heading*normal.y+Vector3.up*rise;
            return tangent.normalized*distance;
        }

        // Where a flat joins a steep face the controller still reports the
        // flat as its floor. Split this stride at the first uphill contact.
        Vector3 GroundStep(Vector3 heading, float distance, Vector3 move, ref Vector3 up)
        {
            bool sloped = up.y<FlatGroundY;
            if (distance==0) return sloped ? Vector3.zero : move;
            var path = sloped ? AlongSlope(heading,distance,up) : heading*distance;
            if (sloped)
            {
                // A tangent step can leave a small gap over a rounded top.
                float gap = Vector3.Dot(LowerCap-supportPoint,up)-motor.radius-motor.skinWidth;
                if (gap>0) path -= up*Mathf.Min(gap,distance*.25f);
            }
            float length = path.magnitude;
            if (Physics.SphereCast(LowerCap,motor.radius,path,out var hit,length,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.collider!=motor && hit.normal.y>MinGroundY && Vector3.Dot(path,hit.normal)<0)
            {
                // Reject an interpolated edge normal on a vertical box.
                float skin = motor.skinWidth;
                var ray = new Ray(hit.point+hit.normal*skin,-hit.normal);
                if (hit.collider.Raycast(ray,out var face,2*skin) && face.normal.y>MinGroundY &&
                    Vector3.Dot(path,face.normal)<0)
                {
                    up = face.normal;
                    return Vector3.Lerp(AlongSlope(heading,distance,up),path,hit.distance/length);
                }
            }
            return sloped ? path : move;
        }

        // Keep a fast stroke within the step solver's reach even when one
        // frame covers several treads. Only the final contact holds us up.
        CollisionFlags Move(Vector3 delta)
        {
            float run = new Vector2(delta.x,delta.z).magnitude;
            int count = Mathf.Max(1,Mathf.CeilToInt(run/Mathf.Max(.1f,motor.stepOffset*.5f)));
            var move = delta/count;
            var heading = run>0 ? new Vector3(delta.x,0,delta.z)/run : Vector3.zero;
            CollisionFlags hits = CollisionFlags.None;
            for (int i=0;i<count;i++)
            {
                bool follow = Grounded && verticalSpeed<=0;
                var previous = Support;
                var up = follow && previous ? supportNormal : Vector3.up;
                var step = follow ? GroundStep(heading,run/count,move,ref up) : move;
                var start = transform.position;
                Support = null;
                supportNormal = default;
                againstWall = false;
                hits = (hits & CollisionFlags.Above) | motor.Move(step);
                if (follow && againstWall && step.y>0)
                {
                    // The controller resolves a lift before testing the sides.
                    // Keep only the rise earned by travel along the face.
                    var moved = transform.position-start;
                    float excess = Mathf.Min(moved.y,Vector3.Dot(moved,up)/up.y);
                    if (excess>.0001f) hits |= motor.Move(Vector3.down*excess);
                }
                if (verticalSpeed<=0 && (TouchingSlope(Support,supportNormal) || TouchingSlope(previous,up)))
                    hits |= CollisionFlags.Below;
                else if ((hits & CollisionFlags.Below)!=0) supportNormal = Vector3.up;
                else
                {
                    Support = null;
                    supportNormal = default;
                    if (!follow) continue;

                    // A downhill tread can fall away faster than gravity.
                    float reach = motor.stepOffset+motor.skinWidth;
                    if (StepBelow(reach)) hits |= motor.Move(Vector3.down*reach);
                    if ((hits & CollisionFlags.Below)==0) Support = null;
                }
            }
            return hits;
        }

        // The court is rotated. The corners of its world bounds extend into
        // empty space, so keep the capsule margin in the floor's own axes.
        Vector3 LimitToField(Vector3 start, Vector3 next)
        {
            if (!basin) return next;
            var field = basin.transform;
            var bounds = new Bounds(Vector3.zero,new Vector3(fieldSize.x,0,fieldSize.y));
            var scale = field.lossyScale;
            float margin = motor.radius+.4f;
            float x = bounds.extents.x-margin/Mathf.Abs(scale.x);
            float z = bounds.extents.z-margin/Mathf.Abs(scale.z);
            var to = field.InverseTransformPoint(next)-bounds.center;
            if (Mathf.Abs(to.x)<=x && Mathf.Abs(to.z)<=z) return next;

            float edgeX = Mathf.Clamp(to.x,-x,x), edgeZ = Mathf.Clamp(to.z,-z,z);
            if (!DashStep) return next+field.TransformVector(edgeX-to.x,0,edgeZ-to.z);

            // Stop the stroke at the first edge, without sliding a different
            // distance along it depending on the length of the last frame.
            var from = field.InverseTransformPoint(start)-bounds.center;
            float tx = edgeX==to.x ? 1 : Mathf.InverseLerp(from.x,to.x,edgeX);
            float tz = edgeZ==to.z ? 1 : Mathf.InverseLerp(from.z,to.z,edgeZ);
            blockedNormal = tx<tz ? -Mathf.Sign(to.x)*field.right : -Mathf.Sign(to.z)*field.forward;
            blockedHeight = float.PositiveInfinity;
            dashProgress = 1;
            return Vector3.Lerp(start,next,Mathf.Min(tx,tz));
        }

        // WaterMorph passes one input sample before updating water and camera.
        // Horizontal dashes never reset the jump's vertical trajectory.
        internal void Step(bool playable, float dt, Vector3 movement, bool jumpPressed, bool dashPressed, bool dashHeld,
                           ref WaterSpin spin)
        {
            var start = transform.position;
            landingAge += dt;
            DashStarted = JumpStarted = false;
            WallHit = default;
            WallSurface = null;
            Turn = 0;
            repeat -= dt;
            grace = Grounded ? CoyoteTime : grace-dt;
            jumpBuffer = jumpPressed ? JumpBuffer : jumpBuffer-dt;
            if (!playable)
            {
                JumpProgress = -1;
                dashProgress = 1;
                movement = Vector3.zero;
                queuedDash = false;
                jumpBuffer = 0;
                blockedNormal = default;
            }

            Vector3 direction = movement==Vector3.zero ? transform.forward : movement;
            if (!dashHeld || dashPressed || (blockedNormal!=Vector3.zero &&
                (Feet.y>=blockedHeight || Vector3.Dot(direction,blockedNormal)>-.06f)))
                blockedNormal = default;
            if (playable)
            {
                if (jumpBuffer>0 && grace>0 && jumpHeight>0)
                {
                    verticalSpeed = launchSpeed = Mathf.Sqrt(2*gravity*jumpHeight);
                    JumpStarted = true;
                    JumpProgress = 0;
                    TakeoffPoint = WaterPoint;
                    jumpBuffer = grace = 0;
                }
                // A fresh press can chain out of a dash. Holding repeats after
                // recovery, except while pointing into the same wall or edge.
                queuedDash |= dashPressed;
                bool repeatDash = dashHeld && repeat<=0 && blockedNormal==Vector3.zero;
                if (!Dashing && (queuedDash || repeatDash))
                    BeginDash(direction);
            }

            DashStep = Dashing;
            var next = start;
            float speedFraction = 0;
            float remaining = (1-dashProgress)*DashDuration;
            if (DashStep)
            {
                float from = DashDistance(dashProgress);
                dashProgress = dt+1e-6f>=remaining ? 1 : dashProgress+dt/DashDuration;
                float step = DashDistance(dashProgress)-from;
                next += dashTravel*step;
                // Peak slope of DashDistance. Keep the wall response relative
                // to the stroke even when the course tile size changes.
                speedFraction = Mathf.Clamp01(step*DashDuration/(dt*1.572f));
            }
            else next += WalkTowards(movement,dt);

            // Turn the skin and mouth together after steering.
            if (spin.Amount>0) spin.Face(transform.right,dt);

            next = LimitToField(start,next);
            next.y += (verticalSpeed - .5f*gravity*dt)*dt;
            bool falling = !Grounded && verticalSpeed < 0;
            closing = 0;
            tracingDash = DashStep;
            CollisionFlags hits = Move(next-start);
            tracingDash = false;
            var delta = transform.position-start;
            Velocity = new Vector3(delta.x,0,delta.z)/dt;
            if (closing>0) HitWall(speedFraction);
            if (DashStep && !Dashing)
            {
                repeat = RepeatDelay;
                DashExit = closing>0 ? 0 : Mathf.Max(0,dt-remaining);
            }
            else if (Dashing) DashExit = dt-remaining;
            else DashExit = playable ? Mathf.Min(1,DashExit+dt) : 1;
            bool below = (hits & CollisionFlags.Below)!=0;
            MovingOnGround = below && (next.x!=start.x || next.z!=start.z) && delta.sqrMagnitude>.01f*dt*dt;
            // Only one step crosses the floor, including on a ledge drop
            // or mid-dash. Use the distance actually travelled to contact:
            // integrating the whole frame overstates the force at low FPS.
            ImpactSpeed = below && falling ?
                Mathf.Sqrt(Mathf.Max(0,verticalSpeed*verticalSpeed-2*gravity*delta.y)) : 0;
            verticalSpeed -= gravity*dt;
            // Only the remainder after first contact belongs to the recoil
            // and the detached splash, even if the whole cushion fits in dt.
            ImpactAge = ImpactSpeed>0 ? Mathf.Clamp((-verticalSpeed-ImpactSpeed)/gravity,0,dt) : 0;
            if (ImpactSpeed>0 && (JumpProgress<0 || JumpProgress>=1)) JumpProgress = -1;
            if (JumpProgress>=0 && JumpProgress<1)
            {
                var point = Feet;
                // A controller may already have been placed on the ground
                // when a suspended jump resumes. End the pose on contact
                // even if this step has no new impact energy to transfer.
                if (below && verticalSpeed<=0)
                {
                    point = WaterPoint;
                    landingAge = ImpactAge;
                    JumpProgress = 1;
                }
                else
                {
                    // Keep the public ground reference level with takeoff
                    // until the player drops below the launch plane.
                    point.y = Mathf.Min(point.y,TakeoffPoint.y);
                    JumpProgress = Mathf.Clamp(.5f*(1-verticalSpeed/launchSpeed),0,.999f);
                }
                GroundPoint = point;
            }
            if (below) verticalSpeed = -2;
            else if ((hits & CollisionFlags.Above)!=0) verticalSpeed = 0;

            int state = !Grounded ? Jump : MovingOnGround ? Walk : Idle;
            if (!animator.isActiveAndEnabled) animationState = 0;
            else if (state!=animationState)
            {
                animator.CrossFadeInFixedTime(state,state==Jump ? .09f : .13f,0,0);
                animationState = state;
            }
            // The stride poses put the toes slightly lower than the idle pose.
            WalkLift = Mathf.MoveTowards(WalkLift,state==Walk ? .07f : 0,dt*.6f);
            // Smooth in world space so turning in place cannot swing the
            // downhill side of the pose around with the player's heading.
            Vector3 up = playable && Grounded && Support ? supportNormal : Vector3.up;
            if (PoseUp!=up)
            {
                PoseUp = Vector3.Slerp(PoseUp,up,1-Mathf.Exp(-dt*19));
                if ((PoseUp-up).sqrMagnitude<1e-6f) PoseUp = up;
            }
        }

        internal void DrawGround(float dt, bool playable)
        {
            if (dt<=0) return;
            Vector3 p = WaterPoint;
            // The hovering forms cast a softer contact shadow.
            Shader.SetGlobalVector(CoursePlayer,new Vector4(p.x,p.y,p.z,playable ? 1 : 2));
        }
    }
}
