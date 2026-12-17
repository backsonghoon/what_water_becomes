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
        LakeAudio sound;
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
        float lastFlight = -1, takeoff, poolAge = -1;
        const float PourStart = .54f;
        const int NoHit = -1;
        int hover = NoHit;
        bool viewInitialized, dragging, hidden;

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
            Form = character && characterBody ? Character : Ball;
            for (int i=0; i<Count; i++) weights[i] = i==Form ? 1 : 0;
            water.enabled = Form!=Character;
            sound = new LakeAudio(gameObject);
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
            if (Application.IsPlaying(gameObject) && sound!=null)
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
            sound?.Dispose();
            sound = null;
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

        public void SelectForm(int number)
        {
            if (number < 0 || number >= Count || number == Form) return;
            if (number == Character && (!character || !characterBody)) return;
            Form = number;
            if (surface == null) return;
            if (spray) spray.Begin();
            surface.BeginWave(simulationTime);
            System.Array.Copy(weights,previous,weights.Length);
            sound?.Shift(number != Ball);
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

        void Update()
        {
            if (!Application.IsPlaying(gameObject) || surface == null) return;
            ReadControls();
            float dt = Mathf.Min(Time.deltaTime,.08f);
            if (player && player.isActiveAndEnabled && dt>0) player.Step(view,Form==Character,dt);
            Advance(dt);
        }

        // Keep the pointer bounds in sync with the vector shapes in KeyHints.hlsl.
        static int HitTest(Vector2 pixel)
        {
            float scale = Mathf.Max(.01f,Mathf.Min(Screen.width/700f,Mathf.Max(.68f,Screen.height/900f)));
            Vector2 size = new Vector2(Screen.width,Screen.height)/scale;
            Vector2 pos = pixel/scale;
            Vector2 tool = pos - size + new Vector2(52,51);
            if (tool.sqrMagnitude <= 22*22) return 10;
            tool.x += 54;
            if (tool.sqrMagnitude <= 22*22) return 11;
            float x = pos.x - size.x*.5f;
            int slot = Mathf.FloorToInt(x/65+5);
            if (slot<0 || slot>=Count) return NoHit;
            float dx = Mathf.Max(0,Mathf.Abs(x-(slot-4.5f)*65)-16);
            float dy = Mathf.Max(0,Mathf.Abs(pos.y-60)-22);
            return dx*dx+dy*dy <= 13*13 ? (slot+1)%Count : NoHit;
        }

        void ReadControls()
        {
            var keys = Keyboard.current;
            if (keys != null)
            {
#if UNITY_STANDALONE && !UNITY_EDITOR
                if (keys.escapeKey.wasPressedThisFrame) Application.Quit();
#endif
                for (int i=0; i<Count-1; i++)
                    if (keys[Key.Digit1+i].wasPressedThisFrame || keys[Key.Numpad1+i].wasPressedThisFrame)
                        SelectForm(i+1);
                if (keys.digit0Key.wasPressedThisFrame || keys.numpad0Key.wasPressedThisFrame)
                    SelectForm(Ball);
                if (keys.mKey.wasPressedThisFrame) sound.Muted = !sound.Muted;
                if (keys.hKey.wasPressedThisFrame) hidden = !hidden;
                if (keys.rKey.wasPressedThisFrame) ResetView();
            }

            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 pointer = mouse.position.ReadValue();
            hover = hidden ? NoHit : HitTest(pointer);
            if (mouse.leftButton.wasPressedThisFrame)
            {
                lastPointer = pointer;
                dragging = hover == NoHit;
                if (hover == 10) sound.Muted = !sound.Muted;
                else if (hover == 11) ResetView();
                else if (hover != NoHit) SelectForm(hover);
            }
            // Some pointing devices report position without a matching raw delta.
            // Include the last movement when the button is released between frames.
            if (dragging)
            {
                var delta = (pointer-lastPointer) * (195f/Mathf.Max(Screen.height,1));
                lastPointer = pointer;
                Orbit(-delta.x,-delta.y);
                dragging = mouse.leftButton.isPressed;
            }
            // Step around the subject on a secondary click, including trackpad taps.
            if (mouse.rightButton.wasPressedThisFrame && hover == NoHit && !dragging)
            {
                Vector2 offset = pointer - .5f * new Vector2(Screen.width, Screen.height);
                if (Mathf.Abs(offset.x) > Mathf.Abs(offset.y))
                    Orbit(-45 * Mathf.Sign(offset.x), 0);
                else if (offset.y != 0)
                    Orbit(0, 30 * Mathf.Sign(offset.y));
            }
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0)
            {
                float steps = Mathf.Abs(wheel) >= 120 ? wheel/120f : Mathf.Clamp(wheel,-3,3);
                goalZoom = Mathf.Clamp(goalZoom*Mathf.Exp(-steps*.09f),.48f,2.1f);
            }
        }

        static float CharacterScale(float weight) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,.98f,weight));

        void Advance(float dt)
        {
            simulationTime += dt;
            float t = simulationTime;
            float flight = Form==Character && player && player.isActiveAndEnabled ? player.JumpProgress : -1;
            float landed = flight>=0 ? player.LandingAge : -1;
            bool jumping = flight>=0 && landed<LiquidSurface.RecoveryTime;
            // A second jump may start while the water is still gathering.
            bool launched = jumping && flight<1 && (lastFlight<0 || flight<lastFlight);
            if (launched) takeoff = lastFlight<0 ? CharacterScale(weights[Character]) : weights[Character];
            if (!jumping) poolAge = -1;
            if (jumping && lastFlight<PourStart && flight>=PourStart && flight<1)
                spray.Shed(player.GroundPoint,transform.position.y-player.GroundPoint.y,player.Velocity);
            lastFlight = jumping ? flight : -1;
            var flow = surface.Flow;
            flow.Advance(jumping ? duration : dt,duration,progress);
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
            float pour = 0, footHeight = 0;
            float cascadeAge = landed;
            Vector3 foot = default;
            if (jumping)
            {
                // Keep the input slot on the player. Only the visible weights
                // change, so a manual selection can still interrupt the jump.
                // One easing per transition. The core fills while the arms
                // retract, and the returning body rises through the column.
                float form = landed<0 ? takeoff*(1-Mathf.SmoothStep(0,1,(flight-.015f)/.23f)) :
                    Mathf.SmoothStep(0,1,Mathf.InverseLerp(.062f,LiquidSurface.RecoveryTime,landed));
                weights[Character] = form;
                weights[Ball] = 1-form;
                pour = Mathf.SmoothStep(0,1,Mathf.InverseLerp(PourStart,.875f,flight));
                Vector3 point = player.GroundPoint;
                point.y += LiquidSurface.LeadingHeight(flight);
                if (landed>=0)
                {
                    if (landed==0 && dt>0)
                    {
                        spray.Impact(point);
                        sound.Shift(false);
                    }
                    // Leave the burst at contact while the pool follows the
                    // feet as they emerge, including during a running jump.
                    footHeight = transform.position.y-point.y;
                    var feet = transform.position - Vector3.up*footHeight;
                    point = Vector3.Lerp(point,feet,Mathf.SmoothStep(0,1,(landed-.038f)/.19f));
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
            float collapse = gather*gather;
            if (jumping) collapse = (1-Mathf.Sqrt(1-collapse*collapse))*(1-pour);
            if (jumping || water.enabled || flow.Active)
            {
                surface.Agitation = motion;
                // Let the tail trail behind a running jump. The core and its
                // peeling side streams share this curve in their own spaces.
                Vector3 lag = pour>0 ? -.91f*contact.Current*(1-Mathf.SmoothStep(0,1,cascadeAge/.19f)) : default;
                surface.Update(Form==Character ? Ball : Form,t,pour,foot,cascadeAge,jumping ? flight : -1,
                               transform.InverseTransformVector(lag));
                if (pour>0 && spray)
                    spray.Pour(transform.TransformPoint(foot),surface.Mesh.bounds.size.y,pour,lag);
                if (spray && dt>0)
                {
                    var world = transform.localToWorldMatrix;
                    if (collapse>0) world *= Matrix4x4.Scale(Vector3.one*(1-collapse));
                    spray.Emit(flow,surface.Vertices,world,dt);
                }
            }
            water.enabled = jumping || Form!=Character || flow.Active;
            FrameView(dt,elevation);

            properties.SetFloat("_Clock",t);
            properties.SetFloat("_Spray",0);
            properties.SetFloat("_Phase",Blend);
            properties.SetFloat("_Filament",0);
            properties.SetFloat("_Spine",weights[Sword]+weights[Spear]);
            properties.SetFloat("_Surge",flow.Surge);
            properties.SetFloat("_Travel",flow.Travel);
            properties.SetFloat("_Contraction",collapse);
            properties.SetFloat("_Cascade",pour);
            properties.SetFloat("_PlayerJump",jumping ? 1 : 0);
            water.SetPropertyBlock(properties);
            ShowCharacter(gather,footHeight);
            properties.SetVector("_Control",new Vector4(Form,hover,sound.Muted ? 1 : 0,hidden ? 0 : 1));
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
            bool active = gather>0 || lastFlight>=0;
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
