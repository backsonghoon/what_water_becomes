using UnityEngine;
using UnityEngine.InputSystem;
using static WhatWaterBecomes.WaterForms;

namespace WhatWaterBecomes
{
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WaterMorph : MonoBehaviour
    {
        [SerializeField] Camera view;
        [UnityEngine.Serialization.FormerlySerializedAs("lake")]
        [SerializeField] MeshRenderer controls;
        [SerializeField] WaterPlayer player;
        [SerializeField] GameObject character;
        [SerializeField] SkinnedMeshRenderer characterBody;
        [UnityEngine.Serialization.FormerlySerializedAs("response")]
        [SerializeField, Range(.1f,2f)] float duration = .7f;
        // Ease in and brake to a stop. Keep the peak just past halfway
        // so water still gathers faster than it spreads.
        [SerializeField] AnimationCurve progress = new AnimationCurve(
            new Keyframe(0,0,0,0), new Keyframe(.55f,.5f,1.53f,1.53f), new Keyframe(1,1,0,0));
        [SerializeField, Range(0,2)] float motion = 1;

        public int Form { get; private set; } = Character;
        public float Blend => 1 - weights[Ball];

        readonly float[] previous = new float[Count];
        readonly float[] weights = new float[Count];
        LiquidSurface surface;
        MeshRenderer water;
        WaterSplash spray;
        WaterContact contact;
        LineRenderer filament;
        MaterialPropertyBlock properties;
        Vector3 anchor, poolPoint;
        Vector3 cameraTarget, initialOffset, pitchAxis;
        Quaternion initialRotation;
        Vector2 orbit, goalOrbit, pitchLimits, lastPointer;
        float targetHeight, initialSize;
        float simulationTime, zoom, goalZoom;
        float lastFlight = -1, takeoff, poolAge = -1, dashForm;
        const float PourStart = .54f;
        const int NoHit = -1;
        int hover = NoHit;
        bool viewInitialized, dragging, orbitMoved, hidden;
        bool jumpPressed, dashPressed, dashHeld, dashButton, dashReturn, skim;

        void OnEnable()
        {
            if (!view || !controls) return;
            surface = new LiquidSurface();
            GetComponent<MeshFilter>().sharedMesh = surface.Mesh;
            water = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
            if (!Application.IsPlaying(gameObject))
            {
                if (character && character.activeSelf && characterBody)
                {
                    properties.SetFloat("_Phase",1);
                    ShowCharacter(1);
                }
                return;
            }

            anchor = transform.localPosition;
            InitializeView();
            simulationTime = 0;
            lastFlight = poolAge = -1;
            dashForm = 0;
            dashReturn = skim = false;
            Form = character && characterBody ? Character : Ball;
            for (int i=0; i<Count; i++) weights[i] = i==Form ? 1 : 0;
            water.enabled = Form!=Character;
            spray = WaterSplash.Create(water);
            if (player) contact = new WaterContact(water,characterBody);
            // A thin meniscus stretched between the two moving poles of the bow.
            var child = new GameObject("Water filament");
            child.transform.SetParent(transform,false);
            filament = child.AddComponent<LineRenderer>();
            filament.useWorldSpace = false;
            filament.sharedMaterial = water.sharedMaterial;
            filament.generateLightingData = true;
            filament.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            filament.positionCount = 2;
            Advance(0);
        }

        void OnDisable()
        {
            jumpPressed = dashPressed = dashHeld = dashButton = dragging = false;
            if (Application.IsPlaying(gameObject) && spray)
            {
                transform.localPosition = anchor;
                transform.localRotation = Quaternion.identity;
                if (character) character.SetActive(false);
                if (water)
                {
                    water.SetPropertyBlock(null);
                    water.enabled = true;
                }
            }
            contact?.Dispose();
            contact = null;
            if (filament) Destroy(filament.gameObject);
            // The scene-root particle system outlives its emitter.
            if (spray) spray.StopEmitting();
            spray = null;
            if (surface == null) return;
            GetComponent<MeshFilter>().sharedMesh = null;
            if (Application.IsPlaying(gameObject)) Destroy(surface.Mesh);
            else DestroyImmediate(surface.Mesh);
            surface = null;
        }

        public void SelectForm(int number) => SelectForm(number,false);

        void SelectForm(int number, bool dash)
        {
            if (number < 0 || number >= Count || number == Form) return;
            if (number == Character && (!character || !characterBody)) return;
            Form = number;
            if (surface == null) return;
            dashReturn = dash;
            if (spray && !dash) spray.Begin();
            surface.BeginWave(simulationTime);
            System.Array.Copy(weights,previous,weights.Length);
        }

        void InitializeView()
        {
            cameraTarget = transform.position - Vector3.up*.32f;
            // Re-enabling the player must not turn a zoomed or rotated view into the default.
            if (!viewInitialized)
            {
                targetHeight = cameraTarget.y;
                initialOffset = view.transform.position - cameraTarget;
                initialRotation = view.transform.rotation;
                initialSize = view.orthographicSize;
                Vector3 angles = initialRotation.eulerAngles;
                pitchAxis = Quaternion.AngleAxis(angles.y,Vector3.up)*Vector3.right;
                float pitch = Mathf.DeltaAngle(0,angles.x);
                pitchLimits = new Vector2(Mathf.Min(0,25-pitch),Mathf.Max(0,65-pitch));
                viewInitialized = true;
            }
            else cameraTarget.y = targetHeight;
            ResetView();
            orbit = goalOrbit;
            zoom = goalZoom;
        }

        public void Orbit(float horizontalDegrees, float verticalDegrees)
        {
            goalOrbit.x = Mathf.DeltaAngle(0,goalOrbit.x + horizontalDegrees);
            goalOrbit.y = Mathf.Clamp(goalOrbit.y + verticalDegrees,pitchLimits.x,pitchLimits.y);
        }

        public void ResetView()
        {
            dragging = false;
            goalOrbit = Vector2.zero;
            goalZoom = 1;
        }

        // Keep the free spray, body and controller on the same clock
        // when a slow frame would otherwise skip a short contact.
        internal static float FrameDelta => Mathf.Min(Time.deltaTime,.08f);

        void Update()
        {
            if (!Application.IsPlaying(gameObject) || surface == null) return;
            contact?.RestorePose();
            var movement = ReadControls();
            float dt = FrameDelta;
            if (player && player.isActiveAndEnabled && dt>0)
            {
                if (dashPressed || dashHeld) SelectForm(Character,true);
                else if (jumpPressed) SelectForm(Character);
                player.Step(Form==Character,dt,movement,jumpPressed,dashPressed,dashHeld);
                dashPressed = jumpPressed = false;
                if (player.DashStarted) surface.BeginDash(spray.Range(0,64),spray.Range(-1,1));
                if (player.DashStarted && surface.Flow.Active)
                {
                    dashReturn = true;
                    spray.CutJets();
                }
                if (player.WallHit.energy>0) spray.Wall(player.WallHit);
            }
            Advance(dt);
        }

        // Skin the animated pose after the Animator, without feeding our
        // displacement back into the following frame's reference pose.
        void LateUpdate()
        {
            if (contact!=null && player && player.isActiveAndEnabled)
                contact.FollowPose(player,spray,simulationTime,FrameDelta);
        }

        // Keep the pointer bounds in sync with the vector shapes in KeyHints.hlsl.
        static int HitTest(Vector2 pixel)
        {
            float scale = Mathf.Max(.01f,Mathf.Min(Screen.width/700f,Mathf.Max(.68f,Screen.height/900f)));
            Vector2 size = new Vector2(Screen.width,Screen.height)/scale;
            Vector2 pos = pixel/scale;
            Vector2 tool = pos - size + new Vector2(52,51);
            if (tool.sqrMagnitude <= 22*22) return 11;
            float x = pos.x - size.x*.5f;
            int key = x < -32.5f ? 2 : x < 53.5f ? 1 : 0;
            float center = key==2 ? -75.5f : key==1 ? 10.5f : 86;
            float dx = Mathf.Max(0,Mathf.Abs(x-center)-(key==0 ? 16 : 26.5f));
            float dy = Mathf.Max(0,Mathf.Abs(pos.y-60)-22);
            return dx*dx+dy*dy <= 13*13 ? key : NoHit;
        }

        Vector3 ReadControls()
        {
            Vector3 movement = Vector3.zero;
            var keys = Keyboard.current;
            dashHeld = false;
            if (keys != null)
            {
#if UNITY_STANDALONE && !UNITY_EDITOR
                if (keys.escapeKey.wasPressedThisFrame) Application.Quit();
#endif
                float x = keys.dKey.ReadValue()-keys.aKey.ReadValue();
                float z = keys.wKey.ReadValue()-keys.sKey.ReadValue();
                // Follow the visible camera even while it is orbiting.
                Vector3 right = Vector3.ProjectOnPlane(view.transform.right,Vector3.up);
                movement = (x*right + z*Vector3.Cross(right,Vector3.up)).normalized;
                dashHeld = keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed;
                dashPressed |= keys.leftShiftKey.wasPressedThisFrame || keys.rightShiftKey.wasPressedThisFrame;
                jumpPressed |= keys.spaceKey.wasPressedThisFrame;
                if (keys.digit0Key.wasPressedThisFrame || keys.numpad0Key.wasPressedThisFrame)
                    SelectForm(Form==Ball ? Character : Ball);
                if (keys.hKey.wasPressedThisFrame) hidden = !hidden;
                if (keys.rKey.wasPressedThisFrame) ResetView();
            }

            var mouse = Mouse.current;
            if (mouse == null) return movement;
            Vector2 pointer = mouse.position.ReadValue();
            hover = hidden ? NoHit : HitTest(pointer);
            if (mouse.leftButton.wasPressedThisFrame)
            {
                dashButton = hover==1;
                if (hover==11) ResetView();
                else if (hover==2) jumpPressed = true;
                else if (hover==1) dashPressed = true;
                else if (hover==0) SelectForm(Form==Ball ? Character : Ball);
            }
            dashButton &= mouse.leftButton.isPressed;
            dashHeld |= dashButton;

            if (mouse.rightButton.wasPressedThisFrame && hover==NoHit)
            {
                lastPointer = pointer;
                dragging = true;
                orbitMoved = false;
            }
            if (dragging)
            {
                var delta = pointer-lastPointer;
                orbitMoved |= delta.sqrMagnitude>16;
                if (orbitMoved)
                {
                    lastPointer = pointer;
                    delta *= 195f/Mathf.Max(Screen.height,1);
                    Orbit(-delta.x,-delta.y);
                }
                dragging = mouse.rightButton.isPressed;
                // Keep the original stepped orbit for secondary taps.
                if (!dragging && !orbitMoved)
                {
                    Vector2 offset = pointer-.5f*new Vector2(Screen.width,Screen.height);
                    if (Mathf.Abs(offset.x)>Mathf.Abs(offset.y)) Orbit(-45*Mathf.Sign(offset.x),0);
                    else if (offset.y!=0) Orbit(0,30*Mathf.Sign(offset.y));
                }
            }
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0)
            {
                float steps = Mathf.Abs(wheel) >= 120 ? wheel/120f : Mathf.Clamp(wheel,-3,3);
                goalZoom = Mathf.Clamp(goalZoom*Mathf.Exp(-steps*.09f),.48f,2.1f);
            }
            return movement;
        }

