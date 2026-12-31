using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class Rainforest : MonoBehaviour
    {
        public RainforestLayout layout;
        public Transform player;
        public Material foliage, atmosphere;
        public AudioSource rain;
        [Min(15)] public float weatherPeriod = 82;
        [Range(0,1)] public float rainVolume = .34f;

        static readonly int WorldToHabitat = Shader.PropertyToID("_WorldToHabitat");
        static readonly int Weather = Shader.PropertyToID("_RainforestWeather");
        static readonly int Focus = Shader.PropertyToID("_RainforestFocus");
        readonly Plane[] planes = new Plane[6];
        readonly Matrix4x4[] batch = new Matrix4x4[500];
        readonly Matrix4x4[] distant = new Matrix4x4[500];
        Matrix4x4[][] placements;
        RainforestLayout built;
        Matrix4x4 frame, habitatMatrix;

        public float Intensity { get; private set; }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Draw;
            Update();
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Draw;
            Shader.SetGlobalVector(Weather,Vector4.zero);
            Shader.SetGlobalVector(Focus,Vector4.zero);
            placements = null;
            built = null;
        }

        void Update()
        {
            // Keep the first view in light rain. The heaviest shower lasts
            // a few seconds; drops continue to fall from the dripping canopy.
            bool playing = Application.IsPlaying(gameObject);
            float t = playing ? Time.timeSinceLevelLoad : 0;
            float phase = (t/Mathf.Max(15,weatherPeriod)+.19f)*2*Mathf.PI;
            float storm = .5f-.5f*Mathf.Cos(phase);
            Intensity = Mathf.SmoothStep(.16f,1,storm);
            float gust = Mathf.Sin(t*.63f)+.38f*Mathf.Sin(t*1.71f);
            Shader.SetGlobalVector(Weather,new Vector4(Intensity,gust,t,1));
            if (rain && playing) rain.volume = rainVolume*(.38f+.62f*Intensity);
        }

        void Prepare()
        {
            built = layout;
            frame = transform.localToWorldMatrix;
            var size = layout.groundSize;
            var scale = new Vector3(1/Mathf.Max(1,size.x),1,1/Mathf.Max(1,size.y));
            habitatMatrix = Matrix4x4.Scale(scale)*transform.worldToLocalMatrix;
            placements = new Matrix4x4[layout.stands.Length][];
            for (int j=0;j<placements.Length;j++)
            {
                var sites = layout.stands[j].sites;
                var matrices = placements[j] = new Matrix4x4[sites.Length];
                for (int i=0;i<sites.Length;i++)
                {
                    Vector4 s = sites[i];
                    var spin = Quaternion.AngleAxis(s.x*37.1f+s.z*71.3f,Vector3.up);
                    matrices[i] = frame*Matrix4x4.TRS(s,spin,Vector3.one*s.w);
                }
            }
        }

        static RenderParams Parameters(Camera camera,Material surface) => new RenderParams(surface)
        {
            camera = camera, shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false, lightProbeUsage = LightProbeUsage.Off,
            reflectionProbeUsage = ReflectionProbeUsage.Off
        };

        // Each camera sees the same forest, including in Edit mode. Cull
        // before submission: URP otherwise tests an entire batch as a unit.
        void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (!layout || !foliage || !atmosphere || !player || layout.stands==null ||
                camera.cameraType==CameraType.Preview || camera.cameraType==CameraType.Reflection ||
                (camera.cullingMask & (1<<gameObject.layer))==0) return;

            if (built!=layout || frame!=transform.localToWorldMatrix) Prepare();
            Vector3 center = player.position+Vector3.up;
            if (camera.cameraType!=CameraType.Game)
            {
                var eye = camera.transform;
                center = eye.position+eye.forward*Mathf.Clamp(eye.position.y/Mathf.Max(.2f,-eye.forward.y),8,80);
            }
            Shader.SetGlobalMatrix(WorldToHabitat,habitatMatrix);
            Shader.SetGlobalVector(Focus,center);
            GeometryUtility.CalculateFrustumPlanes(camera,planes);

            var draw = Parameters(camera,foliage);
            bool instanced = SystemInfo.supportsInstancing && foliage.enableInstancing;
            for (int j=0;j<layout.stands.Length;j++)
            {
                var stand = layout.stands[j];
                var mesh = stand.plant;
                if (!mesh) continue;
                int count = 0, farCount = 0;
                bool lod = mesh.subMeshCount>1;
                float detail = stand.range>60 ? 24:18;
                if (Application.isMobilePlatform) detail *= .75f;
                var matrices = placements[j];
                float range2 = stand.range*stand.range;
                var bounds = mesh.bounds;
                float radius = bounds.extents.magnitude;
                for (int i=0;i<matrices.Length;i++)
                {
                    ref var m = ref matrices[i];
                    float dx = m.m03-center.x, dz = m.m23-center.z;
                    float distance2 = dx*dx+dz*dz;
                    if (distance2>range2) continue;
                    var p = m.MultiplyPoint3x4(bounds.center);
                    float r = radius*stand.sites[i].w;
                    if (planes[0].GetDistanceToPoint(p)<-r || planes[1].GetDistanceToPoint(p)<-r ||
                        planes[2].GetDistanceToPoint(p)<-r || planes[3].GetDistanceToPoint(p)<-r ||
                        planes[4].GetDistanceToPoint(p)<-r) continue;
                    bool far = lod && distance2>detail*detail;
                    if (!instanced)
                    {
                        Graphics.RenderMesh(draw,mesh,far ? 1:0,m);
                        continue;
                    }
                    if (far)
                    {
                        distant[farCount++] = m;
                        if (farCount==distant.Length)
                        {
                            Graphics.RenderMeshInstanced(draw,mesh,1,distant,farCount);
                            farCount = 0;
                        }
                        continue;
                    }
                    batch[count++] = m;
                    if (count<batch.Length) continue;
                    Graphics.RenderMeshInstanced(draw,mesh,0,batch,count);
                    count = 0;
                }
                if (farCount>0) Graphics.RenderMeshInstanced(draw,mesh,1,distant,farCount);
                if (count>0) Graphics.RenderMeshInstanced(draw,mesh,0,batch,count);
            }

            var effects = Parameters(camera,atmosphere);
            // The local volume follows the player. Its particles wrap in
            // world space so a fast dash never tows rain or fog behind it.
            var volume = Matrix4x4.TRS(center,transform.rotation,Vector3.one);
            Graphics.RenderMesh(effects,layout.mist,0,volume);
            Graphics.RenderMesh(effects,layout.rainfall,0,volume);
            Graphics.RenderMesh(effects,layout.wildlife,0,volume);
        }
    }
}
