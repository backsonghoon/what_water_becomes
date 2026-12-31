using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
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
        [SerializeField] WaterBounce bounce = new WaterBounce();

        public int Form { get; private set; } = Character;
        public float Blend => 1 - weights[Ball];

        readonly float[] previous = new float[Count];
        readonly float[] weights = new float[Count];
        LiquidSurface surface;
        MeshRenderer water;
        WaterOutline outline;
        WaterSplash spray;
        WaterContact contact;
        LineRenderer filament;
        MaterialPropertyBlock properties;
        MaterialPropertyBlock overlap;
        MaterialPropertyBlock hints;
        Vector3 anchor;
        Quaternion dropRotation = Quaternion.identity;
        Vector3 cameraTarget, cameraVelocity, initialOffset, pitchAxis;
        Vector3 lookAhead, lookVelocity;
        Quaternion initialRotation;
        Vector2 orbit, goalOrbit, orbitSpeed, pitchLimits, lastPointer;
        float targetHeight, initialSize, terrainHeight, eyeLift, liftSpeed;
        float simulationTime, zoom, goalZoom, zoomSpeed;
        float lastFlight = -1, takeoff, launchTuck, launchGap, shedAt, dashForm, dropOffset;
        WaterSpin spin;
        enum Button { None, Dash, Jump, Spin, Jet }
        Button hover;
        // Centre and half-size, measured from the lower left of the panel.
        static readonly Vector4 JumpKey = new Vector4(207,67,55,17);
        static readonly Vector4 DashKey = new Vector4(207,27,55,17);
        static readonly Vector4 SpinKey = new Vector4(290,47,21,37);
        static readonly Vector4 JetKey = new Vector4(339,47,21,37);
        Vector4 moveKeys;
        bool spaceHeld, spinPressed, jetPressed;
        bool viewInitialized, dragging, orbitMoved, hidden;
        bool jumpPressed, dashPressed, dashHeld, dashButton, quickReturn, skim;

        void OnEnable()
        {
            if (!view || !controls) return;
            surface = new LiquidSurface();
            GetComponent<MeshFilter>().sharedMesh = surface.Mesh;
            water = GetComponent<MeshRenderer>();
            outline = new WaterOutline();
            RenderPipelineManager.beginCameraRendering += DrawOutline;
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

            overlap = new MaterialPropertyBlock();
            hints = new MaterialPropertyBlock();
            hints.SetVector("_JumpKey",JumpKey);
            hints.SetVector("_DashKey",DashKey);
            hints.SetVector("_SpinKey",SpinKey);
            hints.SetVector("_JetKey",JetKey);
            anchor = transform.localPosition;
            InitializeView();
            simulationTime = 0;
            lastFlight = -1;
            dashForm = 0;
            quickReturn = skim = false;
            Form = character && characterBody ? Character : Ball;
            for (int i=0; i<Count; i++) weights[i] = i==Form ? 1 : 0;
            water.enabled = Form!=Character;
            // A brief disable can leave live spray draining in the scene.
            // Reuse it without replaying release events from the current pose.
            if (spray) spray.Resume();
            else spray = WaterSplash.Create(water,player);
            if (player) contact = new WaterContact(characterBody,bounce);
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

        void DrawOutline(ScriptableRenderContext context, Camera camera)
        {
            if (camera == view) outline.Enqueue(camera,characterBody,water,filament);
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= DrawOutline;
            outline = null;
            jumpPressed = dashPressed = dashHeld = dashButton = dragging = spaceHeld = false;
            spinPressed = jetPressed = false;
            spin = default;
            moveKeys = Vector4.zero;
            hover = Button.None;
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
            if (surface == null) return;
            surface.Dispose();
            GetComponent<MeshFilter>().sharedMesh = null;
            if (Application.IsPlaying(gameObject)) Destroy(surface.Mesh);
            else DestroyImmediate(surface.Mesh);
            surface = null;
        }

        public void SelectForm(int number) => SelectForm(number,false);

        void SelectForm(int number, bool quick)
        {
            if (number < 0 || number >= Count || number == Form) return;
            if (number == Character && (!character || !characterBody)) return;
            if (Form==Character && spin.Amount>0)
            {
                // Start a manual morph from the visible spinning rig, even
                // while the underlying jump still has a free drop for a torso.
                weights[Character] = Mathf.Lerp(weights[Character],1,spin.Rig);
                weights[Ball] = 1-weights[Character];
                spin.Release();
            }
            Form = number;
            if (surface == null) return;
            quickReturn = quick;
            if (spray && !quick) spray.Begin();
            surface.BeginWave(simulationTime);
            System.Array.Copy(weights,previous,weights.Length);
        }

        void InitializeView()
        {
            cameraTarget = transform.position - Vector3.up*.32f;
            terrainHeight = player ? player.transform.position.y : 0;
            // Re-enabling the player must not turn a zoomed or rotated view into the default.
            if (!viewInitialized)
            {
                targetHeight = cameraTarget.y-terrainHeight;
                initialOffset = view.transform.position - cameraTarget;
                initialRotation = view.transform.rotation;
                initialSize = view.orthographicSize;
                Vector3 angles = initialRotation.eulerAngles;
                pitchAxis = Quaternion.AngleAxis(angles.y,Vector3.up)*Vector3.right;
                float pitch = Mathf.DeltaAngle(0,angles.x);
                pitchLimits = new Vector2(Mathf.Min(0,25-pitch),Mathf.Max(0,65-pitch));
                viewInitialized = true;
            }
            else cameraTarget.y = targetHeight+terrainHeight;
            ResetView();
            orbit = goalOrbit;
            zoom = goalZoom;
            cameraVelocity = lookAhead = lookVelocity = Vector3.zero;
            orbitSpeed = Vector2.zero;
            zoomSpeed = eyeLift = liftSpeed = 0;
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
                if (jetPressed) spray.JetStream.Toggle(player.TileSize);
                if (dashPressed || dashHeld || spinPressed || (jetPressed && spray.JetStream.Firing))
                    SelectForm(Character,true);
                else if (jumpPressed) SelectForm(Character);
                spray.JetStream.Step(dt);
                spin.Step(spinPressed,dt,bounce.Tempo);
                // Remember the body before Move. A single slow frame can
                // already carry it several metres past the launch wave.
                Vector3 start = transform.position-Vector3.up*dropOffset;
                player.Step(Form==Character,dt,movement,jumpPressed,dashPressed,dashHeld,ref spin);
                dashPressed = jumpPressed = spinPressed = jetPressed = false;
                if (player.DashStarted)
                {
                    spray.BeginDash(surface,Chest(start),player.transform.forward,player.DashFloor);
                    if (player.DashPlanted) DashWave.Launch(spray,player.DashPoint,player.transform.forward);
                    if (surface.Flow.Active)
                    {
                        quickReturn = true;
                        spray.CutJets();
                    }
                }
                if (player.WallHit.energy>0) spray.Wall(player.WallHit,player.WallSurface);
            }
            Advance(dt);
        }

        // Skin the animated pose after the Animator, without feeding our
        // displacement back into the following frame's reference pose.
        void LateUpdate()
        {
            if (contact==null) return;
            if (player && player.isActiveAndEnabled)
                contact.FollowPose(player,simulationTime,FrameDelta,spin,spray.Wake);
            if (characterBody && characterBody.enabled && characterBody.gameObject.activeInHierarchy && !characterBody.forceRenderingOff)
                ApplySkin();
        }

        static bool InsideKey(Vector2 p, Vector4 key)
        {
            const float radius = 5;
            float dx = Mathf.Max(0,Mathf.Abs(p.x-key.x)-key.z+radius);
            float dy = Mathf.Max(0,Mathf.Abs(p.y-key.y)-key.w+radius);
            return dx*dx+dy*dy <= radius*radius;
        }

        static Button HitTest(Vector2 pixel)
        {
            // Match the FPS margin and the panel coordinates in KeyHints.hlsl.
            float unit = Mathf.Clamp(Screen.height/64,14,32)/16f;
            unit = Mathf.Max(.01f,Mathf.Min(unit,Mathf.Min(Screen.width/400f,Screen.height/200f)));
            Vector2 panel = pixel/unit-Vector2.one*16;
            if (InsideKey(panel,JumpKey)) return Button.Jump;
            if (InsideKey(panel,DashKey)) return Button.Dash;
            if (InsideKey(panel,SpinKey)) return Button.Spin;
            if (InsideKey(panel,JetKey)) return Button.Jet;
            return Button.None;
        }

        Vector3 ReadControls()
        {
            Vector3 movement = Vector3.zero;
            var keys = Keyboard.current;
            moveKeys = Vector4.zero;
            spaceHeld = dashHeld = false;
            if (keys != null)
            {
#if UNITY_STANDALONE && !UNITY_EDITOR
                if (keys.escapeKey.wasPressedThisFrame) Application.Quit();
#endif
                // Show opposing inputs independently even when movement cancels.
                moveKeys = new Vector4(keys.wKey.ReadValue(),keys.aKey.ReadValue(),
                                       keys.sKey.ReadValue(),keys.dKey.ReadValue());
                float x = moveKeys.w-moveKeys.y;
                float z = moveKeys.x-moveKeys.z;
                // Follow the visible camera even while it is orbiting.
                Vector3 right = Vector3.ProjectOnPlane(view.transform.right,Vector3.up);
                movement = (x*right + z*Vector3.Cross(right,Vector3.up)).normalized;
                dashHeld = keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed;
                spaceHeld = keys.spaceKey.isPressed;
                dashPressed |= keys.leftShiftKey.wasPressedThisFrame || keys.rightShiftKey.wasPressedThisFrame;
                jumpPressed |= keys.spaceKey.wasPressedThisFrame;
                spinPressed |= keys.digit1Key.wasPressedThisFrame || keys.numpad1Key.wasPressedThisFrame;
                jetPressed |= keys.digit2Key.wasPressedThisFrame || keys.numpad2Key.wasPressedThisFrame;
                if (keys.digit0Key.wasPressedThisFrame || keys.numpad0Key.wasPressedThisFrame)
                    SelectForm(Form==Ball ? Character : Ball);
                if (keys.hKey.wasPressedThisFrame) hidden = !hidden;
                if (keys.rKey.wasPressedThisFrame) ResetView();
            }

            var mouse = Mouse.current;
            bool visible = !hidden && controls.enabled && controls.gameObject.activeInHierarchy;
            if (mouse == null)
            {
                hover = Button.None;
                dashButton = dragging = false;
                return movement;
            }
            Vector2 pointer = mouse.position.ReadValue();
            hover = visible ? HitTest(pointer) : Button.None;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                dashButton = hover==Button.Dash;
                if (hover==Button.Jump) jumpPressed = true;
                else if (hover==Button.Spin) spinPressed = true;
                else if (hover==Button.Jet) jetPressed = true;
                else if (dashButton) dashPressed = true;
            }
            dashButton &= visible && mouse.leftButton.isPressed;
            dashHeld |= dashButton;

            if (mouse.rightButton.wasPressedThisFrame && hover==Button.None)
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

        Vector3 Chest(Vector3 center)
        {
            var shape = properties.GetVector("_Shape");
            return center+Vector3.up*(shape.w+shape.x*(1.12f-1.29f*shape.z)-.17f);
        }

        void Advance(float dt)
        {
            simulationTime += dt;
            float t = simulationTime;
            float flight = Form==Character && player && player.isActiveAndEnabled ? player.JumpProgress : -1;
            float landed = flight>=0 ? player.LandingAge : -1;
            bool rushing = player && player.DashStep;
            float phase = rushing ? player.DashProgress : 1;
            // A short wind-up, a sustained horizontal pull, then a quick
            // catch. The motor still moves on the first frame of input.
            float sweep = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.036f,.315f,phase))
                        * (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.574f,.975f,phase)));
            dashForm = Mathf.Max(sweep,dashForm-dt*14);
            // Once a landing has fed a full speed dash, finish in the wake.
            // Replaying the pool under a departing jet would snap the water back.
            if (landed<0) skim = false;
            else if (dashForm>=.78f || (lastFlight>=0 && lastFlight<1 && phase>.55f && dashForm>.43f))
                skim = true;
            bool jumping = flight>=0 && landed<LiquidSurface.RecoveryTime && !skim;
            // A second jump may start while the water is still gathering.
            bool launched = dt>0 && jumping && player.JumpStarted;
            if (jumping && flight<1 && (lastFlight<0 || launched))
            {
                takeoff = lastFlight<0 ? CharacterScale(weights[Character]) : weights[Character];
                // A buffered jump can reverse the unfolding rig partway.
                // Keep the feet submerged between two drops.
                launchTuck = lastFlight==1 ? properties.GetFloat("_JumpTuck") : 0;
                // An idle ball hovers above the floor. Close that gap over
                // the preload while keeping a repeat jump planted.
                launchGap = lastFlight<0 && weights[Ball]>.5f && dashForm==0
                    ? Mathf.Max(0,transform.localPosition.y+surface.Mesh.bounds.min.y-.012f)
                      * Mathf.SmoothStep(0,1,2*weights[Ball]-1) : 0;
                surface.BeginJump(spray.Range(0,64));
                shedAt = spray.Range(.42f,.515f);
            }
            bool airborne = jumping && landed<0;
            bool shed = dt>0 && airborne && lastFlight>=0 && lastFlight<shedAt && flight>=shedAt && !player.DashStep;
            lastFlight = jumping ? flight : -1;
            var flow = surface.Flow;
            // A dash or spin pulls the player back through the crest quickly.
            flow.Advance(jumping ? duration : dt,quickReturn ? .14f : duration,progress);
            if (!flow.Active) quickReturn = false;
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
            float footHeight = 0, tuck = 0;
            float recovery = landed*bounce.Tempo;
            if (jumping)
            {
                // Return through the same rounded pose. The skin fills the
                // compressed core before the toes unfold.
                tuck = airborne ? Mathf.Lerp(launchTuck,1,Mathf.InverseLerp(.089f,.444f,flight))
                                : 1-Mathf.InverseLerp(.028f,.222f,recovery);
                float form = airborne ? takeoff*(1-Mathf.SmoothStep(0,1,(tuck-.67f)/.33f))
                                      : Mathf.SmoothStep(0,1,(recovery-.016f)/.07f);
                weights[Character] = form;
                weights[Ball] = 1-form;
                if (flight<.43f || dashForm>0 || launched) dropRotation = transform.rotation;
                else
                {
                    // Keep the ripples from spinning when turning in flight.
                    // The face tracks the player independently of this surface.
                    if (!airborne)
                        dropRotation = Quaternion.RotateTowards(dropRotation,transform.rotation,
                            2400*bounce.Tempo*Mathf.Min(landed,dt));
                    transform.rotation = dropRotation;
                }
                if (!airborne) footHeight = transform.position.y-player.Feet.y;
            }
            // Transport the complete pose, including the head and both
            // feet, after the animation has set its unbanked frame.
            if (player && player.PoseUp!=Vector3.up)
            {
                var slope = Quaternion.FromToRotation(Vector3.up,player.PoseUp);
                var offset = transform.position-player.transform.position;
                transform.SetPositionAndRotation(player.PoseOrigin+slope*offset,slope*transform.rotation);
            }
            float gather = jumping ? weights[Character] : CharacterScale(weights[Character]);
            if (!player || !player.isActiveAndEnabled)
            {
                spin = default;
                spray.JetStream.Stop();
            }
            if (player && contact!=null)
                contact.Update(player,spray,properties,t,dt,Form==Character,jumping,launched,spin);
            if (spin.Amount>0)
            {
                var shape = properties.GetVector("_Shape");
                spin.center = transform.position+Vector3.up*(shape.w+shape.x*(1-shape.z));
            }
            if (dt>0) spray.Spin(Form==Character ? spin : default,player,dt);
            // A horizontal dash can take over at any point in the oscillation.
            float jet = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.72f,dashForm));
            float collapse = gather*gather;
            if (jumping)
            {
                if (airborne)
                {
                    float body = takeoff*takeoff;
                    float fill = Mathf.SmoothStep(0,1,(tuck-.25f)/.56f);
                    collapse = (1-Mathf.Sqrt(1-body*body))*(1-fill);
                }
                else collapse = Mathf.SmoothStep(0,1,(recovery-.08f)/.072f);
            }
            collapse *= 1-Mathf.SmoothStep(0,1,(dashForm-.04f)/.55f);
            tuck *= 1-jet;
            float plant = 0;
            bool showDrop = jumping && collapse<1;
            // Keep sampling the jump and dash surfaces for the wake and
            // the landing. Fill the rig before reducing the free surface,
            // otherwise the core would halve in size during the handoff.
            float whirl = Form==Character ? spin.Amount : 0;
            float foldDrop = Mathf.SmoothStep(0,1,(whirl-.48f)/.52f);
            float visibleCollapse = Mathf.Lerp(collapse,1-.71f*jet,foldDrop);
            // The motor already accepts movement on the first frame back
            // from the plain ball, before the skinned body has grown in.
            bool returning = Form==Character && flow.Active && !jumping && dashForm==0;
            if (showDrop || dashForm>0 || water.enabled || flow.Active)
            {
                // Match the rounded skin at handoff, then let waves travel
                // freely again once the character is inside the droplet.
                surface.Agitation = jumping ? motion*Mathf.Lerp(.2f,.57f,
                    Mathf.SmoothStep(0,1,(tuck-.68f)/.32f)) : motion;
                Vector3 lag = jumping ? -.36f*bounce.Fall*contact.Current : default;
                float clearance = airborne ? Mathf.Max(0,player.SoleY-player.TakeoffPoint.y) : 0;
                surface.Update(Form==Character ? Ball : Form,t,jumping ? bounce : null,
                               transform.InverseTransformVector(lag),dashForm,jumping ? jet : 1,clearance,returning,phase);
                if (showDrop && jet<1)
                {
                    // Follow the actual underside, including its air dimple,
                    // so the first contact is an annulus, never a floating ball.
                    float bottom = transform.position.y + surface.Mesh.bounds.min.y*(1-collapse);
                    if (airborne && flight<.238f)
                    {
                        float load = 1-Mathf.SmoothStep(0,1,(flight-.068f)/.17f);
                        float gap = Mathf.SmoothStep(launchGap,0,flight/.068f);
                        plant = Mathf.Max(0,bottom-player.TakeoffPoint.y-.012f-gap)*load;
                    }
                    else
                    {
                        float settle = Mathf.SmoothStep(0,1,(flight-.55f)/.34f);
                        float plane = airborne ? player.SoleY : player.Feet.y;
                        plant = (bottom-plane-.012f)*settle;
                    }
                    plant *= 1-jet*jet;
                }
                if (shed) spray.Shed(surface,transform,plant,player.Velocity,player.FloorY);
                if (airborne && bounce.Fall>.28f && jet<.05f)
                    spray.Trail(surface,transform,plant,bounce.Fall,player.Velocity,player.FloorY,dt);
                if (spray && dt>0)
                {
                    var world = transform.localToWorldMatrix;
                    if (visibleCollapse>0) world *= Matrix4x4.Scale(Vector3.one*(1-visibleCollapse));
                    if (rushing && phase<1)
                    {
                        var dashWorld = world;
                        dashWorld.m13 -= plant;
                        spray.Peel(surface,dashWorld,player.Velocity,player.FloorY,dt,phase);
                    }
                    spray.Emit(flow,surface.Vertices,world,dt);
                }
            }
            float skin = gather*(1-Mathf.SmoothStep(0,1,(dashForm-.46f)/.34f));
            if (whirl>0) skin = Mathf.Lerp(skin,1,spin.Rig);
            // Only the free drop is shifted to plant its underside. Follow
            // the chest back up as the standing body emerges from it.
            dropOffset = plant*(1-skin);
            if (player && contact!=null)
                contact.FloatArms(player,spray,properties,transform.position-Vector3.up*dropOffset,
                                  skin,jumping ? (1-jet)*(1-whirl) : 0,dt);
            if (player && dt>0 && Form==Character && player.DashExit-dt<WaterPlayer.DashSettleTime)
            {
                var center = Chest(transform.position);
                if (dashForm>0)
                    center = Vector3.Lerp(center,transform.TransformPoint(surface.DashCenter),jet*(1-whirl));
                center.y -= dropOffset;
                spray.DashSpray(center,player.FloorY,dt,player.DashExit);
            }
            tuck *= 1-whirl;
            water.enabled = (showDrop || dashForm>0 || Form!=Character || flow.Active) && visibleCollapse<1;
            FrameView(dt,elevation);

            properties.SetFloat("_Clock",t);
            properties.SetFloat("_Spray",0);
            properties.SetVector("_Spin",spin.Surface);
            // Turn the skinned surface clear before the two meshes meet.
            properties.SetFloat("_Phase",Blend*(1-Mathf.SmoothStep(0,1,(tuck-.36f)/.32f)));
            properties.SetFloat("_Filament",0);
            properties.SetFloat("_Spine",weights[Sword]+weights[Spear]);
            properties.SetFloat("_Surge",flow.Surge);
            properties.SetFloat("_Travel",flow.Travel);
            properties.SetFloat("_Contraction",visibleCollapse);
            properties.SetFloat("_Cascade",0);
            properties.SetFloat("_PlayerJump",jumping ? 1 : 0);
            properties.SetFloat("_JumpTuck",tuck);
            properties.SetFloat("_DashForm",dashForm*(1-whirl));
            properties.SetFloat("_FootHeight",plant);
            PlaceFace(showDrop || returning,airborne || returning,tuck,skin,jet*(1-whirl),plant,visibleCollapse);
            contact?.Brace(properties,spray.JetStream.Open*skin*(1-tuck)*(1-whirl),t,dt);
            spray.JetStream.Pour(player,spin,properties,transform.position,dt);
            water.SetPropertyBlock(properties);
            ShowCharacter(skin,footHeight);
            hints.SetVector("_MoveKeys",moveKeys);
            hints.SetFloat("_Spinning",spin.Turning && Form==Character ? 1 : 0);
            hints.SetFloat("_Pouring",spray.JetStream.Firing ? 1 : 0);
            hints.SetVector("_Control",new Vector4(spaceHeld || jumping ? 1 : 0,
                dashHeld || rushing ? 1 : 0,(float)hover,hidden ? 0 : 1));
            controls.SetPropertyBlock(hints);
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

        // Sample the full-size surface. Its temporary contraction only
        // overlaps the two body meshes, never the single pair of eyes.
        void PlaceFace(bool drop, bool airborne, float tuck, float skin, float jet, float plant, float collapse)
        {
            properties.SetVector("_FaceAnchor",Vector4.zero);
            // A manual change to the ball keeps the mouth and eyes on its
            // moving surface until the player shuts off the stream.
            if (player && Form==Ball && spray.JetStream.Open>0) drop = true;
            else if (!player || Form!=Character || (!drop && dashForm<=0)) return;

            Vector3 forward = player.transform.forward;
            float press = Mathf.SmoothStep(0,1,(-bounce.Stretch-.09f)/.45f);
            Vector3 point = transform.TransformPoint(surface.DashFace);
            float blend = 0;
            if (drop && jet<1)
            {
                var facing = transform.InverseTransformDirection(forward);
                var front = transform.TransformPoint(surface.DropFace(facing,press,jet));
                float floor = plant+surface.Mesh.bounds.min.y*collapse;
                front.y -= airborne ? Mathf.Max(0,floor) : floor;
                point = front;
                blend = Mathf.SmoothStep(0,1,(tuck-.29f)/.39f);
            }
            float load = Mathf.Max(1-skin,Mathf.Max(jet,blend));
            float pitch = Mathf.Lerp(Mathf.Lerp(19,40,press),27,jet)*Mathf.Deg2Rad;
            properties.SetVector("_FaceUp",Vector3.up*Mathf.Cos(pitch)-forward*Mathf.Sin(pitch));
            properties.SetVector("_FaceAnchor",new Vector4(point.x,point.y,point.z,load));
        }

        void ShowCharacter(float gather, float footHeight=0)
        {
            if (!character || !characterBody) return;
            // Let the animator enter its walking pose behind the falling water.
            bool pouring = spray && spray.JetStream.Open>0;
            bool active = Form==Character || gather>0 || dashForm>0 || pouring;
            if (character.activeSelf!=active) character.SetActive(active);
            // The body can disappear into the drop. Its two original face
            // submeshes still need the animator and the final head pose.
            characterBody.forceRenderingOff = active && gather<=0 && Form!=Character && !pouring;
            if (!active || characterBody.forceRenderingOff) return;

            properties.SetFloat("_Contraction",1-gather);
            properties.SetFloat("_Cascade",0);
            properties.SetFloat("_FootHeight",footHeight);
            properties.SetFloat("_Spine",0);
            // In play mode the head's current pose is available in LateUpdate.
            if (contact==null) ApplySkin();
        }

        void ApplySkin()
        {
            Vector3 center = transform.position;
            contact?.FaceFrame(properties,center);
            if (Form==Ball && spray && spray.JetStream.Open>0)
            {
                // On a plain ball the face recedes with the closing mouth.
                float size = Mathf.Max(Blend,Mathf.SmoothStep(0,1,spray.JetStream.Open/.73f));
                properties.SetVector("_FaceScale",properties.GetVector("_FaceScale")*size);
            }
            float handoff = properties.GetVector("_FaceAnchor").w;
            if (water && water.enabled && handoff>0 && (handoff<1 || spin.Turning))
            {
                // Two surfaces briefly meet. Use the very same head pose on
                // both sides, even if the Animator just switched to running.
                water.GetPropertyBlock(overlap);
                contact?.FaceFrame(overlap,center);
                overlap.SetVector("_Character",new Vector4(center.x,center.y,center.z,0));
                water.SetPropertyBlock(overlap);
            }
            properties.SetFloat("_Filament",0);
            // RollIceBody submeshes are the body, face inset and eyes.
            for (int i=0; i<3; i++)
            {
                properties.SetVector("_Character",new Vector4(center.x,center.y,center.z,i+1));
                characterBody.SetPropertyBlock(properties,i);
            }
            properties.SetVector("_Character",Vector4.zero);
        }

        void FollowPlayer(float dt, float elevation)
        {
            Vector3 target = transform.position;
            if (player && player.isActiveAndEnabled)
            {
                target = player.transform.position;
                // Let a jump rise in the frame, but follow an uphill landing
                // as the ground rises underneath us. Never look down into a gap.
                bool grounded = player.Grounded;
                float feet = grounded ? player.Feet.y : player.SoleY;
                if (!grounded && player.JumpProgress>=0 && player.JumpProgress<1 && feet>terrainHeight)
                    feet = Mathf.Min(feet,Mathf.Max(terrainHeight,player.FloorY));
                terrainHeight = feet;
            }
            target.y = targetHeight+terrainHeight+elevation;

            // Carry vertical velocity through changes of support. At close
            // zoom allow less horizontal lag so a dash stays in the frame.
            float scale = Mathf.Min(1,zoom);
            // Frame both ends of a sustained arc. Gate this by body
            // heading, not the spinning nozzle, to avoid a circling camera.
            bool pouring = player && spray && spray.JetStream.Firing && !spin.Turning;
            var shift = pouring ? player.transform.forward*(3.65f*scale) : Vector3.zero;
            lookAhead = Vector3.SmoothDamp(lookAhead,shift,ref lookVelocity,
                                           pouring ? .29f:.48f,11,dt);
            target += lookAhead;
            float panTime = .076f*scale;
            cameraTarget.x = Mathf.SmoothDamp(cameraTarget.x,target.x,ref cameraVelocity.x,panTime,Mathf.Infinity,dt);
            cameraTarget.z = Mathf.SmoothDamp(cameraTarget.z,target.z,ref cameraVelocity.z,panTime,Mathf.Infinity,dt);
            cameraTarget.y = Mathf.SmoothDamp(cameraTarget.y,target.y,ref cameraVelocity.y,.1f*(1+scale),25,dt);
        }

        // Roll a sphere over the course to round off sharp box and ridge edges.
        // Start above the highest terrain, even when the eye is inside a wall.
        static readonly RaycastHit[] cameraHits = new RaycastHit[16];
        static float Clearance(Vector3 eye, float radius, float margin)
        {
            const float height = 64;
            var start = eye+Vector3.up*(height+radius);
            // Lift the eye over ground, never up and down each tree.
            // The player outline remains readable through opaque trunks.
            int count = Physics.SphereCastNonAlloc(start,radius,Vector3.down,cameraHits,height+margin,
                                                  Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float nearest = height+margin;
            for (int i=0;i<count;i++)
            {
                ref var hit = ref cameraHits[i];
                if (hit.distance>=nearest || hit.collider is CharacterController ||
                    hit.collider.TryGetComponent<Rainforest>(out _)) continue;
                nearest = hit.distance;
            }
            return height+margin-nearest;
        }

        float CameraLift(Vector3 eye, float dt)
        {
            if (!player || !player.Course || !spray) return 0;
            float margin = view.nearClipPlane+.16f;
            float minimum = Clearance(eye,.65f,margin);
            if (dt<=0) return Mathf.Max(minimum,eyeLift);

            // Predict from the unraised eye so the correction cannot feed
            // back into the next frame. Include descents during a zoom.
            const float radius = 8;
            float goal = Clearance(eye,radius,margin+.34f);
            Vector3 travel = eye-view.transform.position;
            travel.y = Mathf.Min(0,travel.y+eyeLift);
            var ahead = Vector3.MoveTowards(travel*(.105f/dt),Vector3.zero,.25f);
            ahead = Vector3.ClampMagnitude(ahead,10);
            if (ahead.sqrMagnitude>.001f)
            {
                // Give the spring enough headroom to clear a ridge during
                // an uphill dash before the near plane forces a sudden lift.
                float headroom = Mathf.Min(1,ahead.magnitude*.18f);
                goal = Mathf.Max(goal,Clearance(eye+ahead,radius,margin+.1f+headroom));
            }
            float time = goal>eyeLift ? .11f : .22f;
            float lift = Mathf.SmoothDamp(eyeLift,goal,ref liftSpeed,time,Mathf.Infinity,dt);
            return Mathf.Max(minimum,lift);
        }

        void FrameView(float dt, float elevation)
        {
            // Leave damping velocities intact on paused and initialization frames.
            if (dt>0)
            {
                float yaw = Mathf.SmoothDampAngle(orbit.x,goalOrbit.x,ref orbitSpeed.x,.115f,180,dt);
                orbit.x = Mathf.DeltaAngle(0,yaw);
                orbit.y = Mathf.SmoothDamp(orbit.y,goalOrbit.y,ref orbitSpeed.y,.115f,115,dt);
                zoom = Mathf.SmoothDamp(zoom,goalZoom,ref zoomSpeed,.14f,2.2f,dt);
                FollowPlayer(dt,elevation);
            }
            // Rotate the offset with the camera to preserve off-centre framing.
            Quaternion turn = Quaternion.AngleAxis(orbit.x,Vector3.up)*Quaternion.AngleAxis(orbit.y,pitchAxis);
            Vector3 offset = turn*initialOffset;
            if (view.orthographic) view.orthographicSize = initialSize*zoom;
            else offset *= zoom;
            eyeLift = CameraLift(cameraTarget+offset,dt);
            if (eyeLift>.001f)
            {
                // Lift vertically without changing the chosen orbit or zoom.
                var raised = offset+Vector3.up*eyeLift;
                turn = Quaternion.FromToRotation(offset,raised)*turn;
                offset = raised;
            }
            view.transform.SetPositionAndRotation(cameraTarget + offset,turn*initialRotation);
        }
    }
}
