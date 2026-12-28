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
            public bool Arm => side!=0 && !foot;
            public Quaternion restRotation, targetRotation, spread, swept, level;
            public Vector3 restScale, axis;
            public float reach;

            // Map the centre of this cross section in the bind pose to
            // the arm curve. The last point is the end of the mitten,
            // not the wrist joint inside it.
            public void BindArm(Matrix4x4 bind, float u, float x)
            {
                reach = u;
                axis = bind.MultiplyPoint3x4(new Vector3(side*x,-.094f,.454f));
                level = Quaternion.Euler(-90,0,0)*bind.inverse.rotation;
                spread = Quaternion.Euler(-90,-31*u,0)*bind.inverse.rotation;
                swept = Quaternion.Euler(-90,side*(44+29*u),0)*bind.inverse.rotation;
            }

            public void Sweep(Vector3 origin, Quaternion heading, float weight, float phase)
            {
                // The elbows open first. The wrists ride the same surge a
                // little later and higher, on opposite sides of the back.
                float wave = Mathf.Sin(phase-1.34f*reach+.42f*side);
                float flare = .99f+reach*(.58f-.16f*reach+.07f*wave);
                float height = 1.08f+reach*(.34f*reach-.11f+.15f*wave);
                float trail = .15f+reach*(.8f+.14f*reach+.09f*wave);
                var point = origin+heading*new Vector3(side*flare,height,-trail);
                targetRotation = Quaternion.Slerp(targetRotation,heading*swept,weight);
                bone.rotation = targetRotation;
                bone.position = Vector3.Lerp(bone.position,point-bone.TransformVector(axis),weight);
            }

            public void Float(in ArmStroke stroke, Quaternion heading, float weight)
            {
                var point = stroke.Point(heading,side,reach,out float wave,out float pull);
                var tilt = Quaternion.AngleAxis(side*(23*wave+10*stroke.lift),Vector3.forward);
                if (reach==1) bone.localScale = restScale*(1-weight*(.09f+.1f*pull));
                targetRotation = Quaternion.Slerp(targetRotation,heading*tilt*level,weight);
                bone.rotation = targetRotation;
                bone.position = Vector3.Lerp(bone.position,point-bone.TransformVector(axis),weight);
            }

            public void Extend(in WaterSpin spin, Quaternion heading)
            {
                // Parent scales propagate through the chain. Keep the arm
                // and forearm full, narrowing only the rounded hand.
                if (reach==1) bone.localScale = restScale*(1-.2f*spin.Amount);
                bone.rotation = Quaternion.Slerp(targetRotation,heading*spread,spin.Amount);
                var point = spin.Arm(side,reach)-bone.TransformVector(axis);
                bone.position = Vector3.Lerp(bone.position,point,spin.Amount);
            }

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
        readonly Transform head, chest;
        readonly Material[] originalMaterials;
        readonly Material faceMaterial;
        readonly Joint[] joints = new Joint[13];
        int jointCount;
        bool posed, tracking, extended;
        Quaternion chestRest;
        float brace, wrist, jetPhase, kick;
        float variation;
        ArmStroke left, right;
        float armWeight;
        float ripplePhase, laggedStretch, followThrough;

        void AddJoint(Transform bone, int side, float gain, float frequency, bool foot=false,
                      Matrix4x4 bind=default, float reach=0, float section=0)
        {
            if (jointCount==joints.Length) return;
            ref var joint = ref joints[jointCount++];
            joint = new Joint {
                bone=bone, side=side, gain=gain, foot=foot,
                frequency=frequency, damping=frequency*.49f+1.25f
            };
            if (joint.Arm) joint.BindArm(bind,reach,section);
        }

        public void RestorePose()
        {
            if (!posed) return;
            if (brace>0 && chest) chest.localRotation = chestRest;
            for (int i=0; i<jointCount; i++)
            {
                ref var joint = ref joints[i];
                if (!joint.bone) continue;
                joint.bone.localPosition = joint.rest;
                if (!extended || !joint.Arm) continue;
                joint.bone.localRotation = joint.restRotation;
                joint.bone.localScale = joint.restScale;
            }
            posed = false;
        }

        // Only the visible rig braces. Hand the pose back to the spinning
        // arms, floating hands and dash as they take over.
        public void Brace(MaterialPropertyBlock skin, float load, float t, float dt)
        {
            if (load==0 && brace==0 && wrist==0) return;
            brace = load;
            wrist = Mathf.Lerp(wrist,load,1-Mathf.Exp(-19*dt));
            if (load==0 && wrist<.001f) wrist = 0;
            jetPhase = 13.6f*t+.79f*Mathf.Sin(4.4f*t);
            kick = .73f*Mathf.Sin(jetPhase)+.27f*Mathf.Sin(21.3f*t);
            skin.SetVector("_JetLoad",brace>0 ? new Vector4(brace,jetPhase,kick,0) : Vector4.zero);
        }

        // Sample the same travelling bend for the skinned joints and for
        // releases between frames. The wrist trails the shoulder.
        struct ArmStroke
        {
            public Vector3 center;
            const float WristLag = 1.08f;
            public float width, phase, lift, floor;
            Vector3 tip;
            float nextFlick;

            public Vector3 Point(Quaternion heading, int side, float reach, out float wave, out float pull)
            {
                float angle = phase-WristLag*reach;
                wave = Mathf.Sin(angle);
                pull = Mathf.Cos(angle);
                // Shorten the stroke beyond the shoulder without changing
                // the wrist's phase or the moment its spray separates.
                float extension = .70f*reach;
                float span = width+extension*(.74f+.105f*pull+.056f*wave);
                float height = -.095f+.055f*wave+extension*(lift+.38f*wave);
                var point = center+heading*new Vector3(side*span,height,-.15f*reach*extension);
                // Spread along the impact sheet instead of crossing the floor.
                point.y = Mathf.Max(point.y,floor+.26f);
                return point;
            }

            public void Advance(int side, float beat, WaterPlayer player, WaterSplash spray, float dt, bool emit)
            {
                float previous = phase;
                phase = beat+.32f*side;
                var last = tip;
                tip = Point(player.transform.rotation,side,1,out _,out _);
                // Peel away as the raised hand begins to slow, so the
                // leading bead clears the wrist even on the first stroke.
                if (player.JumpStarted || phase<previous)
                    nextFlick = WristLag+spray.Range(.56f,1.17f);
                if (phase<nextFlick || dt<=0) return;
                if (emit && previous<nextFlick)
                {
                    float u = (nextFlick-previous)/(phase-previous);
                    spray.Flick(Vector3.Lerp(last,tip,u),player.transform.right*side,player,dt*(1-u));
                }
                nextFlick += 2*Mathf.PI+spray.Range(-.19f,.19f);
            }
        }

        // Follow the planted skin on release and the moving drop in flight.
        // A buffered jump can start before the previous stroke has settled.
        public void FloatArms(WaterPlayer player, WaterSplash spray, MaterialPropertyBlock skin,
                              Vector3 center, float gather, float available, float dt)
        {
            float flight = player.JumpProgress;
            float recovery = Mathf.Max(0,player.LandingAge)*bounce.Tempo;
            float open = flight<1 ? Mathf.Max(armWeight,Mathf.SmoothStep(0,1,flight/.14f))
                                  : 1-Mathf.SmoothStep(0,1,(recovery-.035f)/.19f);
            armWeight = open*available;
            skin.SetFloat("_JumpArms",armWeight);
            if (flight<0 || (armWeight==0 && flight>=1)) return;

            var shape = skin.GetVector("_Shape");
            center.y += gather*(shape.w+(1-shape.z)*(1.29f*shape.x-.17f));
            left.center = right.center = center;
            left.floor = right.floor = flight<1 ? Mathf.Min(player.TakeoffPoint.y,player.SoleY) : player.Feet.y;
            left.width = right.width = .98f/Mathf.Sqrt(1+shape.x);
            left.lift = right.lift = -.16f*skin.GetVector("_LiquidMotion").z+.28f*followThrough;
            float beat = 6*Mathf.PI*flight-2.23f+20*recovery;
            bool emit = flight<1 && armWeight>.94f && !player.DashStep;
            left.Advance(-1,beat,player,spray,dt,emit);
            right.Advance(1,beat,player,spray,dt,emit);
        }

        public void FollowPose(WaterPlayer player, float t, float dt, in WaterSpin spin)
        {
            if (!skinMesh || !skinMesh.enabled || !skinMesh.gameObject.activeInHierarchy)
            {
                tracking = false;
                return;
            }

            // The inset is weighted to both Spine2 and Head. Pitch their
            // common parent so the chin stays round as the head tips back.
            var rightAxis = player.transform.right;
            if (brace>0 && chest)
            {
                chestRest = chest.localRotation;
                chest.rotation = Quaternion.AngleAxis(-brace*(21+3.5f*kick),rightAxis)*chest.rotation;
            }
            // Read every target before writing its parents. This also works
            // when some tracks are static or an animation is cross-fading.
            extended = spin.Amount>0 || brace>0 || wrist>0 || armWeight>0;
            for (int i=0; i<jointCount; i++)
            {
                ref var j = ref joints[i];
                j.rest = j.bone.localPosition;
                j.target = j.bone.position;
                if (!extended || !j.Arm) continue;
                j.restRotation = j.bone.localRotation;
                j.restScale = j.bone.localScale;
                j.targetRotation = j.bone.rotation;
            }
            var origin = player.transform.position;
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
            crest += brace*(Vector3.up*(.205f+.14f*kick)-facing*(.32f+.11f*kick));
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
                if (!extended || !j.Arm) continue;
                float sweep = Mathf.Lerp(brace,wrist,j.reach);
                if (sweep>0) j.Sweep(origin,player.transform.rotation,sweep,jetPhase);
                if (armWeight>0) j.Float(j.side<0 ? left : right,player.transform.rotation,armWeight);
                if (spin.Amount>0) j.Extend(spin,player.transform.rotation);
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
                var bones = body.bones;
                var bind = body.sharedMesh.bindposes;
                for (int i=0; i<bones.Length; i++)
                {
                    var bone = bones[i];
                    if (!bone) continue;
                    int side = bone.name.Contains("Left") ? -1 : 1;
                    switch (bone.name)
                    {
                        case "mixamorigSpine2": chest = bone; break;
                        case "mixamorigHead": head = bone; break;
                        case "HeadTip_01": AddJoint(bone,0,.09f,22); break;
                        case "HeadTip_02": AddJoint(bone,0,.26f,19); break;
                        case "HeadTip_03": AddJoint(bone,0,.48f,16); break;
                        case "HeadTip_04": AddJoint(bone,0,.73f,13.5f); break;
                        case "HeadTip_05": AddJoint(bone,0,1,11.5f); break;
                        case "mixamorigLeftArm": case "mixamorigRightArm":
                            AddJoint(bone,side,.22f,23,false,bind[i],0,.44f); break;
                        case "mixamorigLeftForeArm": case "mixamorigRightForeArm":
                            AddJoint(bone,side,.58f,17,false,bind[i],.32f,.51f); break;
                        case "mixamorigLeftHand": case "mixamorigRightHand":
                            AddJoint(bone,side,1,13,false,bind[i],1,.68f); break;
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
        Vector4 Shape(WaterPlayer player, float flight, float dt, in WaterSpin spin)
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
            float dashExit = player.DashExit;
            float phase = active ? player.DashProgress : 1;
            float brace = LiquidSurface.Pulse(0,.087f,.208f,phase);
            float drive = Mathf.SmoothStep(0,1,(phase-.086f)/.18f)
                        * (1-Mathf.SmoothStep(0,1,(phase-.57f)/.253f));
            float stop = active ? Mathf.SmoothStep(0,1,(phase-.721f)/.245f)
                                : 1-Mathf.SmoothStep(0,1,dashExit/.086f);
            // The tail catches the nose, then the water pools low and
            // springs up again with two successively smaller oscillations.
            float release = LiquidSurface.Pulse(.018f,.099f,.188f,dashExit)
                         - .46f*LiquidSurface.Pulse(.152f,.211f,.287f,dashExit)
                         + .15f*LiquidSurface.Pulse(.261f,.313f,WaterPlayer.DashSettleTime,dashExit);
            float collision = energy*(1-Mathf.SmoothStep(0,1,wallAge/.21f));
            float along = -.16f*brace+.48f*drive-.315f*stop*(1-collision)+.124f*release;
            float stroke = -.355f*brace-.37f*drive+(.415f-.052f*collision)*stop-.275f*release;
            // Let the tail catch up before the falling drop stretches out
            // again. Yield to the landing cushion as the floor approaches.
            float hold = .064f*lift*(1-Mathf.SmoothStep(0,1,(flight-.8f)/.2f));
            float takeover = active ? Mathf.SmoothStep(0,1,phase/.171f)
                                    : 1-Mathf.SmoothStep(0,1,(dashExit-hold)/.15f);
            stretch = Mathf.Clamp(stretch*(1-takeover)+stroke,-.562f,.62f);
            // A new launch or impact absorbs the remaining spin recoil.
            stretch *= 1-.43f*spin.Amount;
            stretch += spin.Rebound*(1-Mathf.Clamp01(1.8f*Mathf.Abs(stretch)+takeover));
            along *= 1-.62f*spin.Amount;
            laggedStretch = Mathf.Lerp(laggedStretch,stretch,1-Mathf.Exp(-19*dt));
            followThrough = laggedStretch-stretch;
            return new Vector4(stretch,along,lift,pin*(1-takeover));
        }

        public void Update(WaterPlayer player, WaterSplash spray, MaterialPropertyBlock skin,
                           float t, float dt, bool playable, bool jumping, bool launched, in WaterSpin spin)
        {
            bounce.Advance(player,playable,launched,dt);
            if (!player.isActiveAndEnabled)
            {
                tracking = false;
                velocity = current = offset = rate = default;
                dash = turn = energy = laggedStretch = followThrough = 0;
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
                spray.Wake.Impulse(ground,bounce.Impact);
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
            var shape = Shape(player,flight,dt,spin);
            skin.SetVector("_Shape",shape);
            // In flight the visible torso is the free drop. Hand it the
            // same strain as the rig without changing its ballistic spring.
            if (flight>=0 && flight<1 && player.DashExit<WaterPlayer.DashSettleTime) bounce.Stretch = shape.x;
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
            if (jumping || player.DashStep || spin.Turning || !player.Grounded) blink = 0;
            else blink *= 1-Mathf.SmoothStep(0,1,run*4);
            skin.SetVector("_Balance",new Vector4(turn,strideWeight*Mathf.Sin(stride),
                strideWeight*Mathf.Cos(2*stride),blink));
            skin.SetVector("_Wall",new Vector4(wallNormal.x,wallNormal.z,press,recoil));

            player.DrawGround(dt,playable);
            if (dt>0 && launched)
            {
                spray.Takeoff(player.TakeoffPoint,player.TakeoffSupport,velocity,player.transform.forward,dt);
                spray.Wake.Impulse(player.TakeoffPoint,.62f);
            }
            // A landing already displaces the surface at its point of contact.
            // Never project the airborne part of that step across the ground.
            if (dt>0 && player.MovingOnGround && player.ImpactSpeed==0)
                spray.Wake.Push(ground,player.Velocity,player.DashStep);
        }
    }

    // Only visit the rectangle still in motion on each level.
    internal sealed class WaterWake
    {
        const float Cell = WaterTerrain.Cell, Step = 1f/90;
        const float Gravity = 9.81f, Depth = .27f;
        const float Courant2 = Gravity*Depth*Step*Step/(Cell*Cell);
        static readonly float Speed = Mathf.Sqrt(Gravity*Depth);
        static readonly float Loss = Mathf.Exp(-1.39f*Step);
        static readonly float FoamLoss = Mathf.Exp(-2.28f*Step);

        sealed class Surface
        {
            public Grid grid;
            public Surface(WaterTerrain terrain, bool raised, Bounds field) =>
                grid = new Grid(terrain,raised,field);
        }

        [BurstCompile]
        struct Grid
        {
            // Addresses wrap, world positions do not. Leave a dry guard
            // band so a far edge can never feed the opposite side.
            readonly int pitch, mask;
            NativeArray<int> indices;
            readonly WaterTerrain terrain;
            readonly byte layer;
            bool Raised => layer!=0;
            NativeArray<float> now, past, foam;
            NativeArray<Row> rows;

            // A long stroke can leave widely separated patches in one grid.
            // Track inclusive starts and exclusive ends in world coordinates.
            struct Span
            {
                public int first, end;
                public bool Empty => first>=end;

                public void Include(int x)
                {
                    if (Empty) { first = x; end = x+1; }
                    else { first = Mathf.Min(first,x); end = Mathf.Max(end,x+1); }
                }

                public void Merge(Span other)
                {
                    if (other.Empty) return;
                    if (Empty) this = other;
                    else { first = Mathf.Min(first,other.first); end = Mathf.Max(end,other.end); }
                }
            }

            struct Row
            {
                public Span active, visible;
            }

            int left, right, bottom, top, minX, maxX, minZ, maxZ;
            public bool Active => left<=right;

            public Grid(WaterTerrain terrain, bool raised, Bounds bounds)
            {
                this = default;
                this.terrain = terrain;
                layer = (byte)(raised ? 1 : 0);
                pitch = 256;
                mask = pitch-1;
                rows = new NativeArray<Row>(pitch,Allocator.Persistent);
                indices = new NativeArray<int>(2*(pitch+2),Allocator.Persistent);
                now = new NativeArray<float>(pitch*pitch,Allocator.Persistent);
                past = new NativeArray<float>(now.Length,Allocator.Persistent);
                foam = new NativeArray<float>(now.Length,Allocator.Persistent);
                minX = Mathf.CeilToInt(bounds.min.x/Cell);
                maxX = Mathf.FloorToInt(bounds.max.x/Cell);
                minZ = Mathf.CeilToInt(bounds.min.z/Cell);
                maxZ = Mathf.FloorToInt(bounds.max.z/Cell);
                left = 1;
            }

            public void Dispose()
            {
                rows.Dispose();
                indices.Dispose();
                now.Dispose();
                past.Dispose();
                foam.Dispose();
            }

            int At(int x, int z) => (z&mask)*pitch+(x&mask);

            public bool Fits(bool platform, int x, int z)
            {
                if (Raised!=platform) return false;
                return !Active || (x>right-pitch+22 && x<left+pitch-22 &&
                                   z>top-pitch+22 && z<bottom+pitch-22);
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
            public void Displace(Vector3 p, Vector3 side, float amplitude, float width) =>
                AddRidge(ref this,p,side,amplitude,width);

            [BurstCompile]
            static void AddRidge(ref Grid grid, in Vector3 p, in Vector3 side, float amplitude, float width) =>
                grid.Ridge(p,side,amplitude,width);

            void Ridge(Vector3 p, Vector3 side, float amplitude, float width)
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
                        Inject(x,z,p.y,push*(1-q*q),push*(Speed*inv)*q*(3-q*q),push);
                    }
                }
            }

            // A heavy returning drop leaves a small hollow with a raised rim.
            // Its outward ripple is part of the same surface, even after a turn.
            public void Dent(Vector3 p, float radius, float speed) => AddDent(ref this,p,radius,speed);

            [BurstCompile]
            static void AddDent(ref Grid grid, in Vector3 p, float radius, float speed) =>
                grid.Depress(p,radius,speed);

            void Depress(Vector3 p, float radius, float speed)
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
                        Inject(x,z,p.y,h,h*5,push);
                    }
            }

            void Inject(int x, int z, float y, float h, float speed, float air)
            {
                if (terrain.Weight(x,z,Raised)==WaterTerrain.Solid) return;
                if (Raised && Mathf.Abs(terrain.Height(x,z)-y)>.68f) return;
                int i = At(x,z);
                now[i] += h;
                past[i] += (h-speed*Step)/Loss;
                foam[i] = Mathf.Min(1,foam[i]+air*3.28f);
                Include(x,z);
                // A contact can arrive between substeps. Let the draw pass
                // test the changed cell even if the next step has not run yet.
                var row = rows[z&mask];
                row.active.Include(x);
                row.visible.Include(x);
                rows[z&mask] = row;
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
                // A nine-point stencil can reach only the neighbouring rows
                // and one cell past their ends. Keep the old south span while
                // replacing this row, just as the height buffers swap below.
                Span previous = rows[(z0-1)&mask].active;
                for (int z=z0; z<=z1; z++)
                {
                    int row = (z&mask)*pitch, north = ((z+1)&mask)*pitch, south = ((z-1)&mask)*pitch;
                    var range = previous;
                    previous = rows[z&mask].active;
                    range.Merge(previous);
                    range.Merge(rows[(z+1)&mask].active);
                    if (range.Empty) continue;
                    Row nextRow = default;
                    int first = Mathf.Max(x0,range.first-1);
                    int last = Mathf.Min(x1,range.end);
                    for (int x=first; x<=last; x++)
                    {
                        int col = x&mask, i = row+col;
                        float h = now[i];
                        // Diagonal neighbours reduce grid-aligned ripples on turns.
                        int west = (x-1)&mask, east = (x+1)&mask;
                        float axial = now[row+west]+now[row+east]+now[north+col]+now[south+col];
                        float diagonal = now[north+west]+now[north+east]+now[south+west]+now[south+east];
                        // Zero normal flux at a wall. Instead of sampling
                        // across the wall, mirror this cell at the boundary.
                        int mirror = terrain.Weight(x,z,Raised);
                        if (mirror==WaterTerrain.Solid) continue;
                        float lap = (4*axial+diagonal-(20-mirror)*h)*(1f/6);
                        float next = Loss*(2*h-Loss*past[i]+Courant2*lap);
                        float bubbles = Mathf.Max(foam[i]*FoamLoss,Mathf.Clamp01(-lap*3.3f-.031f));
                        if (Mathf.Abs(next)+Mathf.Abs(h)<.00013f && bubbles<.001f)
                        {
                            past[i] = foam[i] = 0;
                            if (h!=0) nextRow.active.Include(x);
                            continue;
                        }
                        past[i] = next;
                        foam[i] = bubbles;
                        nextRow.active.Include(x);
                        if (Visible(next,bubbles)) nextRow.visible.Include(x);
                    }
                    rows[z&mask] = nextRow;
                    if (nextRow.active.Empty) continue;
                    Include(nextRow.active.first,z);
                    Include(nextRow.active.end-1,z);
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
                float level = terrain.floor;
                if (Raised)
                {
                    level = terrain.Height(x,z);
                    sx += Mathf.Clamp((terrain.Height(x+1,z)-terrain.Height(x-1,z))*(.5f/Cell),-1,1);
                    sz += Mathf.Clamp((terrain.Height(x,z+1)-terrain.Height(x,z-1))*(.5f/Cell),-1,1);
                }
                float y = level+.013f+Mathf.Max(0,h);
                int n = wake.vertices.Length;
                wake.vertices.Add(new Vector3(x*Cell,y,z*Cell));
                wake.normals.Add(new Vector3(-sx,1,-sz).normalized);
                wake.uv.Add(new Vector2(h,foam[i]));
                indices[slot] = n+1;
                return n;
            }

            static bool Visible(float h, float bubbles) => Mathf.Abs(h)+.04f*bubbles>.00115f;
            bool Visible(int i) => Visible(now[i],foam[i]);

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
                    var span = rows[z&mask].visible;
                    span.Merge(rows[(z+1)&mask].visible);
                    bool prev = false;
                    for (int x=span.first-1; !span.Empty && x<span.end; x++)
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
                            wake.faces.Add(new Quad(a,b,c,d));
                        }
                        prev = wet;
                    }
                    low = high;
                    high = stride-low;
                }
            }
        }

        readonly List<Surface> surfaces = new List<Surface>(4);
        // Append one complete quad per visible cell. Reinterpret the six
        // contiguous 32-bit indices when uploading, without a second copy.
        readonly struct Quad
        {
            readonly int a, c, b, b2, c2, d;
            public Quad(int a, int b, int c, int d)
            {
                this.a = a;
                this.b = b2 = b;
                this.c = c2 = c;
                this.d = d;
            }
        }

        struct Buffer
        {
            public NativeList<Vector3> vertices, normals;
            public NativeList<Vector2> uv;
            public NativeList<Quad> faces;

            public void Create()
            {
                vertices = new NativeList<Vector3>(16384,Allocator.Persistent);
                normals = new NativeList<Vector3>(16384,Allocator.Persistent);
                uv = new NativeList<Vector2>(16384,Allocator.Persistent);
                faces = new NativeList<Quad>(16384,Allocator.Persistent);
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
        public readonly WaterTerrain Terrain;
        Vector3 contact, motion;
        int flecks;
        public bool Active { get; private set; }

        public WaterWake(WaterSplash owner, Material water, Bounds field)
        {
            spray = owner;
            this.field = field;
            Terrain = new WaterTerrain(field);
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
            Terrain.Dispose();
            if (buffer.vertices.IsCreated) buffer.Dispose();
            if (mesh) Object.Destroy(mesh);
        }

        Surface Waterline(Vector3 p)
        {
            int x = Mathf.RoundToInt(p.x/Cell), z = Mathf.RoundToInt(p.z/Cell);
            bool raised = p.y>field.max.y+WaterTerrain.LevelTolerance;
            Surface free = null;
            foreach (var surface in surfaces)
            {
                if (!surface.grid.Fits(raised,x,z)) continue;
                if (surface.grid.Active) return surface;
                free = surface;
            }
            if (free==null)
            {
                free = new Surface(Terrain,raised,field);
                surfaces.Add(free);
            }
            return free;
        }

        // A full annulus for takeoff or landing, only the outward half
        // at a wall. These impulses interfere with the existing wake.
        public void Impulse(Vector3 point, float force, Vector3 normal=default)
        {
            var surface = Waterline(point);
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
            var surface = Waterline(hit.point);
            surface.grid.Dent(hit.point,radius,speed);
            Active = true;
        }

        public void Push(Vector3 ground, Vector3 velocity, bool dashing)
        {
            flecks = dashing ? WaterSplash.DashDensity : 1;
            contact = ground;
            motion = velocity;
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
            bool raised = ground.y>field.max.y+WaterTerrain.LevelTolerance;
            for (int j=0; j<steps; j++)
            {
                var at = ground-forward*((steps-j-.5f)*interval);
                if (raised)
                {
                    // At a lip a rounded contact can lie just outside a
                    // grid cell. Keep the wake on the supporting level.
                    float level = Terrain.Height(at);
                    if (Mathf.Abs(level-ground.y)<=(at-contact).magnitude+WaterTerrain.Riser)
                        at.y = level;
                }
                var emitting = Waterline(at);
                distance += interval;
                nextFleck -= interval;
                for (int sign=-1; sign<=1; sign+=2)
                {
                    var side = right*sign;
                    float swell = Mathf.Sin(3.72f*distance+sign*1.83f);
                    float chop = Mathf.Sin(8.91f*distance+sign*3.76f);
                    float offset = .79f+.15f*rush+(.063f+.046f*rush)*swell+.036f*chop;
                    if (raised) offset = Terrain.Spread(at,side,offset);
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
                        if (raised)
                        {
                            float y = Terrain.Height(source);
                            if (Mathf.Abs(y-at.y)<.58f) source.y = y;
                        }
                        for (int k=0; k<flecks; k++)
                        {
                            var kick = side*spray.Range(.81f,2.2f)+forward*spray.Range(-.39f,.98f);
                            kick.y = spray.Range(.85f,2.13f)+.78f*rush;
                            spray.WakeBead(source+Vector3.up*.083f,kick,source.y,spray.Range(.019f,.052f),source-at);
                        }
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
            mesh.SetIndices(buffer.faces.AsArray().Reinterpret<int>(6*sizeof(int)),MeshTopology.Triangles,0);
            properties.SetFloat("_Clock",time);
            display.SetPropertyBlock(properties);
        }
    }
}
