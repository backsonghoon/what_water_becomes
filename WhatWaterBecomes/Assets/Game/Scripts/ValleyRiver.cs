using UnityEngine;

namespace WhatWaterBecomes
{
    // The current flows even without a character. Only the high-detail
    // sampling window follows the observer. Contacts feed the water body.
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
    public sealed class ValleyRiver : MonoBehaviour
    {
        public const float Gravity = 26;

        [Min(.72f)] public float spacing = .75f;
        public MeshCollider[] terrain;
        public Material foamMaterial;
        public AudioClip creek;

        WaterTerrain bed;
        RiverFlow flow;
        WaterWake wake;
        Runoff runoff;

        // Net change of stored lake volume (m³). Below zero while a jump
        // carries a little of the original lake into the air or onto land.
        public double AddedVolume => flow==null ? 0 : flow.AddedVolume-runoff.ReturnedToLand;
        RiverFoam foam;
        LakeSurface surface;
        public Mesh Channel { get; private set; }
        AudioSource stream;
        float streamVolume, interval;
        WaterPlayer focus;

        void Awake() => Initialize();

        void Initialize()
        {
            if (flow!=null) return;
            var mesh = GetComponent<MeshFilter>().sharedMesh;
            Channel = mesh;
            var v = mesh.vertices;
            var data = new System.Collections.Generic.List<Vector4>(mesh.vertexCount);
            mesh.GetUVs(0,data);
            var uv = data.ToArray();
            var ground = new RunoffGrid(this);
            bed = new WaterTerrain(this,mesh,v,uv,ref ground);
            flow = new RiverFlow(this,bed,v,uv,ref ground);
            runoff = new Runoff(this,ground);
            wake = new WaterWake(bed,flow,GetComponent<MeshRenderer>(),runoff);
            if (foamMaterial) foam = new RiverFoam(this,bed,flow,v);
            surface = new LakeSurface(this,v,uv);
            if (creek)
            {
                stream = gameObject.AddComponent<AudioSource>();
                stream.clip = creek;
                stream.loop = true;
                stream.volume = 0;
                stream.playOnAwake = false;
                stream.Play();
            }
        }

        internal WaterWake Attach(WaterSplash source, WaterPlayer observer)
        {
            Initialize();
            focus = observer;
            wake.Connect(source);
            return wake;
        }

        // Sample at the foot (world space). Report the same moving free
        // surface and horizontal current used by wakes and the wet material.
        public bool SampleWater(Vector3 foot,out float level,out Vector3 current)
        {
            level = 0;
            current = Vector3.zero;
            if (wake==null) return false;
            if (!wake.Lake(foot,out level)) return runoff.Sample(foot,out level,out current);
            var v = flow.current[bed.Read(foot).node];
            current = new Vector3(v.x,0,v.y);
            return true;
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(.1f,Time.deltaTime);
            if (dt<=0) return;
            var center = focus ? focus.transform.position : transform.position;
            surface.Follow(center);
            wake.Contact(focus,dt);
            runoff.Advance(dt,center,wake);
            flow.Advance(dt,focus);
            runoff.Shape(bed);
            foam?.Advance(dt,center);
            if (stream) Listen(center,dt);
            wake.Advance(dt,center);
            surface.Publish();
            runoff.Publish();
        }

        // Attenuate around the focus of the chase camera. A jump should
        // not toggle the ambience, so sample nearby water at a low rate.
        void Listen(Vector3 center,float dt)
        {
            interval -= dt;
            if (interval<=0)
            {
                interval += .12f;
                float loudness = 0;
                for (int z=-2;z<=2;z++)
                for (int x=-2;x<=2;x++)
                {
                    var p = center+new Vector3(x*3,0,z*3);
                    var sample = bed.Read(p);
                    if (sample.mm==0) continue;
                    var velocity = flow.current[sample.node];
                    p.y = bed.Level(sample);
                    float speed = Mathf.Sqrt(velocity.x*velocity.x+velocity.y*velocity.y);
                    float source = (.071f+.07f*speed)/(1+.042f*(p-center).sqrMagnitude);
                    loudness = Mathf.Max(loudness,source);
                }
                streamVolume = loudness<.014f ? 0:loudness;
            }
            stream.volume = Mathf.Lerp(stream.volume,streamVolume,1-Mathf.Exp(-dt*4));
        }

        void OnDestroy()
        {
            if (stream) Destroy(stream);
            surface?.Dispose();
            foam?.Dispose();
            wake?.Dispose();
            runoff?.Dispose();
            flow?.Dispose();
            bed.Dispose();
        }
    }
}
