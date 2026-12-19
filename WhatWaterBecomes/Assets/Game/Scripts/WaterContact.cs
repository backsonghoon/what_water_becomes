using UnityEngine;

namespace WhatWaterBecomes
{
    // The controller moves immediately. Water higher up the body keeps its
    // momentum, while the thin layer touching the floor lags behind the feet.
    internal sealed class WaterContact : System.IDisposable
    {
        readonly MeshRenderer pool;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly Transform left, right, tip;
        Vector3 velocity, current, offset, rate;
        float nextBurst, nextDrip, release, releasedSize, size, dash;
        Vector3 wallNormal;
        float turn, stride, wallAge = 1, energy;
        public Vector3 Current => current;

        // Cross section from the water under the ankles out to the rolled lip.
        // Z weights the little crests above the film.
        static readonly Vector3[] Profile = {
            new(.08f,.22f,0), new(.36f,.23f,.08f), new(.54f,.19f,.23f),
            new(.67f,.107f,.32f), new(.76f,.071f,.4f), new(.84f,.062f,.54f),
            new(.9f,.073f,.8f), new(.94f,.085f,1), new(.975f,.078f,.86f),
            new(1,.057f,.52f), new(.995f,.029f,.19f), new(.971f,.006f,0)
        };
        const int Sides = 128;
        readonly Vector3[] vertices = new Vector3[Sides*Profile.Length+1];
        readonly Vector3[] directions = new Vector3[Sides];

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
            public bool foot, raised;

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

        readonly SkinnedMeshRenderer skinMesh;
        readonly Joint[] joints = new Joint[13];
        int jointCount;
        bool posed, tracking, shedBead;
        float impactAge = 2, landingForce, variation;
        float ripplePhase;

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

