using UnityEngine;

namespace WhatWaterBecomes
{
    // The pose carries momentum. The wake follows actual contact and travel.
    internal sealed class WaterContact : System.IDisposable
    {
        readonly MeshRenderer wake;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        Vector3 velocity, current, offset, rate, wallNormal;
        float dash, turn, stride, wallAge = 1, energy;
        public Vector3 Current => current;

        // Two separate strips. No faces bridge the space between the feet.
        // The long inboard slope rolls into a short, steep outside lip.
        static readonly float[] Height = { 0,.09f,.28f,.35f,.19f,.12f,.23f,.57f,.90f,1,.71f,.23f,0 };
        const int Rows = 33, LipColumn = 9;
        readonly Vector3[] vertices = new Vector3[2*Rows*Height.Length];
        float wakeLength, wakePhase, foamSeed;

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

        readonly SkinnedMeshRenderer skinMesh;
        readonly Joint[] joints = new Joint[13];
        int jointCount;
        bool posed, tracking;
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
                j.Follow(bias,origin,dt,!tracking);
            }
            tracking = posed = true;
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
            var root = new GameObject("Bow wake") { layer = source.gameObject.layer };
            root.transform.SetParent(source.transform,false);
            wake = root.AddComponent<MeshRenderer>();
            wake.enabled = false;
            wake.sharedMaterial = source.sharedMaterial;
            wake.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            properties.SetFloat("_Spray",2);
            mesh = new Mesh { name = "Twin crests", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            int cols = Height.Length;
            var uv = new Vector2[vertices.Length];
            var triangles = new int[12*(Rows-1)*(cols-1)];
            int n = 0;
            for (int i=0; i<vertices.Length; i++)
            {
                int row = i/cols%Rows, col = i%cols;
                uv[i] = new Vector2(row/(Rows-1f),col/(cols-1f));
                if (row==Rows-1 || col==cols-1) continue;
                bool left = i<Rows*cols;
                int a = left ? i+cols : i+1, b = left ? i+1 : i+cols;
                triangles[n++] = i; triangles[n++] = a; triangles[n++] = b;
                triangles[n++] = b; triangles[n++] = a; triangles[n++] = i+cols+1;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
        }

        public void Dispose()
        {
            RestorePose();
            if (wake) Object.Destroy(wake.gameObject);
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
                           float t, float dt, bool playable, bool jumping, bool launched)
        {
            if (!player.isActiveAndEnabled)
            {
                wake.enabled = tracking = false;
                wakeLength = 0;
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
            }
            else if (kickOff) energy = 0;
            // Limit the impulse on the skin at peak dash speed.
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

            player.DrawGround(dt,playable);
            if (launched) spray.Takeoff(player.TakeoffPoint,velocity,dt);
            if (dt<=0) return;
            wake.enabled = player.MovingOnGround;
            if (wake.enabled) DrawWake(player,spray,ground,t,dt);
            else wakeLength = 0;
        }

        void DrawWake(WaterPlayer player, WaterSplash spray, Vector3 ground, float t, float dt)
        {
            // Use the displacement after collisions. The bow follows a slide
            // immediately, while the far ends trail the previous heading.
            float speed = player.Velocity.magnitude;
            Vector3 forward = player.Velocity/speed;
            Vector3 across = Vector3.Cross(Vector3.up,forward);
            wake.transform.SetPositionAndRotation(ground,Quaternion.LookRotation(forward));
            float lean = Vector3.Dot(across,current);
            float run = player.RunVelocity.magnitude;
            float rush = Mathf.InverseLerp(4,24,speed);
            if (wakeLength==0) foamSeed = spray.Range(0,2*Mathf.PI);
            wakeLength = Mathf.Min(1,wakeLength+dt*(4+1.28f*speed));
            wakePhase = Mathf.Repeat(wakePhase+dt*(6+1.48f*speed),4*Mathf.PI);
            float length = (.48f+.52f*wakeLength)*(1.69f+1.16f*run+.89f*rush);
            // The open field needs no edge queries until a crest can reach
            // its boundary. Short rails and raised pads always use the lip.
            Bounds field = player.FieldBounds;
            Vector3 local = ground-field.center;
            float margin = Mathf.Min(field.extents.x-Mathf.Abs(local.x),field.extents.z-Mathf.Abs(local.z));
            Collider deck = ground.y>field.max.y+.06f || margin<length+1 ? player.Support : null;
            int n = 0;
            for (int side=-1; side<=1; side+=2)
            {
                float phase = wakePhase+side*(1.73f+.48f*Mathf.Sin(foamSeed));
                for (int i=0; i<Rows; i++)
                {
                    float u = i/(Rows-1f);
                    float rolling = Mathf.Sin(12*u-phase)+.47f*Mathf.Sin(23*u+side-2*phase);
                    float mask = Mathf.SmoothStep(0,1,u/.26f)*(1-Mathf.SmoothStep(0,1,(u-.52f)/.48f));
                    float x = side*(.48f+u*(2.38f-.92f*u+.2f*rush)+.036f*mask*rolling)+.52f*lean*u*u;
                    float z = .43f-length*u;
                    float height = (.054f+.077f*run+.052f*rush)*mask*(1+.26f*rolling);
                    float width = (.132f+.168f*run+.046f*rush)*(.12f+.82f*mask+.32f*u*u)*(1+.15f*rolling);

                    float over = deck ? TurnEdge(deck,ground,forward,across,ref x,ref z) : 0;
                    width *= 1-.42f*over;
                    for (int j=0; j<Height.Length; j++)
                    {
                        float lateral = 2*j/(Height.Length-1f)-1;
                        float y = .014f+height*Height[j]-.14f*over*(.74f+.61f*lateral);
                        vertices[n++] = new Vector3(x+side*width*lateral,y,z);
                    }
                }
                // Small beads skip outwards from the moving lip. Read its
                // final shape so the spray follows turns and deck edges.
                for (int i=0; i<WaterSplash.FoamPerSide; i++)
                {
                    float seed = i*2.39996f+side*foamSeed;
                    float f = Mathf.Repeat(phase/(4*Mathf.PI)+i*.618034f+.09f*Mathf.Sin(seed),1);
                    float row = (.23f+.72f*f)*(Rows-1);
                    int lo = (int)row;
                    int k = n-(Rows-lo)*Height.Length+LipColumn;
                    var point = Vector3.Lerp(vertices[k],vertices[k+Height.Length],row-lo);
                    float hop = 4*f*(1-f);
                    float variation = .5f+.5f*Mathf.Sin(seed*4.1f+phase*.5f);
                    float scatter = deck ? Mathf.Clamp01(.37f+7*point.y) : 1;
                    point.x += side*(.095f+.28f*variation)*f*scatter;
                    point.y += hop*(.023f+.089f*Mathf.Cos(seed)*Mathf.Cos(seed));
                    float r = (.014f+.031f*variation)*hop*wakeLength*(.64f+.36f*run);
                    spray.WakeBead(wake.transform.TransformPoint(point),r);
                }
            }
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            properties.SetFloat("_Clock",t);
            wake.SetPropertyBlock(properties);
        }

        // Let the lip curl a short way over a high edge. The long sides of
        // the thin rails keep their wake even when both crests overhang.
        static float TurnEdge(Collider deck, Vector3 ground, Vector3 forward, Vector3 across,
                              ref float x, ref float z)
        {
            Vector3 span = across*x+forward*z;
            Vector3 point = ground+span-Vector3.up*.052f;
            Vector3 edge;
            if (deck is BoxCollider)
                edge = deck.ClosestPoint(point);
            else if (deck.Raycast(new Ray(point,-span),out var contact,span.magnitude+.35f))
                edge = contact.point;
            else return 0;
            Vector3 outwards = point-edge;
            outwards.y = 0;
            float d = outwards.magnitude;
            if (d<.001f) return 0;
            float over = 1-Mathf.Exp(-d*4.8f);
            span -= outwards*(1-.208f*over/d);
            x = Vector3.Dot(span,across);
            z = Vector3.Dot(span,forward);
            return over;
        }
    }
}
