using UnityEngine;
using UnityEngine.InputSystem;

namespace WhatWaterBecomes
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class WaterPlayer : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] MeshRenderer ground;
        [SerializeField, Min(0)] float speed = 3.6f;
        [SerializeField, Min(1), Tooltip("Maximum turn speed while moving, in degrees per second.")]
        float turnSpeed = 450;
        [SerializeField, Min(0)] float jumpHeight = 1.65f;
        [SerializeField, Min(1)] float gravity = 26;

        const float FormResetSpeed = 900;
        const float DashDuration = .26f;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        static readonly int Jump = Animator.StringToHash("Base Layer.Jump");
        static readonly int CoursePlayer = Shader.PropertyToID("_CoursePlayer");
        CharacterController motor;
        MaterialPropertyBlock footprints;
        Quaternion startingRotation;
        static readonly int[] Trail = {
            Shader.PropertyToID("_Trail0"), Shader.PropertyToID("_Trail1"),
            Shader.PropertyToID("_Trail2"), Shader.PropertyToID("_Trail3")
        };
        readonly Vector4[] trail = new Vector4[Trail.Length];
        Vector4 launch, landing;
        Vector3 dashTravel;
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
        internal bool Grounded => motor && motor.isGrounded;
        internal bool Dashing => dashProgress<1;
        internal float DashProgress => dashProgress;

        void Awake()
        {
            motor = GetComponent<CharacterController>();
            startingRotation = transform.rotation;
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
            Velocity = Vector3.zero;
            launch = landing = default;
            sampleAge = 0;
            System.Array.Clear(trail,0,trail.Length);
            Shader.SetGlobalVector(CoursePlayer,Vector4.zero);
            if (ground) ground.SetPropertyBlock(null);
        }

        // WaterMorph calls this after selecting a form, before updating the
        // water and camera, so all three use this frame's position.
        public void Step(Camera view, bool playable, float dt, bool dashPressed = false)
        {
            var keys = Keyboard.current;
            Vector3 direction = Vector3.zero;
            var start = transform.position;
            launch.z += dt;
            landing.z += dt;
            if (!playable)
            {
                JumpProgress = -1;
                dashProgress = 1;
            }
            else if (dashPressed && Grounded && !Dashing)
            {
                // The prototype texture spans two grid squares per world-space repeat.
                float tiling = Mathf.Abs(ground.sharedMaterial.GetTextureScale("_BaseMap").x);
                dashTravel = transform.forward * (tiling>0 ? 1/tiling : 5.2f);
                dashProgress = 0;
                sampleAge = 0;
            }
            if (playable && !Dashing && keys != null)
            {
                float x = keys.dKey.ReadValue()-keys.aKey.ReadValue();
                float z = keys.wKey.ReadValue()-keys.sKey.ReadValue();
                Vector3 right = Vector3.ProjectOnPlane(view.transform.right,Vector3.up);
                direction = (x*right + z*Vector3.Cross(right,Vector3.up)).normalized;
                if (keys.spaceKey.wasPressedThisFrame && motor.isGrounded && jumpHeight>0)
                {
                    verticalSpeed = launchSpeed = Mathf.Sqrt(2*gravity*jumpHeight);
                    JumpProgress = 0;
                    TakeoffPoint = Feet;
                    launch = new Vector4(start.x,start.z,0,TakeoffPoint.y<=ground.bounds.max.y ? 1 : 0);
                }
            }

            if (!playable)
                transform.rotation = Quaternion.RotateTowards(transform.rotation,startingRotation,FormResetSpeed*dt);
            else if (direction.sqrMagnitude>0)
            {
                float targetYaw = Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
                float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y,targetYaw,turnSpeed*dt);
                transform.rotation = Quaternion.Euler(0,yaw,0);

                // Follow the turn, but pivot in place while facing away from the input.
                var forward = transform.forward;
                direction = forward*Mathf.Max(0,Vector3.Dot(forward,direction));
            }

            var next = start + direction*(speed*dt);
            if (Dashing)
            {
                // Sample cumulative travel, not speed: the last step ends exactly
                // two squares ahead, even if the frame straddles the end.
                float from = Mathf.Sin(dashProgress*Mathf.PI*.5f);
                dashProgress = Mathf.Min(1,dashProgress+dt/DashDuration);
                next += dashTravel*(Mathf.Sin(dashProgress*Mathf.PI*.5f)-from);
            }
            var bounds = ground.bounds;
            float margin = motor.radius + .4f;
            var intended = next;
            next.x = Mathf.Clamp(next.x,bounds.min.x+margin,bounds.max.x-margin);
            next.z = Mathf.Clamp(next.z,bounds.min.z+margin,bounds.max.z-margin);
            if (next!=intended) dashProgress = 1;
            next.y += (verticalSpeed - .5f*gravity*dt)*dt;
            bool falling = !motor.isGrounded && verticalSpeed < 0;
            CollisionFlags hits = motor.Move(next-start);
            if ((hits & CollisionFlags.Sides)!=0) dashProgress = 1;
            var delta = transform.position-start;
            Velocity = new Vector3(delta.x,0,delta.z)/dt;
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
            float interval = Dashing ? .05f : .14f;
            Vector3 p = Feet;
            // The course only cuts away surfaces between the camera and the player.
            Shader.SetGlobalVector(CoursePlayer,new Vector4(p.x,p.y,p.z,1));
            float height = Mathf.Max(0,p.y-ground.bounds.max.y);
            if (height>0) contact = 0;
            for (int i=0; i<trail.Length; i++) trail[i].z += dt;
            sampleAge += dt;
            while (sampleAge>=interval)
            {
                sampleAge -= interval;
                for (int i=trail.Length-1; i>0; i--) trail[i] = trail[i-1];
                Vector3 q = p-Velocity*sampleAge;
                trail[0] = new Vector4(q.x,q.z,sampleAge,contact*run*(Dashing ? 1.6f : 1));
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
