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
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        static readonly int Jump = Animator.StringToHash("Base Layer.Jump");
        CharacterController motor;
        MaterialPropertyBlock footprints;
        Quaternion startingRotation;
        static readonly int[] Trail = {
            Shader.PropertyToID("_Trail0"), Shader.PropertyToID("_Trail1"),
            Shader.PropertyToID("_Trail2"), Shader.PropertyToID("_Trail3")
        };
        readonly Vector4[] trail = new Vector4[Trail.Length];
        Vector4 launch, landing;
        float verticalSpeed, launchSpeed, sampleAge;
        int animationState;

        public float WalkLift { get; private set; }
        // Only a jump launched by the player can produce a cascade. Reserve
        // progress 1 for actual contact, even after a low frame rate step.
        public float JumpProgress { get; private set; } = -1;
        public float LandingAge => JumpProgress==1 ? landing.z : -1;
        public Vector3 GroundPoint { get; private set; }
        internal Vector3 TakeoffPoint => new Vector3(launch.x,FloorY,launch.y);
        internal float FloorY => ground.bounds.max.y;
        internal Vector3 Velocity { get; private set; }
        internal Vector3 RunVelocity => Vector3.ClampMagnitude(Velocity/Mathf.Max(.01f,speed),1);
        internal bool Grounded => motor && motor.isGrounded;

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
            Velocity = Vector3.zero;
            launch = landing = default;
            sampleAge = 0;
            System.Array.Clear(trail,0,trail.Length);
            if (ground) ground.SetPropertyBlock(null);
        }

        // WaterMorph calls this after selecting a form, before updating the
        // water and camera, so all three use this frame's position.
        public void Step(Camera view, bool playable, float dt)
        {
            var keys = Keyboard.current;
            Vector3 direction = Vector3.zero;
            var start = transform.position;
            launch.z += dt;
            landing.z += dt;
            if (!playable) JumpProgress = -1;
            if (playable && keys != null)
            {
                float x = keys.dKey.ReadValue()-keys.aKey.ReadValue();
                float z = keys.wKey.ReadValue()-keys.sKey.ReadValue();
                Vector3 right = Vector3.ProjectOnPlane(view.transform.right,Vector3.up);
                direction = (x*right + z*Vector3.Cross(right,Vector3.up)).normalized;
                if (keys.spaceKey.wasPressedThisFrame && motor.isGrounded && jumpHeight>0)
                {
                    verticalSpeed = launchSpeed = Mathf.Sqrt(2*gravity*jumpHeight);
                    JumpProgress = 0;
                    launch = new Vector4(start.x,start.z,0,1);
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
            var bounds = ground.bounds;
            float margin = motor.radius + .4f;
            next.x = Mathf.Clamp(next.x,bounds.min.x+margin,bounds.max.x-margin);
            next.z = Mathf.Clamp(next.z,bounds.min.z+margin,bounds.max.z-margin);
            next.y += (verticalSpeed - .5f*gravity*dt)*dt;
            bool falling = !motor.isGrounded && verticalSpeed < 0;
            CollisionFlags hits = motor.Move(next-start);
            var delta = transform.position-start;
            Velocity = new Vector3(delta.x,0,delta.z)/dt;
            verticalSpeed -= gravity*dt;
            if (JumpProgress>=0 && JumpProgress<1)
            {
                GroundPoint = new Vector3(transform.position.x,bounds.max.y,transform.position.z);
                JumpProgress = Mathf.Clamp(.5f*(1-verticalSpeed/launchSpeed),0,.999f);
            }
            if ((hits & CollisionFlags.Below)!=0)
            {
                if (falling)
                {
                    if (JumpProgress>=0)
                    {
                        landing = new Vector4(GroundPoint.x,GroundPoint.z,0,1);
                        JumpProgress = 1;
                    }
                }
                verticalSpeed = -2;
            }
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
            const float interval = .14f;
            Vector3 p = transform.position;
            for (int i=0; i<trail.Length; i++) trail[i].z += dt;
            sampleAge += dt;
            if (sampleAge>=interval)
            {
                sampleAge -= interval;
                for (int i=trail.Length-1; i>0; i--) trail[i] = trail[i-1];
                Vector3 q = p-Velocity*sampleAge;
                trail[0] = new Vector4(q.x,q.z,sampleAge,contact*run);
            }
            for (int i=0; i<trail.Length; i++) footprints.SetVector(Trail[i],trail[i]);
            footprints.SetVector("_Player",new Vector4(p.x,p.z,Mathf.Max(0,p.y-FloorY),playable ? 1 : 0));
            footprints.SetVector("_Contact",new Vector4(t,contact,run,0));
            footprints.SetVector("_Takeoff",launch);
            footprints.SetVector("_Landing",landing);
            ground.SetPropertyBlock(footprints);
        }
    }
}
