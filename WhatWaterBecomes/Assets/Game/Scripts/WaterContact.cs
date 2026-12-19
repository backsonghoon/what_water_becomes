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
        int bead;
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

        public WaterContact(MeshRenderer source, SkinnedMeshRenderer body)
        {
            if (body)
            {
                foreach (Transform bone in body.bones)
                {
                    if (!bone) continue;
                    if (bone.name=="mixamorigLeftHand") left = bone;
                    if (bone.name=="mixamorigRightHand") right = bone;
                    if (bone.name=="HeadTip_end") tip = bone;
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
            if (pool) Object.Destroy(pool.gameObject);
            if (mesh) Object.Destroy(mesh);
        }

        // Exact underdamped response between consecutive changes in velocity.
        // This keeps the same overshoot at short and long frame intervals.
        void Slosh(Vector3 impulse, float dt)
        {
            const float damping = 6.4f, frequency = 13;
            rate = Vector3.ClampMagnitude(rate+1.42f*impulse,8);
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
            if (!player.isActiveAndEnabled)
            {
                pool.enabled = false;
                velocity = current = offset = rate = default;
                dash = turn = energy = 0;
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
            Slosh(impulse,dt);
            current = Vector3.Lerp(current,player.RunVelocity,1-Mathf.Exp(-12*dt));
            float run = current.magnitude;
            float heave = Mathf.Clamp01(3.2f*offset.magnitude+.052f*rate.magnitude);
            float flight = jumping ? player.JumpProgress : -1;
            float lift = flight<0 ? 0 : Mathf.SmoothStep(0,1,flight/.11f)*(1-Mathf.SmoothStep(0,1,(flight-.11f)/.17f));
            float age = player.LandingAge;
            float rebound = age<.22f ? 0 : Mathf.Sin(22*(age-.22f))*Mathf.Exp(-8*(age-.22f));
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
                if (t>=nextDrip && touch>.98f) Drip(spray,ground,t,run);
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
            bool crown = bead%5==3;
            Transform joint = crown ? tip : bead%2==0 ? left : right;
            bead++;
            nextDrip = t+(.46f+.17f*Mathf.Sin(bead*2.4f))*(1-.61f*run);
            if (!joint) return;
            Vector3 p = joint.position;
            Vector3 outwards = Vector3.ProjectOnPlane(p-ground,Vector3.up).normalized;
            p += crown ? offset-.23f*current : .4f*offset+.12f*outwards;
            Vector3 speed = .68f*velocity + outwards*(crown ? 2.35f : .83f);
            speed.y = crown ? 2.85f : .48f;
            spray.Drip(p,speed,ground.y,crown ? .081f : .061f);
        }

        void Film(Vector3 ground, float t, float heave, float run, float crown, float press)
        {
            pool.transform.SetPositionAndRotation(ground,Quaternion.identity);
            vertices[0] = Vector3.up*(.19f*size);
            for (int j=0; j<Sides; j++)
            {
                Vector3 dir = directions[j];
                float a = j*(2*Mathf.PI/Sides);
                float roll = Mathf.Sin(3*a+2.7f*t)+.62f*Mathf.Sin(5*a-3.9f*t);
                float edge = Mathf.Sin(9*a+4.6f*t+roll)+.5f*Mathf.Cos(16*a-5.7f*t);
                float forward = Vector3.Dot(dir,current);
                float tail = Mathf.Max(0,-forward);
                float surge = Mathf.Max(0,Vector3.Dot(dir,offset));
                float reach = 1.04f+.13f*roll+.078f*edge+.16f*heave+surge
                            + tail*tail*(.83f+.23f*edge)-.135f*forward;
                float wall = Vector3.Dot(wallNormal,dir);
                reach += press*(.88f*(1-wall*wall)+.21f*wall);
                float lobes = Mathf.Max(0,.54f*roll+.59f*edge);
                float height = .044f+.17f*surge+.075f*lobes*lobes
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
