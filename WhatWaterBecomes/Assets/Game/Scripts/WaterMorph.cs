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
        [UnityEngine.Serialization.FormerlySerializedAs("response")]
        [SerializeField, Range(.1f,2f)] float duration = .7f;
        // Ease in and brake to a stop. Keep the peak just past halfway
        // so water still gathers faster than it spreads.
        [SerializeField] AnimationCurve progress = new AnimationCurve(
            new Keyframe(0,0,0,0), new Keyframe(.55f,.5f,1.53f,1.53f), new Keyframe(1,1,0,0));
        [SerializeField, Range(0,2)] float motion = 1;

        public int Form { get; private set; } = Ball;
        public float Blend => 1 - weights[Ball];

        readonly float[] previous = new float[Count+1];
        readonly float[] weights = new float[Count+1];
        LiquidSurface surface;
        LakeAudio sound;
        MeshRenderer water, spray;
        LineRenderer filament;
        MaterialPropertyBlock properties;
        Vector3 anchor;
        Vector2 orbit, goalOrbit, lastPointer;
        float simulationTime, zoom, goalZoom, framing;
        int hover;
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
            for (int i=1; i<=Count; i++) weights[i] = i==Ball ? 1 : 0;
            sound = new LakeAudio(gameObject);
            surface.EnableSplash();
            var droplets = new GameObject("Breaking water");
            droplets.transform.SetParent(transform,false);
            droplets.AddComponent<MeshFilter>().sharedMesh = surface.Splash.Mesh;
            spray = droplets.AddComponent<MeshRenderer>();
            spray.sharedMaterial = water.sharedMaterial;
            spray.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
            sound?.Dispose();
            sound = null;
            if (filament) Destroy(filament.gameObject);
            if (spray) Destroy(spray.gameObject);
            if (surface == null) return;
            if (surface.Splash != null) Destroy(surface.Splash.Mesh);
            GetComponent<MeshFilter>().sharedMesh = null;
            if (Application.IsPlaying(gameObject)) Destroy(surface.Mesh);
            else DestroyImmediate(surface.Mesh);
            surface = null;
        }

        public void SelectForm(int number)
        {
            if (number < 1 || number > Count || number == Form) return;
            Form = number;
            if (surface == null) return;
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
            float scale = Mathf.Max(.01f,Mathf.Min(Screen.width/640f,Mathf.Max(.68f,Screen.height/900f)));
            Vector2 size = new Vector2(Screen.width,Screen.height)/scale;
            Vector2 pos = pixel/scale;
            Vector2 tool = pos - size + new Vector2(52,51);
            if (tool.sqrMagnitude <= 22*22) return 10;
            tool.x += 54;
            if (tool.sqrMagnitude <= 22*22) return 11;
            float x = pos.x - size.x*.5f;
            int slot = Mathf.RoundToInt(x/65);
            if (Mathf.Abs(slot)>4) return 0;
            float dx = Mathf.Max(0,Mathf.Abs(x-slot*65)-16);
            float dy = Mathf.Max(0,Mathf.Abs(pos.y-60)-22);
            return dx*dx+dy*dy <= 13*13 ? slot+5 : 0;
        }

        void ReadControls()
        {
            var keys = Keyboard.current;
            if (keys != null)
            {
#if UNITY_STANDALONE && !UNITY_EDITOR
                if (keys.escapeKey.wasPressedThisFrame) Application.Quit();
#endif
                for (int i=0; i<Count; i++)
                    if (keys[Key.Digit1+i].wasPressedThisFrame || keys[Key.Numpad1+i].wasPressedThisFrame)
                        SelectForm(i+1);
                if (keys.mKey.wasPressedThisFrame) sound.Muted = !sound.Muted;
                if (keys.hKey.wasPressedThisFrame) hidden = !hidden;
                if (keys.rKey.wasPressedThisFrame) ResetView();
            }

            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 pointer = mouse.position.ReadValue();
            hover = hidden ? 0 : HitTest(pointer);
            if (mouse.leftButton.wasPressedThisFrame)
            {
                lastPointer = pointer;
                dragging = hover == 0;
                if (hover == 10) sound.Muted = !sound.Muted;
                else if (hover == 11) ResetView();
                else if (hover != 0) SelectForm(hover);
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
            if (mouse.rightButton.wasPressedThisFrame && hover == 0 && !dragging)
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
            for (int i=1; i<=Count; i++)
                weights[i] = Mathf.Lerp(previous[i],i==Form ? 1 : 0,reach);

            float free = motion*weights[Ball];
            float lift = free*(.84f*Mathf.Sin(t*1.48f)+.16f*Mathf.Sin(t*2.47f));
            float tilt = 0, fullHeight = 0;
            for (int i=1; i<=Count; i++)
            {
                if (i!=Ball) tilt += weights[i]*Tilt[i];
                fullHeight += weights[i]*Frame[i];
            }
            tilt *= Mathf.Lerp(.39f,1,Mathf.InverseLerp(.55f,1.28f,view.aspect));
            float lean = .36f*free*Mathf.Sin(t*.85f);
            transform.rotation = Quaternion.Euler(0,0,-tilt+lean) *
                                 Quaternion.Euler(0,free*3.5f*Mathf.Sin(t*.91f)+Blend*8,0);
            transform.position = anchor + Vector3.up*(.0065f*lift*fullHeight);
            surface.Agitation = motion;
            surface.Splash.World = transform.localToWorldMatrix;
            surface.Update(Form,t);
            FrameView(dt,fullHeight);

            spray.enabled = surface.Splash.Visible;
            properties.SetFloat("_Clock",t);
            if (spray.enabled)
            {
                properties.SetFloat("_Spray",1);
                spray.SetPropertyBlock(properties);
            }
            properties.SetFloat("_Spray",0);
            properties.SetFloat("_Phase",Blend);
            properties.SetFloat("_Filament",0);
            properties.SetFloat("_Spine",weights[Sword]+weights[Spear]);
            properties.SetFloat("_Surge",flow.Surge);
            properties.SetFloat("_Travel",flow.Travel);
            water.SetPropertyBlock(properties);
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

        void FrameView(float dt, float height)
        {
            float gain = 1-Mathf.Exp(-dt*15);
            orbit.x = Mathf.DeltaAngle(0,orbit.x+Mathf.DeltaAngle(orbit.x,goalOrbit.x)*gain);
            orbit.y = Mathf.Lerp(orbit.y,goalOrbit.y,gain);
            zoom = Mathf.Lerp(zoom,goalZoom,1-Mathf.Exp(-dt*10));
            Quaternion rotation = Quaternion.Euler(orbit.y,orbit.x,0);
            float tan = Mathf.Tan(view.fieldOfView*.5f*Mathf.Deg2Rad);
            float fit = surface.FitDistance(Quaternion.Inverse(rotation)*transform.rotation,tan,view.aspect);
            // Which point is outermost changes quickly along a breaking rim.
            // Follow the fitted distance smoothly without lagging wheel input.
            // Frame the breaking wave, then stay with the body. Detached
            // fragments are free to fly past the edges of the view.
            float p = surface.Flow.Phase;
            float burst = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.24f,.56f,p)) *
                          (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.68f,1,p)));
            float span = Mathf.Max(height,Mathf.Lerp(height,10.25f,burst));
            float target = Mathf.Max(span*.5f/tan,fit);
            framing = framing>0 ? Mathf.Lerp(framing,target,1-Mathf.Exp(-dt*22)) : target;
            framing = Mathf.Max(framing,.925f*fit);
            float distance = framing*zoom;
            Vector3 offset = new Vector3(0,-.083f*tan*distance,-distance);
            view.transform.SetPositionAndRotation(anchor + rotation*offset,rotation);
        }
    }
}
