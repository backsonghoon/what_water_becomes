using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // The pose carries momentum. The wake follows actual contact and travel.
    internal sealed class WaterContact : System.IDisposable
    {
        Vector3 velocity, current, offset, rate, wallNormal;
        float dash, turn, stride, wallAge = 1, energy;
        public Vector3 Current => current;

        // A joint follows its animated position with a small spring in world
        // space. The body's translation is handled separately by the surface.
        // Longer delays towards the tips make a change of direction travel
        // through a limb instead of swinging the whole character as one mass.
        struct Joint
        {
            public Transform bone;
            public Vector3 rest, target, previous, lag, speed;
            public float gain, frequency, damping;
            public int side;
            public bool foot;

            public void Follow(Vector3 bias, Vector3 origin, float dt, bool reset)
            {
                Vector3 sample = target-origin;
                if (reset)
                {
                    lag = speed = Vector3.zero;
                    previous = sample;
                }
                if (dt>0)
                {
                    // A snap turn can swap hands in one tick. Bound the
                    // inherited travel so the hands never cross the body.
                    lag -= Vector3.ClampMagnitude(sample-previous,.24f)*(foot ? .23f : .54f);
                    previous = sample;
                    Vector3 x = lag-bias;
                    Integrate(ref x,ref speed,damping,frequency,dt);
                    lag = x+bias;
                }
                float limit = foot ? .17f : side==0 ? .38f : .32f;
                var shift = Vector3.ClampMagnitude(lag,limit)*gain;
                if (foot) shift.y = Mathf.Max(shift.y,.146f-sample.y);
                bone.position = target+shift;
            }
        }

        readonly WaterBounce bounce;
        readonly SkinnedMeshRenderer skinMesh;
        readonly Transform head;
        readonly Material[] originalMaterials;
        readonly Material faceMaterial;
        readonly Joint[] joints = new Joint[13];
        int jointCount;
        bool posed, tracking;
        float variation;
        float ripplePhase, dashExit = 1, laggedStretch, followThrough;

        void AddJoint(Transform bone, int side, float gain, float frequency, bool foot=false)
        {
            if (jointCount==joints.Length) return;
            joints[jointCount++] = new Joint {
                bone=bone, side=side, gain=gain, foot=foot,
                frequency=frequency, damping=frequency*.49f+1.25f
            };
        }

        public void RestorePose()
        {
            if (!posed) return;
            for (int i=0; i<jointCount; i++)
            {
                ref var joint = ref joints[i];
                if (joint.bone) joint.bone.localPosition = joint.rest;
            }
            posed = false;
        }

        public void FollowPose(WaterPlayer player, float t, float dt)
        {
            if (!skinMesh || !skinMesh.enabled || !skinMesh.gameObject.activeInHierarchy)
            {
                tracking = false;
                return;
            }

            // Read every target before writing its parents. This also works
            // when some tracks are static or an animation is cross-fading.
            for (int i=0; i<jointCount; i++)
            {
                ref var j = ref joints[i];
                j.rest = j.bone.localPosition;
                j.target = j.bone.position;
            }
            var origin = player.transform.position;
            var rightAxis = player.transform.right;
            var facing = player.transform.forward;
            float run = current.magnitude;
            float strideSwing = Mathf.Sin(stride)*run;
            float vertical = Mathf.Clamp(player.VerticalSpeed/9f,-1,1);
            float heave = Mathf.Max(0,-bounce.Stretch)*bounce.Impact;
            float tide = t*4.3f+ripplePhase;
            // The tip takes longer to reverse than the trunk. The spring
            // transports this residual up the curl, through wrists and feet.
            var crest = .74f*offset-.21f*current +
                rightAxis*(.095f*Mathf.Sin(tide)+.061f*Mathf.Cos(t*6.9f)-.31f*turn+.105f*strideSwing)
              + Vector3.up*(.078f*Mathf.Cos(.89f*tide)+.073f*run-.26f*vertical-.24f*heave+.41f*followThrough);
            for (int i=0; i<jointCount; i++)
            {
                ref var j = ref joints[i];
                Vector3 bias = crest;
                if (j.side!=0)
                {
                    float swing = j.side*strideSwing;
                    float roll = Mathf.Sin(tide*1.23f+j.side*1.27f);
                    if (j.foot)
                    {
                        float raised = Mathf.SmoothStep(0,1,(j.target.y-origin.y-.17f)/.23f);
                        bias = (.28f*offset-.15f*current)*(raised+.14f)
                             + rightAxis*j.side*(.10f*heave+.055f*swing+.085f*roll*raised)
                             + Vector3.up*(.063f*raised*roll+.11f*Mathf.Max(0,vertical)-.086f*followThrough*raised);
                    }
                    else
                    {
                        bias = .58f*offset-.14f*current + facing*(.105f*swing-.13f*j.side*turn)
                             + rightAxis*j.side*(.045f+.055f*roll+.105f*run+.17f*heave-.13f*followThrough)
                             + Vector3.up*(.083f*roll-.18f*swing-.21f*vertical+.12f*j.side*turn-.17f*heave
                                          +.32f*followThrough);
                    }
                }
                j.Follow(bias,origin,dt,!tracking);
            }
            tracking = posed = true;
        }

        public WaterContact(SkinnedMeshRenderer body, WaterBounce bounce)
        {
            this.bounce = bounce;
            bounce.Reset();
            skinMesh = body;
            if (body)
            {
                // Draw the visible expression after the two body surfaces
                // and before the detached spray. Leave the asset untouched.
                originalMaterials = body.sharedMaterials;
                if (originalMaterials.Length>=3 && originalMaterials[1] && originalMaterials[1]==originalMaterials[2])
                {
                    Material source = originalMaterials[1];
                    faceMaterial = new Material(source) {
                        name="Water face", hideFlags=HideFlags.DontSave, renderQueue=source.renderQueue+1
                    };
                    faceMaterial.SetFloat("_FaceWrite",1);
                    var slots = body.sharedMaterials;
                    slots[1] = slots[2] = faceMaterial;
                    body.sharedMaterials = slots;
                }
                // RollIceBody has five weighted curl bones, a rigid end
                // marker, three links in each arm and one weighted foot.
                foreach (Transform bone in body.bones)
                {
                    if (!bone) continue;
                    int side = bone.name.Contains("Left") ? -1 : 1;
                    switch (bone.name)
                    {
                        case "mixamorigHead": head = bone; break;
                        case "HeadTip_01": AddJoint(bone,0,.09f,22); break;
                        case "HeadTip_02": AddJoint(bone,0,.26f,19); break;
                        case "HeadTip_03": AddJoint(bone,0,.48f,16); break;
                        case "HeadTip_04": AddJoint(bone,0,.73f,13.5f); break;
                        case "HeadTip_05": AddJoint(bone,0,1,11.5f); break;
                        case "mixamorigLeftArm": case "mixamorigRightArm":
                            AddJoint(bone,side,.22f,23); break;
                        case "mixamorigLeftForeArm": case "mixamorigRightForeArm":
                            AddJoint(bone,side,.58f,17); break;
                        case "mixamorigLeftHand": case "mixamorigRightHand":
                            AddJoint(bone,side,1,13); break;
                        case "mixamorigLeftFoot": case "mixamorigRightFoot":
                            AddJoint(bone,side,1,19,true); break;
                    }
                }
            }
        }

        // Use the tangent at the centre of RollIceBody's curved face inset.
        // Face and eyes share one frame, even while the limbs are submerged.
        // This works with the imported mesh's Read/Write option off.
        public void FaceFrame(MaterialPropertyBlock skin, Vector3 center)
        {
            if (!head) return;
            Vector3 origin = head.TransformPoint(new Vector3(0,.09036f,.24227f))-center;
            Vector3 right = head.TransformVector(Vector3.right);
            Vector3 up = head.TransformVector(new Vector3(0,.91652f,-.4f));
            float scale = Mathf.Max(.001f,right.magnitude);
            skin.SetVector("_EyeCenter",new Vector4(origin.x,origin.y,origin.z,1/scale));
            skin.SetVector("_EyeRight",right/scale);
            skin.SetVector("_EyeUp",up.normalized);
            // Remove the head animation's breathing scale, not the player's
            // overall size. The bone can still carry the gaze and the tilt.
            float size = Mathf.Abs(skinMesh.transform.lossyScale.x);
            skin.SetVector("_FaceScale",new Vector3(size/scale,size/Mathf.Max(.001f,up.magnitude),size/scale));
        }

        public void Dispose()
        {
            RestorePose();
            if (!faceMaterial) return;
            if (skinMesh) skinMesh.sharedMaterials = originalMaterials;
            Object.Destroy(faceMaterial);
        }

        // Exact underdamped response between consecutive changes in velocity.
        // This keeps the same overshoot at short and long frame intervals.
        static void Integrate(ref Vector3 offset, ref Vector3 rate, float damping, float frequency, float dt)
        {
            Vector3 b = (rate+damping*offset)/frequency;
            float sine = Mathf.Sin(frequency*dt), cosine = Mathf.Cos(frequency*dt);
            float decay = Mathf.Exp(-damping*dt);
            Vector3 next = (offset*cosine+b*sine)*decay;
            rate = (b*cosine-offset*sine)*(frequency*decay)-damping*next;
            offset = next;
        }

        // Shape the visible mass, independently of the motor. x is vertical
        // strain, y is extra extension along travel, z blends the pivot from
        // the feet to the centre. w plants the wind-up at the launch point.
        Vector4 Shape(WaterPlayer player, float flight, float dt)
        {
            bool inJump = flight>=0 && flight<1;
            float stretch = bounce.Stretch;
            float lift = inJump ? Mathf.SmoothStep(0,1,(flight-.06f)/.12f) : 0;
            float pin = inJump ? (1-Mathf.SmoothStep(0,1,(flight-.064f)/.112f))
                               * Mathf.Clamp(player.TakeoffPoint.y-player.transform.position.y,-.69f,0)
                               : bounce.Lift;

            // Compression travels from the nose to the tail at the end of
            // a dash. On a collision the wall supplies the longitudinal stop.
            bool active = player.DashStep && player.DashProgress<1;
            if (player.DashStep) dashExit = active ? 1 : 0;
            else dashExit += dt;
            float phase = active ? player.DashProgress : 1;
            float brace = LiquidSurface.Pulse(0,.103f,.226f,phase);
            float drive = LiquidSurface.Pulse(.096f,.295f,.847f,phase);
            float stop = active ? Mathf.SmoothStep(0,1,(phase-.728f)/.242f)
                                : 1-Mathf.SmoothStep(0,1,dashExit/.092f);
            float release = LiquidSurface.Pulse(.021f,.118f,.234f,dashExit)
                         - .44f*LiquidSurface.Pulse(.189f,.268f,.382f,dashExit);
            float collision = energy*(1-Mathf.SmoothStep(0,1,wallAge/.21f));
            float along = -.22f*brace+.35f*drive-.23f*stop*(1-collision)+.083f*release;
            float stroke = -.23f*brace-.31f*drive+(.29f+.073f*collision)*stop-.164f*release;
            float takeover = active ? Mathf.SmoothStep(0,1,phase/.171f)
                                    : 1-Mathf.SmoothStep(0,1,dashExit/.15f);
            stretch = Mathf.Clamp(stretch*(1-takeover)+stroke,-.562f,.62f);
            laggedStretch = Mathf.Lerp(laggedStretch,stretch,1-Mathf.Exp(-19*dt));
            followThrough = laggedStretch-stretch;
            return new Vector4(stretch,along,lift,pin*(1-takeover));
        }

        public void Update(WaterPlayer player, WaterSplash spray, MaterialPropertyBlock skin,
                           float t, float dt, bool playable, bool jumping, bool launched)
        {
            bounce.Advance(player,playable,launched,dt);
            if (!player.isActiveAndEnabled)
            {
                tracking = false;
                velocity = current = offset = rate = default;
                dash = turn = energy = laggedStretch = followThrough = 0;
                dashExit = 1;
                skin.SetVector("_Shape",Vector4.zero);
                skin.SetFloat("_DropTaper",0);
                skin.SetVector("_LiquidMotion",Vector4.zero);
                skin.SetVector("_Balance",Vector4.zero);
                skin.SetVector("_Wall",Vector4.zero);
                skin.SetVector("_Current",Vector4.zero);
                skin.SetVector("_Slosh",Vector4.zero);
                return;
            }
            Vector3 ground = player.WaterPoint;
            bool kickOff = player.DashStarted;
            dash = Mathf.MoveTowards(dash,player.DashStep ? 1 : 0,dt*(player.DashStep ? 18 : 8));
            wallAge += dt;
            if (player.WallHit.energy>0)
            {
                wallAge = 0;
                wallNormal = player.WallHit.normal;
                energy = player.WallHit.energy;
            }
            else if (kickOff) energy = 0;
            // Limit the impulse on the skin at peak dash speed.
            var motion = Vector3.ClampMagnitude(player.Velocity,5.5f);
            Vector3 impulse = velocity-motion;
            velocity = motion;
            if (dt>0 && playable && player.LandedHard)
            {
                variation = spray.Range(-1,1);
                var carried = Vector3.ClampMagnitude(player.Velocity,7);
                spray.Impact(ground,player.Support,carried,player.transform.forward,bounce,player.ImpactAge,t);
                spray.Wake.Impulse(ground,player.Support,bounce.Impact);
                impulse += (carried*.38f+player.transform.right*variation)*bounce.Impact;
            }
            if (dt>0)
            {
                rate = Vector3.ClampMagnitude(rate+1.52f*impulse,8.4f);
                Integrate(ref offset,ref rate,5.5f,12.6f,dt);
                ripplePhase += dt*(.66f*motion.magnitude+.71f*turn);
            }
            current = Vector3.Lerp(current,player.RunVelocity,1-Mathf.Exp(-12*dt));
            float run = current.magnitude;
            float heave = Mathf.Clamp01(3.2f*offset.magnitude+.052f*rate.magnitude);
            float flight = jumping ? player.JumpProgress : -1;
            var shape = Shape(player,flight,dt);
            skin.SetVector("_Shape",shape);
            skin.SetFloat("_DropTaper",bounce.Taper);
            float lift = flight<0 ? 0 : Mathf.SmoothStep(0,1,(flight-.058f)/.11f)
                                        * (1-Mathf.SmoothStep(0,1,(flight-.17f)/.17f));
            // The curl and hands follow the same compression
            // as the free surface, even when its viscosity changes.
            float squash = Mathf.Max(0,-bounce.Stretch)*bounce.Impact;
            float rebound = Mathf.Max(0,bounce.Stretch)*bounce.Impact;
            skin.SetVector("_LiquidMotion",new Vector4(ripplePhase,squash,Mathf.Clamp(player.VerticalSpeed/9f,-1,1),variation*rebound));
            skin.SetVector("_Current",new Vector4(current.x,current.z,run,lift));
            skin.SetVector("_Slosh",new Vector4(offset.x,offset.z,heave,rebound));
            var facing = player.transform.forward;
            skin.SetVector("_Facing",new Vector4(facing.x,facing.y,facing.z,dash));

            // Phase follows distance travelled, so easing to a stop never
            // leaves the character swaying in place. Turn into the new line
            // with the face first, then bring the crest and hands around.
            turn = Mathf.Lerp(turn,player.Turn,1-Mathf.Exp(-14*dt));
            float strideWeight = player.Grounded ? run*(1-dash) : 0;
            stride = Mathf.Repeat(stride+player.RunVelocity.magnitude*dt*8.57f,2*Mathf.PI);
            float press = energy*(1-Mathf.SmoothStep(0,1,(wallAge-.045f)/.143f));
            float recoil = energy*Mathf.Sin(Mathf.Max(0,wallAge-.06f)*23)*Mathf.Exp(-9*wallAge);
            float blink = 1-Mathf.SmoothStep(0,1,Mathf.Abs(Mathf.Repeat(t,3.74f)-2.41f)/.084f);
            // Blinks belong to the resting pose. A hard impact or a turn
            // must not squeeze shut the eyes with the rest of the water.
            if (jumping || player.DashStep || !player.Grounded) blink = 0;
            else blink *= 1-Mathf.SmoothStep(0,1,run*4);
            skin.SetVector("_Balance",new Vector4(turn,strideWeight*Mathf.Sin(stride),
                strideWeight*Mathf.Cos(2*stride),blink));
            skin.SetVector("_Wall",new Vector4(wallNormal.x,wallNormal.z,press,recoil));

            player.DrawGround(dt,playable);
            if (dt>0 && launched)
            {
                spray.Takeoff(player.TakeoffPoint,player.TakeoffSupport,velocity,player.transform.forward,dt);
                spray.Wake.Impulse(player.TakeoffPoint,player.TakeoffSupport,.62f);
            }
            // A landing already displaces the surface at its point of contact.
            // Never project the airborne part of that step across the ground.
            if (dt>0 && player.MovingOnGround && player.ImpactSpeed==0)
                spray.Wake.Push(ground,player.Velocity,player.Support);
        }
    }

    // Fixed world samples of the free surface. Each support has its own
    // waterline. The large floor only visits the rectangle still in motion.
    internal sealed class WaterWake
    {
        const float Cell = .10f, Step = 1f/90;
        const float Gravity = 9.81f, Depth = .27f;
        const float Courant2 = Gravity*Depth*Step*Step/(Cell*Cell);
        static readonly float Speed = Mathf.Sqrt(Gravity*Depth);
        static readonly float Loss = Mathf.Exp(-1.39f*Step);
        static readonly float FoamLoss = Mathf.Exp(-2.28f*Step);

        // The course consists of static, convex walls and posts. Scan their
        // footprints once at the waterline. Each open cell stores just the
        // weight of its solid neighbours in the nine-point stencil.
        struct Boundary
        {
            public const byte Solid = byte.MaxValue;
            NativeArray<byte> cells;
            public bool Created => cells.IsCreated;
            public void Dispose()
            {
                if (cells.IsCreated) cells.Dispose();
            }
            readonly int x0, z0, width, height;

            public Boundary(Bounds field)
            {
                var center = field.center;
                center.y = field.max.y+.05f;
                var extent = field.extents;
                extent.y = .01f;
                var obstacles = Physics.OverlapBox(center,extent,Quaternion.identity,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                var area = new Bounds(center,Vector3.zero);
                foreach (var obstacle in obstacles)
                    if (obstacle is not CharacterController) area.Encapsulate(obstacle.bounds);
                x0 = Mathf.FloorToInt(area.min.x/Cell)-2;
                z0 = Mathf.FloorToInt(area.min.z/Cell)-2;
                width = Mathf.CeilToInt(area.max.x/Cell)-x0+3;
                height = Mathf.CeilToInt(area.max.z/Cell)-z0+3;
                cells = new NativeArray<byte>(width*height,Allocator.Persistent);
                foreach (var obstacle in obstacles)
                {
                    if (obstacle is CharacterController) continue;
                    var b = obstacle.bounds;
                    int end = Mathf.FloorToInt(b.max.z/Cell);
                    for (int z=Mathf.CeilToInt(b.min.z/Cell); z<=end; z++)
                    {
                        var lo = new Vector3(b.min.x-Cell,center.y,z*Cell);
                        var hi = new Vector3(b.max.x+Cell,center.y,z*Cell);
                        float span = hi.x-lo.x;
                        if (!obstacle.Raycast(new Ray(lo,Vector3.right),out var l,span) ||
                            !obstacle.Raycast(new Ray(hi,Vector3.left),out var r,span)) continue;
                        // A grazing horizontal ray loses precision at corners.
                        // Confirm the two ends from above on the same grid.
                        int first = Mathf.CeilToInt((l.point.x-.001f)/Cell);
                        int last = Mathf.FloorToInt((r.point.x+.001f)/Cell);
                        for (int x=first; x<=last; x++)
                        {
                            if (x==first || x==last)
                            {
                                var above = new Vector3(x*Cell,b.max.y+Cell,z*Cell);
                                if (!obstacle.Raycast(new Ray(above,Vector3.down),out _,b.size.y+2*Cell)) continue;
                            }
                            cells[(z-z0)*width+(x-x0)] = Solid;
                        }
                    }
                }
                for (int i=width+1; i<cells.Length-width-1; i++)
                {
                    if (cells[i]!=Solid) continue;
                    for (int dz=-1; dz<=1; dz++)
                        for (int dx=-1; dx<=1; dx++)
                        {
                            int j = i+dz*width+dx;
                            if (cells[j]!=Solid) cells[j] += (byte)(dx*dz==0 ? 4 : 1);
                        }
                }
            }

            public int Weight(int x, int z)
            {
                x -= x0;
                z -= z0;
                return (uint)x<width && (uint)z<height ? cells[z*width+x] : 0;
            }
        }

        // Only the binding refers to a Unity object. The numerical grid and
        // visible mesh can be updated in Burst without touching the collider.
        sealed class Surface
        {
            public Collider support;
            public Grid grid;
            public Surface(Boundary boundary) => grid = new Grid(boundary);
        }

        [BurstCompile]
        struct Grid
        {
            // Addresses wrap, world positions do not. Leave a dry guard
            // band so a far edge can never feed the opposite side.
            readonly int pitch, mask;
            NativeArray<int> indices;
            readonly Boundary boundary;
            NativeArray<float> now, past, foam, shore;
            int left, right, bottom, top, minX, maxX, minZ, maxZ;
            float level;
            public bool Active => left<=right;

            public Grid(Boundary boundary)
            {
                this = default;
                this.boundary = boundary;
                pitch = boundary.Created ? 256 : 128;
                mask = pitch-1;
                indices = new NativeArray<int>(2*(pitch+2),Allocator.Persistent);
                now = new NativeArray<float>(pitch*pitch,Allocator.Persistent);
                past = new NativeArray<float>(now.Length,Allocator.Persistent);
                foam = new NativeArray<float>(now.Length,Allocator.Persistent);
                if (!boundary.Created) shore = new NativeArray<float>(now.Length,Allocator.Persistent);
                left = 1;
            }

            public void Dispose()
            {
                indices.Dispose();
                now.Dispose();
                past.Dispose();
                foam.Dispose();
                if (shore.IsCreated) shore.Dispose();
            }

            int At(int x, int z) => (z&mask)*pitch+(x&mask);

            public bool Fits(bool platform, int x, int z)
            {
                if (shore.IsCreated!=platform) return false;
                return !Active || (x>right-pitch+22 && x<left+pitch-22 &&
                                   z>top-pitch+22 && z<bottom+pitch-22);
            }

            public void Bind(Collider deck, Bounds bounds)
            {
                level = bounds.max.y;
                float margin = deck ? .29f : .09f;
                minX = Mathf.CeilToInt((bounds.min.x-margin)/Cell);
                maxX = Mathf.FloorToInt((bounds.max.x+margin)/Cell);
                minZ = Mathf.CeilToInt((bounds.min.z-margin)/Cell);
                maxZ = Mathf.FloorToInt((bounds.max.z+margin)/Cell);
                if (!deck) return;

                // One mask per visit. Waves can spill a short way over
                // a rail or round pad but never cross a gap to another deck.
                var center = bounds.center;
                center.y = level-.052f;
                for (int z=minZ; z<=maxZ; z++)
                    for (int x=minX; x<=maxX; x++)
                    {
                        var p = new Vector3(x*Cell,center.y,z*Cell);
                        float d = 0;
                        if (deck is BoxCollider) d = Vector3.Distance(p,deck.ClosestPoint(p));
                        else if (deck.Raycast(new Ray(p,center-p),out var edge,(center-p).magnitude))
                            d = edge.distance;
                        shore[At(x,z)] = 1-Mathf.SmoothStep(0,1,d/.28f);
                    }
            }

            void Include(int x, int z)
            {
                if (!Active)
                {
                    left = right = x;
                    bottom = top = z;
                    return;
                }
                if (x<left) left = x;
                if (x>right) right = x;
                if (z<bottom) bottom = z;
                if (z>top) top = z;
            }

            // A pressure ridge with a compensating trough has zero net
            // volume on open water. Setting dh/dt = -c dh/ds launches it
            // away from the hull instead of mirroring it under the body.
            public void Displace(Vector3 p, Vector3 side, float amplitude, float width)
            {
                int cx = Mathf.RoundToInt(p.x/Cell), cz = Mathf.RoundToInt(p.z/Cell);
                int x0 = Mathf.Max(minX,cx-7), x1 = Mathf.Min(maxX,cx+7);
                int z0 = Mathf.Max(minZ,cz-7), z1 = Mathf.Min(maxZ,cz+7);
                float inv = 1/width;
                for (int z=z0; z<=z1; z++)
                {
                    float dz = z*Cell-p.z;
                    for (int x=x0; x<=x1; x++)
                    {
                        float dx = x*Cell-p.x;
                        float q = (dx*side.x+dz*side.z)*inv;
                        float u = (dx*side.z-dz*side.x)*4.8f;
                        float r2 = q*q+u*u;
                        if (r2>12) continue;
                        float push = amplitude*Mathf.Exp(-.5f*r2);
                        Inject(x,z,push*(1-q*q),push*(Speed*inv)*q*(3-q*q),push);
                    }
                }
            }

            // A heavy returning drop leaves a small hollow with a raised rim.
            // Its outward ripple is part of the same surface, even after a turn.
            public void Dent(Vector3 p, float radius, float speed)
            {
                int cx = Mathf.RoundToInt(p.x/Cell), cz = Mathf.RoundToInt(p.z/Cell);
                float inv = 1/(.092f+.38f*radius);
                float force = Mathf.Min(.065f,radius*.038f*speed);
                for (int z=Mathf.Max(cz-5,minZ); z<=Mathf.Min(cz+5,maxZ); z++)
                    for (int x=Mathf.Max(cx-5,minX); x<=Mathf.Min(cx+5,maxX); x++)
                    {
                        float dx = (x*Cell-p.x)*inv, dz = (z*Cell-p.z)*inv;
                        float q = .5f*(dx*dx+dz*dz);
                        if (q>6) continue;
                        float push = force*Mathf.Exp(-q);
                        float h = push*(q-1);
                        Inject(x,z,h,h*5,push);
                    }
            }

            void Inject(int x, int z, float h, float speed, float air)
            {
                if (boundary.Created && boundary.Weight(x,z)==Boundary.Solid) return;
                int i = At(x,z);
                float wet = !shore.IsCreated ? 1 : shore[i];
                if (wet<=0) return;
                now[i] += wet*h;
                past[i] += wet*(h-speed*Step)/Loss;
                foam[i] = Mathf.Min(1,foam[i]+wet*air*3.28f);
                Include(x,z);
            }

            // Direct calls are synchronous. All substeps see the previous
            // swap and the render mesh reads the last completed time slice.
            [BurstCompile]
            public static void Advance(ref Grid grid) => grid.Integrate();

            void Integrate()
            {
                // Centred shallow-water wave equation h_tt = g D laplacian(h)
                // with exponential amplitude loss. Fixed dt keeps the 2D
                // Courant number below the stability limit even on slow frames.
                int dx = right-left<pitch-6 ? 1 : 0;
                int dz = top-bottom<pitch-6 ? 1 : 0;
                int x0 = Mathf.Max(minX,left-dx), x1 = Mathf.Min(maxX,right+dx);
                int z0 = Mathf.Max(minZ,bottom-dz), z1 = Mathf.Min(maxZ,top+dz);
                left = int.MaxValue;
                right = int.MinValue;
                for (int z=z0; z<=z1; z++)
                {
                    int row = (z&mask)*pitch, north = ((z+1)&mask)*pitch, south = ((z-1)&mask)*pitch;
                    for (int x=x0; x<=x1; x++)
                    {
                        int col = x&mask, i = row+col;
                        float h = now[i];
                        // Diagonal neighbours reduce grid-aligned ripples on turns.
                        int west = (x-1)&mask, east = (x+1)&mask;
                        float axial = now[row+west]+now[row+east]+now[north+col]+now[south+col];
                        float diagonal = now[north+west]+now[north+east]+now[south+west]+now[south+east];
                        // Zero normal flux at a wall. Instead of sampling
                        // across the wall, mirror this cell at the boundary.
                        int mirror = !boundary.Created ? 0 : boundary.Weight(x,z);
                        if (mirror==Boundary.Solid) continue;
                        float lap = (4*axial+diagonal-(20-mirror)*h)*(1f/6);
                        float next = Loss*(2*h-Loss*past[i]+Courant2*lap);
                        float bubbles = Mathf.Max(foam[i]*FoamLoss,Mathf.Clamp01(-lap*3.3f-.031f));
                        if (shore.IsCreated)
                        {
                            next *= shore[i];
                            bubbles *= shore[i];
                        }
                        if (Mathf.Abs(next)+Mathf.Abs(h)<.00013f && bubbles<.001f)
                        {
                            past[i] = foam[i] = 0;
                            if (h!=0) Include(x,z);
                            continue;
                        }
                        past[i] = next;
                        foam[i] = bubbles;
                        Include(x,z);
                    }
                }
                var swap = now;
                now = past;
                past = swap;
            }

            int Vertex(ref Buffer wake, int x, int z, int slot)
            {
                if (indices[slot]!=0) return indices[slot]-1;
                int i = At(x,z);
                float h = now[i];
                float sx = (now[At(x+1,z)]-now[At(x-1,z)])*(.5f/Cell);
                float sz = (now[At(x,z+1)]-now[At(x,z-1)])*(.5f/Cell);
                float y = level+.013f+Mathf.Max(0,h);
                if (shore.IsCreated) y -= .17f*(1-shore[i]);
                int n = wake.vertices.Length;
                wake.vertices.Add(new Vector3(x*Cell,y,z*Cell));
                wake.normals.Add(new Vector3(-sx,1,-sz).normalized);
                wake.uv.Add(new Vector2(h,foam[i]));
                indices[slot] = n+1;
                return n;
            }

            bool Visible(int i) => Mathf.Abs(now[i])+.04f*foam[i]>.00115f;

            [BurstCompile]
            public static void Append(ref Grid grid, ref Buffer wake) => grid.Triangulate(ref wake);

            void Triangulate(ref Buffer wake)
            {
                // Keep faint waves in the solver for interference, but only
                // submit quads with a visible corner. Share two rows of indices.
                int stride = pitch+2;
                for (int j=0; j<stride; j++) indices[j] = 0;
                int low = 0, high = stride;
                for (int z=bottom-1; z<=top; z++)
                {
                    for (int k=0; k<right-left+3; k++) indices[high+k] = 0;
                    int row = (z&mask)*pitch, north = ((z+1)&mask)*pitch;
                    bool prev = false;
                    for (int x=left-1; x<=right; x++)
                    {
                        int col = (x+1)&mask;
                        bool wet = Visible(row+col) || Visible(north+col);
                        if (prev || wet)
                        {
                            int j = x-left+1;
                            int a = Vertex(ref wake,x,z,low+j);
                            int b = Vertex(ref wake,x+1,z,low+j+1);
                            int c = Vertex(ref wake,x,z+1,high+j);
                            int d = Vertex(ref wake,x+1,z+1,high+j+1);
                            wake.faces.Add(a); wake.faces.Add(c); wake.faces.Add(b);
                            wake.faces.Add(b); wake.faces.Add(c); wake.faces.Add(d);
                        }
                        prev = wet;
                    }
                    low = high;
                    high = stride-low;
                }
            }
        }

        readonly List<Surface> surfaces = new List<Surface>(4);
        struct Buffer
        {
            public NativeList<Vector3> vertices, normals;
            public NativeList<Vector2> uv;
            public NativeList<int> faces;

            public void Create()
            {
                vertices = new NativeList<Vector3>(16384,Allocator.Persistent);
                normals = new NativeList<Vector3>(16384,Allocator.Persistent);
                uv = new NativeList<Vector2>(16384,Allocator.Persistent);
                faces = new NativeList<int>(6*16384,Allocator.Persistent);
            }

            public void Clear()
            {
                vertices.Clear();
                normals.Clear();
                uv.Clear();
                faces.Clear();
            }

            public void Dispose()
            {
                vertices.Dispose();
                normals.Dispose();
                uv.Dispose();
                faces.Dispose();
            }
        }

        Buffer buffer;
        readonly MeshRenderer display;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly Mesh mesh;
        readonly WaterSplash spray;
        float remainder, distance, nextFleck;
        readonly Bounds field;
        Boundary boundary;
        Vector3 contact, motion;
        Collider ledge;
        public bool Active { get; private set; }

        public WaterWake(WaterSplash owner, Material water, Bounds field)
        {
            spray = owner;
            this.field = field;
            distance = spray.Range(0,48);
            var root = new GameObject("Bow wake") { layer = owner.gameObject.layer };
            root.transform.SetParent(owner.transform,false);
            display = root.AddComponent<MeshRenderer>();
            display.enabled = false;
            display.sharedMaterial = water;
            display.shadowCastingMode = ShadowCastingMode.Off;
            properties.SetFloat("_Spray",2);
            mesh = new Mesh { name = "Wake surface", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        public void Dispose()
        {
            foreach (var surface in surfaces) surface.grid.Dispose();
            boundary.Dispose();
            if (buffer.vertices.IsCreated) buffer.Dispose();
            if (mesh) Object.Destroy(mesh);
        }

        Surface Find(Vector3 p, Collider deck, Bounds bounds)
        {
            int x = Mathf.RoundToInt(p.x/Cell), z = Mathf.RoundToInt(p.z/Cell);
            Surface free = null;
            foreach (var surface in surfaces)
            {
                if (surface.grid.Active && surface.support!=deck) continue;
                if (!surface.grid.Fits(deck!=null,x,z)) continue;
                if (surface.grid.Active) return surface;
                free = surface;
            }
            if (free==null)
            {
                if (!deck && !boundary.Created) boundary = new Boundary(field);
                free = new Surface(deck ? default : boundary);
                surfaces.Add(free);
            }
            free.support = deck;
            free.grid.Bind(deck,bounds);
            return free;
        }

        Surface Waterline(Vector3 ground, Collider support)
        {
            if (ground.y<=field.max.y+.06f) return Find(ground,null,field);
            return support ? Find(ground,support,support.bounds) : null;
        }

        // A full annulus for takeoff or landing, only the outward half
        // at a wall. These impulses interfere with the existing wake.
        public void Impulse(Vector3 point, Collider support, float force, Vector3 normal=default)
        {
            var surface = Waterline(point,support);
            if (surface==null) return;
            float phase = spray.Range(0,2*Mathf.PI);
            const int sectors = 32;
            float radius = .65f+.32f*force;
            for (int i=0; i<sectors; i++)
            {
                float a = 2*Mathf.PI*i/sectors;
                var dir = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float alignment = normal==Vector3.zero ? 1 : Vector3.Dot(dir,normal);
                if (alignment<=0) continue;
                float surge = 1+.27f*Mathf.Sin(3*a+phase)+.17f*Mathf.Cos(7*a-phase)
                              +.09f*Mathf.Cos(11*a+phase);
                float amplitude = .069f*force*(.46f+.54f*alignment)*surge;
                surface.grid.Displace(point+dir*(radius+.32f*(surge-1)),dir,amplitude,.19f);
            }
            Active = true;
        }

        public void Drop(RaycastHit hit, float radius, float speed)
        {
            if (radius<.075f || speed<.5f) return;
            var surface = Waterline(hit.point,hit.collider);
            if (surface==null) return;
            surface.grid.Dent(hit.point,radius,speed);
            Active = true;
        }

        public void Push(Vector3 ground, Vector3 velocity, Collider support)
        {
            contact = ground;
            motion = velocity;
            ledge = ground.y>field.max.y+.06f ? support : null;
            Active = true;
        }

        // Push along the measured path in metres. Only this frame's
        // source knows the travel direction, never the existing wave.
        void Emit(Vector3 ground, Vector3 velocity, float dt)
        {
            float speed = velocity.magnitude;
            float run = Mathf.Clamp01(speed/3.6f);
            float rush = Mathf.InverseLerp(4,24,speed);
            Vector3 forward = velocity/speed;
            Vector3 right = Vector3.Cross(Vector3.up,forward);
            float travel = speed*dt;
            int steps = Mathf.Max(1,Mathf.CeilToInt(travel/Cell));
            float interval = travel/steps;
            float width = .151f+.034f*rush;
            float pressure = (.061f+.092f*run+.039f*rush)*interval/.52f;
            for (int j=0; j<steps; j++)
            {
                var at = ground-forward*((steps-j-.5f)*interval);
                var emitting = Waterline(at,ledge);
                if (emitting==null) return;
                distance += interval;
                nextFleck -= interval;
                for (int sign=-1; sign<=1; sign+=2)
                {
                    var side = right*sign;
                    float swell = Mathf.Sin(3.72f*distance+sign*1.83f);
                    float chop = Mathf.Sin(8.91f*distance+sign*3.76f);
                    float offset = .79f+.15f*rush+(.063f+.046f*rush)*swell+.036f*chop;
                    if (ledge)
                    {
                        var ray = new Ray(at+side*1.1f-Vector3.up*.052f,-side);
                        if (ledge.Raycast(ray,out var edge,1.42f)) offset = Mathf.Clamp(1.09f-edge.distance,.13f,offset);
                    }
                    var source = at+forward*(.17f+.052f*chop)+side*offset;
                    float pulse = 1+.31f*swell+.16f*chop+.11f*Mathf.Cos(14*distance+sign);
                    emitting.grid.Displace(source,side,pressure*pulse,width);

                    // The lighter, broken pressure wave from the trailing
                    // edge catches the inside of the spreading bow wave.
                    float wash = Mathf.Max(0,.53f-.52f*swell+.31f*chop);
                    if (wash>.08f && offset>.48f)
                    {
                        var aft = at-forward*(.48f+.22f*rush)+side*(offset*.72f);
                        var outward = (side-.32f*forward).normalized;
                        emitting.grid.Displace(aft,outward,pressure*.47f*wash,.143f);
                    }
                    if (nextFleck<=0 && spray.Range(0,1)<.78f)
                    {
                        var kick = side*spray.Range(.81f,2.2f)+forward*spray.Range(-.39f,.98f);
                        kick.y = spray.Range(.85f,2.13f)+.78f*rush;
                        spray.WakeBead(source+Vector3.up*.083f,kick,ground.y,spray.Range(.019f,.052f));
                    }
                }
                if (nextFleck<=0) nextFleck += spray.Range(.061f,.146f)*(1+.89f*rush);
            }
        }

        public void Advance(float dt)
        {
            if (!Active || dt<=0) return;
            while (remainder+dt>=Step)
            {
                float slice = Step-remainder;
                dt = Mathf.Max(0,dt-slice);
                if (motion!=Vector3.zero) Emit(contact-motion*dt,motion,slice);
                remainder = 0;
                Active = false;
                foreach (var surface in surfaces)
                {
                    if (!surface.grid.Active) continue;
                    Grid.Advance(ref surface.grid);
                    Active |= surface.grid.Active;
                }
            }
            if (motion!=Vector3.zero && dt>0)
            {
                Emit(contact,motion,dt);
                Active = true;
            }
            remainder += dt;
            motion = default;
            ledge = null;
        }

        public void Draw(float time)
        {
            if (!Active && !display.enabled) return;
            if (!buffer.vertices.IsCreated) buffer.Create();
            buffer.Clear();
            foreach (var surface in surfaces)
                if (surface.grid.Active) Grid.Append(ref surface.grid,ref buffer);
            mesh.Clear();
            display.enabled = buffer.faces.Length>0;
            if (!display.enabled) return;
            mesh.SetVertices(buffer.vertices.AsArray());
            mesh.SetNormals(buffer.normals.AsArray());
            mesh.SetUVs(0,buffer.uv.AsArray());
            mesh.SetIndices(buffer.faces.AsArray(),MeshTopology.Triangles,0);
            properties.SetFloat("_Clock",time);
            display.SetPropertyBlock(properties);
        }
    }
}
