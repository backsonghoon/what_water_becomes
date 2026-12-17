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
        [SerializeField] GameObject character;
        [SerializeField] SkinnedMeshRenderer characterBody;
        [UnityEngine.Serialization.FormerlySerializedAs("response")]
        [SerializeField, Range(.1f,2f)] float duration = .7f;
        // Ease in and brake to a stop. Keep the peak just past halfway
        // so water still gathers faster than it spreads.
        [SerializeField] AnimationCurve progress = new AnimationCurve(
            new Keyframe(0,0,0,0), new Keyframe(.55f,.5f,1.53f,1.53f), new Keyframe(1,1,0,0));
        [SerializeField, Range(0,2)] float motion = 1;

        public int Form { get; private set; } = Ball;
        public float Blend => 1 - weights[Ball];

        readonly float[] previous = new float[Count];
        readonly float[] weights = new float[Count];
        LiquidSurface surface;
        LakeAudio sound;
        MeshRenderer water;
        WaterSplash spray;
        LineRenderer filament;
        MaterialPropertyBlock properties;
        Vector3 anchor;
        Vector2 orbit, goalOrbit, lastPointer;
        float simulationTime, zoom, goalZoom, framing;
        const int NoHit = -1;
        int hover = NoHit;
        bool dragging, hidden;

        void OnEnable()
        {
            if (!view || !controls) return;
            surface = new LiquidSurface();
            GetComponent<MeshFilter>().sharedMesh = surface.Mesh;
            water = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
            if (!Application.IsPlaying(gameObject)) return;

            anchor = transform.position;
            simulationTime = framing = 0;
            orbit = goalOrbit = Vector2.zero;
            zoom = goalZoom = 1;
            Form = Ball;
            for (int i=0; i<Count; i++) weights[i] = i==Ball ? 1 : 0;
            sound = new LakeAudio(gameObject);
            spray = WaterSplash.Create(water);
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
            if (Application.IsPlaying(gameObject))
            {
                if (character) character.SetActive(false);
                if (water) water.enabled = true;
            }
            sound?.Dispose();
            sound = null;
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

        public void Orbit(float horizontalDegrees, float verticalDegrees)
        {
            goalOrbit.x = Mathf.DeltaAngle(0,goalOrbit.x + horizontalDegrees);
            goalOrbit.y = Mathf.Clamp(goalOrbit.y + verticalDegrees,-86,86);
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
            Advance(Mathf.Min(Time.deltaTime,.08f));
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
                    SelectForm(Character);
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

        void Advance(float dt)
        {
            simulationTime += dt;
            float t = simulationTime;
            var flow = surface.Flow;
            flow.Advance(dt,duration,progress);
            float reach = flow.Reach;
            for (int i=0; i<Count; i++)
                weights[i] = Mathf.Lerp(previous[i],i==Form ? 1 : 0,reach);

            float free = motion*weights[Ball];
            float lift = free*(.84f*Mathf.Sin(t*1.48f)+.16f*Mathf.Sin(t*2.47f));
            float tilt = 0, fullHeight = 0;
            for (int i=0; i<Count; i++)
            {
                if (i!=Ball) tilt += weights[i]*Tilt[i];
                fullHeight += weights[i]*Frame[i];
            }
            tilt *= Mathf.Lerp(.39f,1,Mathf.InverseLerp(.55f,1.28f,view.aspect));
            float lean = .36f*free*Mathf.Sin(t*.85f);
            transform.rotation = Quaternion.Euler(0,0,-tilt+lean) *
                                 Quaternion.Euler(0,free*3.5f*Mathf.Sin(t*.91f)+Blend*8,0);
            transform.position = anchor + Vector3.up*(.0065f*lift*fullHeight);

            // The rig has different topology. Draw it out of the wave's core
            // while retaining the unscaled surface for an interrupted morph.
            float gather = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,.98f,weights[Character]));
            float collapse = gather*gather;
            if (water.enabled || flow.Active)
            {
                surface.Agitation = motion;
                surface.Update(Form==Character ? Ball : Form,t);
                if (spray && dt>0)
                {
                    var world = transform.localToWorldMatrix;
                    if (collapse>0) world *= Matrix4x4.Scale(Vector3.one*(1-collapse));
                    spray.Emit(flow,surface.Vertices,world,dt);
                }
            }
            water.enabled = Form!=Character || flow.Active;
            FrameView(dt,fullHeight,gather);

            properties.SetFloat("_Clock",t);
            properties.SetFloat("_Spray",0);
            properties.SetFloat("_Phase",Blend);
            properties.SetFloat("_Filament",0);
            properties.SetFloat("_Spine",weights[Sword]+weights[Spear]);
            properties.SetFloat("_Surge",flow.Surge);
            properties.SetFloat("_Travel",flow.Travel);
            properties.SetFloat("_Contraction",collapse);
            water.SetPropertyBlock(properties);
            ShowCharacter(gather);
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

        void ShowCharacter(float gather)
        {
            if (!character) return;
            bool visible = gather>0;
            if (character.activeSelf!=visible) character.SetActive(visible);
            if (!visible) return;

            properties.SetFloat("_Contraction",1-gather);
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

        void FrameView(float dt, float height, float gather)
        {
            float gain = 1-Mathf.Exp(-dt*15);
            orbit.x = Mathf.DeltaAngle(0,orbit.x+Mathf.DeltaAngle(orbit.x,goalOrbit.x)*gain);
            orbit.y = Mathf.Lerp(orbit.y,goalOrbit.y,gain);
            zoom = Mathf.Lerp(zoom,goalZoom,1-Mathf.Exp(-dt*10));
            Quaternion rotation = Quaternion.Euler(orbit.y,orbit.x,0);
            float tan = Mathf.Tan(view.fieldOfView*.5f*Mathf.Deg2Rad);
            float fit = water.enabled ? surface.FitDistance(Quaternion.Inverse(rotation)*transform.rotation,tan,view.aspect) : 0;
            // Allow for the outstretched hands throughout the idle loop, even
            // on narrow screens. A fixed envelope keeps breathing off the camera.
            float horizontal = 1/(tan*view.aspect*.86f);
            fit = Mathf.Max(fit,1.68f*gather*Mathf.Sqrt(1+horizontal*horizontal));
            // Which point is outermost changes quickly along a breaking rim.
            // Follow the fitted distance smoothly without lagging wheel input.
            // Frame the breaking wave, then stay with the body. Detached
            // fragments are free to fly past the edges of the view.
            float p = surface.Flow.Phase;
            float burst = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.095f,.49f,p)) *
                          (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.67f,1,p)));
            float span = Mathf.Max(height,Mathf.Lerp(height,11.3f,burst));
            float target = Mathf.Max(span*.5f/tan,fit);
            framing = framing>0 ? Mathf.Lerp(framing,target,1-Mathf.Exp(-dt*22)) : target;
            framing = Mathf.Max(framing,.925f*fit);
            float distance = framing*zoom;
            Vector3 offset = new Vector3(0,-.083f*tan*distance,-distance);
            view.transform.SetPositionAndRotation(anchor + rotation*offset,rotation);
        }
    }
}