        static float CharacterScale(float weight) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,.98f,weight));

        void Advance(float dt)
        {
            simulationTime += dt;
            float t = simulationTime;
            float flight = Form==Character && player && player.isActiveAndEnabled ? player.JumpProgress : -1;
            float landed = flight>=0 ? player.LandingAge : -1;
            bool rushing = player && player.DashStep;
            float phase = rushing ? player.DashProgress : 1;
            float sweep = Mathf.Clamp01(Mathf.Min(phase/.34f,(1-phase)/.38f));
            dashForm = Mathf.Max(sweep,dashForm-dt*9);
            // Once a landing has fed a full speed dash, finish in the wake.
            // Replaying the pool under a departing jet would snap the water back.
            if (landed<0) skim = false;
            else if (rushing && dashForm>=.78f) skim = true;
            bool jumping = flight>=0 && landed<LiquidSurface.RecoveryTime && !skim;
            // A second jump may start while the water is still gathering.
            bool launched = jumping && flight<1 && (lastFlight<0 || flight<lastFlight);
            if (launched)
            {
                takeoff = lastFlight<0 ? CharacterScale(weights[Character]) : weights[Character];
                surface.BeginJump(spray.Range(0,64));
            }
            if (!jumping) poolAge = -1;
            if (jumping && lastFlight<.353f && flight>=.353f && flight<1 && !player.DashStep)
                spray.Shed(player.GroundPoint,transform.position.y-player.GroundPoint.y,player.Velocity);
            lastFlight = jumping ? flight : -1;
            var flow = surface.Flow;
            // Complete a manual return inside the dash, under the crest.
            flow.Advance(jumping ? duration : dt,dashReturn ? .14f : duration,progress);
            if (!flow.Active) dashReturn = false;
            float reach = flow.Reach;
            for (int i=0; i<Count; i++)
                weights[i] = Mathf.Lerp(previous[i],i==Form ? 1 : 0,reach);

            float free = motion*weights[Ball];
            float lift = free*(.84f*Mathf.Sin(t*1.48f)+.16f*Mathf.Sin(t*2.47f));
            float tilt = 0, elevation = 0;
            for (int i=Sword; i<Count; i++)
            {
                tilt += weights[i]*Tilt[i];
                elevation += weights[i]*(Height[i]*.5f + .18f - anchor.y);
            }
            tilt *= Mathf.Lerp(.39f,1,Mathf.InverseLerp(.55f,1.28f,view.aspect));
            float lean = .36f*free*Mathf.Sin(t*.85f);
            transform.localRotation = Quaternion.Euler(0,0,tilt+lean) *
                                      Quaternion.Euler(0,free*3.5f*Mathf.Sin(t*.91f)+(Blend-weights[Character])*8,0);
            float stride = player ? player.WalkLift*weights[Character] : 0;
            transform.localPosition = anchor + Vector3.up*(elevation+.031f*lift+stride);

            // The rig has different topology. Draw it out of the wave's core
            // while retaining the unscaled surface for an interrupted morph.
            float pour = 0, footHeight = 0, tuck = 0;
            float cascadeAge = landed;
            Vector3 foot = default;
            if (jumping)
            {
                // Keep the input slot on the player. Only the visible weights
                // change, so a manual selection can still interrupt the jump.
                // Fold the limbs through the ascent. Keep the rig at full size
                // until its outline has rounded and the liquid core can take over.
                tuck = landed<0 ? Mathf.InverseLerp(.04f,.46f,flight) : 0;
                float form = landed<0 ? takeoff*(1-Mathf.SmoothStep(0,1,(tuck-.67f)/.33f)) :
                    Mathf.SmoothStep(0,1,Mathf.InverseLerp(.062f,LiquidSurface.RecoveryTime,landed));
                weights[Character] = form;
                weights[Ball] = 1-form;
                pour = Mathf.SmoothStep(0,1,Mathf.InverseLerp(PourStart,.875f,flight));
                Vector3 point = player.GroundPoint;
                point.y += LiquidSurface.LeadingHeight(flight);
                if (landed>=0)
                {
                    // Leave the burst at contact while the pool follows the
                    // feet as they emerge, including during a running jump.
                    point = Vector3.Lerp(point,player.Feet,Mathf.SmoothStep(0,1,(landed-.038f)/.19f));
                    footHeight = transform.position.y-point.y;
                    poolPoint = point;
                    poolAge = landed;
                }
                else if (poolAge>=0 && flight<.21f)
                {
                    // A new jump can interrupt a half-drained pool. Draw its
                    // last profile up into the droplet from the old footprint.
                    point = poolPoint;
                    cascadeAge = poolAge;
                    pour = 1-Mathf.SmoothStep(0,1,flight/.21f);
                    footHeight = (transform.position.y-point.y)*pour;
                }
                foot = transform.InverseTransformPoint(point);
            }
            float gather = jumping ? weights[Character] : CharacterScale(weights[Character]);
            if (player && contact!=null)
                contact.Update(player,spray,properties,t,dt,Form==Character,gather,jumping,launched);
            // The jump clock continues under the sheet, even through landing.
            // Blend out the streams and tuck as horizontal flow takes over.
            float jet = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.72f,dashForm));
            float collapse = gather*gather;
            if (jumping)
            {
                // Start a quick re-jump with the liquid already present. A full
                // launch keeps the new sphere behind the eyes as the feet lift.
                float body = landed<0 ? takeoff*takeoff : collapse;
                float fill = Mathf.SmoothStep(0,1,(tuck-.25f)/.56f);
                collapse = (1-Mathf.Sqrt(1-body*body))*(1-fill)*(1-pour);
            }
            collapse *= 1-Mathf.SmoothStep(0,1,(dashForm-.04f)/.55f);
            tuck *= 1-jet;
            if (jumping || dashForm>0 || water.enabled || flow.Active)
            {
                // Match the rounded skin at handoff, then let waves travel
                // freely again once the character is inside the droplet.
                surface.Agitation = jumping && landed<0 ?
                    motion*Mathf.Lerp(.24f,1,Mathf.SmoothStep(0,1,(tuck-.70f)/.30f)) : motion;
                // Let the tail trail behind a running jump. The core and its
                // peeling side streams share this curve in their own spaces.
                Vector3 lag = pour>0 ? -.91f*contact.Current*(1-Mathf.SmoothStep(0,1,cascadeAge/.19f)) : default;
                surface.Update(Form==Character ? Ball : Form,t,pour,foot,cascadeAge,jumping ? flight : -1,
                               transform.InverseTransformVector(lag),dashForm,jumping ? jet : 1);
                if (dashForm>.62f && phase<1)
                    spray.Peel(surface,transform,player.Velocity,player.FloorY,dt);
                if (pour>0 && spray)
                    spray.Pour(transform.TransformPoint(foot),surface.Mesh.bounds.size.y,pour*(1-jet),lag);
                if (spray && dt>0)
                {
                    var world = transform.localToWorldMatrix;
                    if (collapse>0) world *= Matrix4x4.Scale(Vector3.one*(1-collapse));
                    spray.Emit(flow,surface.Vertices,world,dt);
                }
            }
            water.enabled = jumping || dashForm>0 || Form!=Character || flow.Active;
            FrameView(dt,elevation);

            properties.SetFloat("_Clock",t);
            properties.SetFloat("_Spray",0);
            // Turn the skinned surface clear before the two meshes meet.
            properties.SetFloat("_Phase",Blend*(1-Mathf.SmoothStep(0,1,(tuck-.36f)/.32f)));
            properties.SetFloat("_Filament",0);
            properties.SetFloat("_Spine",weights[Sword]+weights[Spear]);
            properties.SetFloat("_Surge",flow.Surge);
            properties.SetFloat("_Travel",flow.Travel);
            properties.SetFloat("_Contraction",collapse);
            properties.SetFloat("_Cascade",pour*(1-jet));
            properties.SetFloat("_PlayerJump",jumping ? 1 : 0);
            properties.SetFloat("_JumpTuck",tuck);
            properties.SetFloat("_DashForm",dashForm);
            water.SetPropertyBlock(properties);
            ShowCharacter(gather*(1-Mathf.SmoothStep(0,1,(dashForm-.46f)/.34f)),footHeight);
            int activeKey = rushing ? 1 : jumping ? 2 : Form==Ball ? 0 : NoHit;
            properties.SetVector("_Control",new Vector4(activeKey,hover,0,hidden ? 0 : 1));
            controls.SetPropertyBlock(properties);
            float thread = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.84f,1,weights[Bow]));
            filament.enabled = thread > .001f;
            if (filament.enabled)
            {
                filament.widthMultiplier = .032f*thread;
                properties.SetFloat("_Filament",1);
                filament.SetPosition(0,surface.Bottom);
                filament.SetPosition(1,surface.TopPoint);
                filament.SetPropertyBlock(properties);
            }
        }

        void ShowCharacter(float gather, float footHeight=0)
        {
            if (!character || !characterBody) return;
            // Let the animator enter its walking pose behind the falling water.
            bool active = gather>0 || lastFlight>=0 || dashForm>0;
            if (character.activeSelf!=active) character.SetActive(active);
            characterBody.forceRenderingOff = active && gather<=0;
            if (gather<=0) return;

            properties.SetFloat("_Contraction",1-gather);
            properties.SetFloat("_Cascade",0);
            properties.SetFloat("_FootHeight",footHeight);
            properties.SetFloat("_Spine",0);
            Vector3 center = transform.position;
            // RollIceBody submeshes are the body, face inset and eyes.
            for (int i=0; i<3; i++)
            {
                properties.SetVector("_Character",new Vector4(center.x,center.y,center.z,i+1));
                characterBody.SetPropertyBlock(properties,i);
            }
            properties.SetVector("_Character",Vector4.zero);
        }

        void FrameView(float dt, float elevation)
        {
            float gain = 1-Mathf.Exp(-dt*15);
            orbit.x = Mathf.DeltaAngle(0,orbit.x+Mathf.DeltaAngle(orbit.x,goalOrbit.x)*gain);
            orbit.y = Mathf.Lerp(orbit.y,goalOrbit.y,gain);
            zoom = Mathf.Lerp(zoom,goalZoom,1-Mathf.Exp(-dt*10));
            Quaternion turn = Quaternion.AngleAxis(orbit.x,Vector3.up)*Quaternion.AngleAxis(orbit.y,pitchAxis);
            // Track the feet on the ground. A jump should rise in the frame.
            Vector3 target = transform.position;
            target.y = targetHeight + elevation;
            cameraTarget = Vector3.Lerp(cameraTarget,target,gain);
            // Rotate the offset with the camera to preserve off-centre framing.
            Vector3 offset = turn*initialOffset;
            if (view.orthographic) view.orthographicSize = initialSize*zoom;
            else offset *= zoom;
            view.transform.SetPositionAndRotation(cameraTarget + offset,turn*initialRotation);
        }
    }
}
