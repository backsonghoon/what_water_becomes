using UnityEngine;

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
            public Vector3 rest, target, previous, lag, speed, sole;
            public float gain, frequency, damping;
            public int side;
            public bool foot, immersed;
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

            public void Follow(Vector3 bias, Vector3 origin, Vector3 up, float dt, bool reset)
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
                if (foot) shift += up*Mathf.Max(0,SoleOffset-Vector3.Dot(sample+shift,up));
                bone.position = target+shift;
            }
        }

        readonly WaterBounce bounce;
        readonly SkinnedMeshRenderer skinMesh;
        readonly Transform head, spine, middle, chest;
        readonly Material[] originalMaterials;
        readonly Material faceMaterial;
        readonly Joint[] joints = new Joint[13];
        int jointCount;
        bool posed, tracking, extended, drooping;
        Vector3 spineRest, middleRest, chestPosition;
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
            if (drooping)
            {
                if (spine) spine.localPosition = spineRest;
                if (middle) middle.localPosition = middleRest;
                if (chest) chest.localPosition = chestPosition;
            }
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

        const float SoleOffset = .146f;

        public void FollowPose(WaterPlayer player, float t, float dt, in WaterSpin spin, WaterWake wake)
        {
            if (!skinMesh || !skinMesh.enabled || !skinMesh.gameObject.activeInHierarchy)
            {
                tracking = false;
                return;
            }

            // Project gravity onto the smoothed surface. Its length is the
            // sine of the incline; leave the hips and planted feet in place.
            var up = player.PoseUp;
            float weight = (1-dash)*(1-armWeight)*(1-spin.Amount)*(1-brace);
            var downhill = Vector3.ProjectOnPlane(Vector3.down,up)*weight;
            drooping = downhill.sqrMagnitude>1e-6f && spine && middle && chest;
            if (drooping)
            {
                spineRest = spine.localPosition;
                middleRest = middle.localPosition;
                chestPosition = chest.localPosition;
                // The three successive shifts add up to 18 cm at the chest.
                spine.position += .03f*downhill;
                middle.position += .06f*downhill;
                chest.position += .09f*downhill;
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
            var origin = player.PoseOrigin;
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
            crest += .06f*downhill;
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
                        float raised = Mathf.SmoothStep(0,1,(Vector3.Dot(j.target-origin,up)-.17f)/.23f);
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
                j.Follow(bias,origin,up,dt,!tracking);
                if (j.foot)
                {
                    // The ankle joint is above the sole. Hysteresis avoids a
                    // second strike as the animated leg rocks on a planted foot.
                    var foot = j.bone.position-up*SoleOffset;
                    j.sole = foot;
                    bool wet = wake.Submerged(foot,j.immersed);
                    if (wet && !j.immersed && tracking && player.MovingOnGround && dt>0 &&
                        !player.DashStep && !player.LandedHard)
                    {
                        var strideVelocity = player.RunVelocity;
                        wake.StepIn(foot,strideVelocity,j.side);
                        player.SplashSound(player.wade,strideVelocity.magnitude*(j.side<0 ? .29f : .23f));
                    }
                    j.immersed = wet;
                }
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
                        case "mixamorigSpine": spine = bone; break;
                        case "mixamorigSpine1": middle = bone; break;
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

        // At the shoreline the capsule can be dry while one ankle is wet.
        // Use the last animated sole on takeoff. During the landing tuck,
        // project each foot's horizontal stance onto the contact plane.
        Vector3 SplashPoint(WaterWake wake, Vector3 ground, bool takeoff)
        {
            if (wake.InPool(ground)) return ground;
            bool planted = takeoff && tracking;
            for (int i=0; i<jointCount; i++)
            {
                ref var j = ref joints[i];
                if (!j.foot) continue;
                var foot = planted ? j.sole : ground+Vector3.ProjectOnPlane(j.previous,Vector3.up);
                if ((foot-ground).sqrMagnitude>=1 || !wake.WaterLevel(foot,out float level)) continue;
                // Only an animated sole needs the usual contact tolerance.
                if (planted || foot.y<=level) return foot;
            }
            return ground;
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
            if (dt>0 && playable && player.LandedHard) ground = SplashPoint(spray.Wake,ground,false);
            bool kickOff = player.DashStarted;
            if (dt>0 && playable && spray.Wake.InPool(ground))
            {
                if (player.LandedHard) player.SplashSound(player.land,Mathf.Clamp(player.ImpactSpeed*.058f,.23f,.82f));
                else if (kickOff && player.Grounded) player.SplashSound(player.rush,.46f);
                else if (player.WallHit.energy>0) player.SplashSound(player.land,.48f*player.WallHit.energy);
            }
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
                spray.Impact(ground,carried,player.transform.forward,bounce,player.ImpactAge,t);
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
                var foot = SplashPoint(spray.Wake,player.TakeoffPoint,true);
                if (spray.Wake.InPool(foot)) player.SplashSound(player.rush,.33f);
                spray.Takeoff(foot,velocity,player.LaunchSpeed,dt);
            }
            // A landing already displaces the surface at its point of contact.
            // Never project the airborne part of that step across the ground.
            if (dt>0 && player.MovingOnGround && player.ImpactSpeed==0 && playable)
                spray.Wake.Push(ground,player.Velocity,player.DashStep,dt);
        }
    }
}