        public void FollowPose(WaterPlayer player, WaterSplash spray, float t, float dt)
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
            var floor = player.Feet;
            bool visible = !skinMesh.forceRenderingOff;
            bool stepping = visible && tracking && dt>0 && player.Grounded && run>.43f &&
                            size>.98f && dash<.06f && !player.DashStep && impactAge>.23f;
            float strideSwing = Mathf.Sin(stride)*run;
            float vertical = Mathf.Clamp(player.VerticalSpeed/9f,-1,1);
            float heave = landingForce*Mathf.Sin(19*impactAge)*Mathf.Exp(-6*impactAge);
            float tide = t*4.3f+ripplePhase;
            var crest = .74f*offset-.21f*current +
                rightAxis*(.095f*Mathf.Sin(tide)+.061f*Mathf.Cos(t*6.9f)-.31f*turn+.105f*strideSwing)
              + Vector3.up*(.078f*Mathf.Cos(.89f*tide)+.073f*run-.26f*vertical-.38f*heave);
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
                             + Vector3.up*(.063f*raised*roll+.11f*Mathf.Max(0,vertical));
                    }
                    else
                    {
                        bias = .58f*offset-.14f*current + facing*(.105f*swing-.13f*j.side*turn)
                             + rightAxis*j.side*(.045f+.055f*roll+.105f*run+.17f*heave)
                             + Vector3.up*(.083f*roll-.18f*swing-.21f*vertical+.12f*j.side*turn-.17f*heave);
                    }
                }
                Vector3 previous = j.previous;
                j.Follow(bias,origin,dt,!tracking);
                if (!j.foot && j.bone!=left && j.bone!=right) continue;

                // Two thresholds keep a foot planted across small changes of
                // pose. The moving limb sets the timing, the launch sets the arc.
                float height = j.bone.position.y-floor.y;
                bool raisedNow = j.raised ? height>(j.foot ? .30f : .82f) : height>(j.foot ? .39f : .95f);
                if (stepping && raisedNow!=j.raised)
                {
                    var outwards = rightAxis*j.side;
                    if (j.foot)
                        spray.StepSplash(j.bone.position-.18f*current,outwards,facing,floor.y,run,raisedNow);
                    else if (!raisedNow)
                    {
                        var flick = Vector3.ClampMagnitude((j.target-origin-previous)/dt,3.4f);
                        var root = j.bone.position+.53f*offset-.42f*current-Vector3.up*.11f;
                        var throwSpeed = outwards*spray.Range(2.1f,4.3f)+.52f*flick
                                       - current*spray.Range(.67f,2.3f);
                        throwSpeed.y = spray.Range(1.35f,3.7f);
                        spray.Fling(root,.66f*velocity+Vector3.up*.56f,throwSpeed,floor.y,
                                    spray.Range(.096f,.164f)*run);
                    }
                }
                j.raised = raisedNow;
            }
            tracking = posed = true;
            if (visible && shedBead) Drip(spray,floor,t,run);
        }

        public WaterContact(MeshRenderer source, SkinnedMeshRenderer body)
        {
            skinMesh = body;
            if (body)
            {
                // RollIceBody has five weighted curl bones, a rigid end
                // marker, three links in each arm and one weighted foot.
                foreach (Transform bone in body.bones)
                {
                    if (!bone) continue;
                    int side = bone.name.Contains("Left") ? -1 : 1;
                    switch (bone.name)
                    {
                        case "HeadTip_01": AddJoint(bone,0,.09f,22); break;
                        case "HeadTip_02": AddJoint(bone,0,.26f,19); break;
                        case "HeadTip_03": AddJoint(bone,0,.48f,16); break;
                        case "HeadTip_04": AddJoint(bone,0,.73f,13.5f); break;
                        case "HeadTip_05": AddJoint(bone,0,1,11.5f); tip = bone; break;
                        case "mixamorigLeftArm": case "mixamorigRightArm":
                            AddJoint(bone,side,.22f,23); break;
                        case "mixamorigLeftForeArm": case "mixamorigRightForeArm":
                            AddJoint(bone,side,.58f,17); break;
                        case "mixamorigLeftHand": case "mixamorigRightHand":
                            AddJoint(bone,side,1,13);
                            if (side<0) left = bone; else right = bone;
                            break;
                        case "mixamorigLeftFoot": case "mixamorigRightFoot":
                            AddJoint(bone,side,1,19,true); break;
                    }
                }
            }
            var root = new GameObject("Water at feet") { layer = source.gameObject.layer };
            root.transform.SetParent(source.transform,false);
            pool = root.AddComponent<MeshRenderer>();
            pool.sharedMaterial = source.sharedMaterial;
            pool.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            properties.SetFloat("_Spray",2);
            mesh = new Mesh { name = "Rolling waterline", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var triangles = new int[3*Sides*(2*Profile.Length-1)];
            int n = 0;
            for (int j=0; j<Sides; j++)
            {
                float a = j*(2*Mathf.PI/Sides);
                directions[j] = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                int u = 1+j, v = 1+(j+1)%Sides;
                triangles[n++] = 0; triangles[n++] = v; triangles[n++] = u;
                for (int i=1; i<Profile.Length; i++,u+=Sides,v+=Sides)
                {
                    triangles[n++] = u; triangles[n++] = v; triangles[n++] = u+Sides;
                    triangles[n++] = u+Sides; triangles[n++] = v; triangles[n++] = v+Sides;
                }
            }
            mesh.vertices = vertices;
            mesh.triangles = triangles;
        }

        public void Dispose()
        {
            RestorePose();
            if (pool) Object.Destroy(pool.gameObject);
            if (mesh) Object.Destroy(mesh);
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

        public void Update(WaterPlayer player, WaterSplash spray, MaterialPropertyBlock skin,
                           float t, float dt, bool playable, float gather, bool jumping, bool launched)
        {
            shedBead = false;
            if (!player.isActiveAndEnabled)
            {
                pool.enabled = tracking = false;
                velocity = current = offset = rate = default;
                dash = turn = energy = 0;
                skin.SetVector("_LiquidMotion",Vector4.zero);
                skin.SetVector("_Balance",Vector4.zero);
                skin.SetVector("_Wall",Vector4.zero);
                skin.SetVector("_Current",Vector4.zero);
                skin.SetVector("_Slosh",Vector4.zero);
                return;
            }
            Vector3 ground = player.Feet;
            bool kickOff = player.DashStarted;
            dash = Mathf.MoveTowards(dash,player.DashStep ? 1 : 0,dt*(player.DashStep ? 18 : 8));
            wallAge += dt;
            if (player.WallHit.energy>0)
            {
                wallAge = 0;
                wallNormal = player.WallHit.normal;
                energy = player.WallHit.energy;
                nextBurst = t+.16f;
            }
            else if (kickOff) energy = 0;
            // Let spray follow the full path without throwing the skin or
            // shoulder droplets forward at the controller's peak dash speed.
            var motion = Vector3.ClampMagnitude(player.Velocity,5.5f);
            Vector3 impulse = velocity-motion;
            velocity = motion;
            impactAge += dt;
            if (dt>0 && playable && player.ImpactSpeed>2.1f)
            {
                impactAge = 0;
                landingForce = Mathf.Clamp(player.ImpactSpeed/9.25f,.28f,1.2f);
                variation = spray.Range(-1,1);
                var carried = Vector3.ClampMagnitude(player.Velocity,7);
                spray.Impact(ground,carried,player.transform.forward,landingForce);
                nextBurst = t+.11f;
                impulse += (carried*.38f+player.transform.right*variation)*landingForce;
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
            float lift = flight<0 ? 0 : Mathf.SmoothStep(0,1,flight/.11f)*(1-Mathf.SmoothStep(0,1,(flight-.11f)/.17f));
            // Compression on contact, then a delayed second pulse as
            // the shoulders and crown are drawn back out of the pool.
            float age = impactAge;
            float rebound = age<.215f ? 0 : landingForce*Mathf.Sin(20*(age-.215f))*Mathf.Exp(-6.1f*(age-.215f));
            float squash = landingForce*Mathf.Sin(19*age)*Mathf.Exp(-6*age);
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
            skin.SetVector("_Balance",new Vector4(turn,strideWeight*Mathf.Sin(stride),
                strideWeight*Mathf.Cos(2*stride),Mathf.Max(blink,press)));
            skin.SetVector("_Wall",new Vector4(wallNormal.x,wallNormal.z,press,recoil));

            float touch = player.Grounded ? gather : 0;
            player.DrawGround(t,dt,playable,touch,run);
            if (launched)
            {
                release = t-dt;
                // Keep the roots of the takeoff jets joined even when a
                // quick second jump starts before the feet have reformed.
                releasedSize = Mathf.Max(size,.72f);
                spray.Takeoff(player.TakeoffPoint,velocity,dt);
            }
            if (dt>0 && playable && touch>.5f)
            {
                float kick = impulse.magnitude;
                if (kickOff && player.WallHit.energy==0)
                {
                    spray.Slosh(ground-player.Velocity*dt,-facing,touch);
                    nextBurst = t+.105f;
                }
                else if (!player.DashStep && kick>1.35f && t>=nextBurst)
                {
                    spray.Slosh(ground,impulse/kick,touch*Mathf.Clamp01(kick/4.7f));
                    nextBurst = t+.105f;
                }
                // Only the water at the feet spreads until the shoulders reappear.
                float emerged = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.78f,1,touch));
                spray.Wake(ground,player.Velocity,touch*player.RunVelocity.magnitude,emerged*run,dt,player.DashStep);
                shedBead = t>=nextDrip && touch>.98f && !player.DashStep;
            }

            // The last of the film stays at the launch point, pulled into
            // the rising spray. It must not follow an airborne controller.
            size = touch;
            float crown = 0;
            if (flight>=0 && flight<1)
            {
                ground = player.TakeoffPoint;
                float elapsed = t-release;
                crown = Mathf.SmoothStep(0,1,elapsed/.108f)*(1-Mathf.SmoothStep(0,1,(elapsed-.13f)/.16f));
                size = releasedSize*(1-Mathf.SmoothStep(0,1,(elapsed-.14f)/.22f));
            }
            pool.enabled = size>.015f;
            if (pool.enabled) Film(ground,t,heave,run,crown,press);
        }

        void Drip(WaterSplash spray, Vector3 ground, float t, float run)
        {
            // Follow the animated extremities instead of a bounding box.
            // A small bead occasionally pinches away from the top curl.
            bool crown = spray.Range(0,1)<.28f;
            Transform joint = crown ? tip : spray.Range(0,1)<.5f ? left : right;
            nextDrip = t+spray.Range(.32f,.74f)*(1-.54f*run);
            if (!joint) return;
            Vector3 p = joint.position;
            Vector3 outwards = Vector3.ProjectOnPlane(p-ground,Vector3.up).normalized;
            p += crown ? offset-.23f*current : .49f*offset+.08f*outwards-.42f*current;
            var side = Vector3.Cross(outwards,Vector3.up);
            Vector3 speed = velocity*spray.Range(.2f,.65f) + side*spray.Range(-1.15f,1.15f)
                          + outwards*spray.Range(1.1f,2.85f);
            speed.y = crown ? spray.Range(1.22f,3.48f) : spray.Range(.18f,2.1f);
            if (run>.3f && spray.Range(0,1)<.72f)
                spray.Fling(p,velocity+Vector3.up*.62f,speed,ground.y,spray.Range(.078f,.137f));
            else
                spray.Drip(p,speed,ground.y,spray.Range(.043f,.086f));
        }

        void Film(Vector3 ground, float t, float heave, float run, float crown, float press)
        {
            pool.transform.SetPositionAndRotation(ground,Quaternion.identity);
            vertices[0] = Vector3.up*(.19f*size);
            Vector3 stepSide = pool.transform.parent.right*Mathf.Sin(stride);
            for (int j=0; j<Sides; j++)
            {
                Vector3 dir = directions[j];
                float a = j*(2*Mathf.PI/Sides);
                float roll = Mathf.Sin(3*a+2.7f*t+ripplePhase)+.62f*Mathf.Sin(5*a-3.9f*t);
                float edge = Mathf.Sin(9*a+4.6f*t+roll)+.5f*Mathf.Cos(16*a-5.7f*t);
                float forward = Vector3.Dot(dir,current);
                float tail = Mathf.Max(0,-forward);
                float surge = Mathf.Max(0,Vector3.Dot(dir,offset));
                float reach = 1.04f+.13f*roll+.078f*edge+.16f*heave+surge
                            + tail*tail*(.83f+.23f*edge)-.135f*forward;
                float wall = Vector3.Dot(wallNormal,dir);
                reach += press*(.88f*(1-wall*wall)+.21f*wall);
                float lobes = Mathf.Max(0,.54f*roll+.59f*edge);
                float heel = Mathf.Max(0,Vector3.Dot(dir,stepSide));
                float wash = heel*heel*run*(1-dash);
                reach += .31f*wash+.17f*heave;
                float height = .044f+.16f*wash+.17f*surge+.075f*lobes*lobes
                             + .10f*Mathf.Max(0,forward)+.08f*(run+heave)*lobes;
                // The opening rim stretches out under the jets and breaks
                // into uneven points before the remaining film drains.
                reach += crown*(.31f+.10f*edge);
                height += crown*(.08f+.15f*lobes*lobes);
                for (int k=0; k<Profile.Length; k++)
                {
                    var section = Profile[k];
                    float r = section.x;
                    float y = section.y+height*section.z;
                    float distance = r*(1+(reach-1)*r);
                    vertices[1+k*Sides+j] = (dir*distance+Vector3.up*y)*size;
                }
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            properties.SetFloat("_Clock",t);
            pool.SetPropertyBlock(properties);
        }
    }
}
