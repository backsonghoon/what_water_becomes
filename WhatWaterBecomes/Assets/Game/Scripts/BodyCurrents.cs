using System.Collections.Generic;
using UnityEngine;

namespace WhatWaterBecomes
{
    // Cross sections of the water leaving the body. Old sections keep their
    // launch position and momentum, even if the player turns or jumps.
    internal sealed class BodyCurrents : System.IDisposable
    {
        struct Source
        {
            public Vector3 position, forward, slosh;
            public float strength, time;
            public int tick;
        }

        readonly struct Stream
        {
            public readonly float side, height, width, depth, life, lift;
            public Stream(float side, float height, float width, float depth, float life, float lift)
            {
                this.side = side;
                this.height = height;
                this.width = width;
                this.depth = depth;
                this.life = life;
                this.lift = lift;
            }
        }

        // Broad back, curling tip, shoulders and two thinner wrist streams.
        static readonly Stream[] Streams = {
            new(0,1.19f,.53f,.54f,.46f,1.72f), new(.03f,1.72f,.265f,.22f,.38f,2.12f),
            new(-.53f,1.28f,.29f,.33f,.36f,1.13f), new(.53f,1.28f,.32f,.29f,.41f,1.32f),
            new(-.97f,.79f,.19f,.18f,.32f,1.5f), new(.97f,.79f,.18f,.19f,.35f,1.7f)
        };
        const int Sides = 12, Capacity = 36;
        const float Interval = 1f/72;
        readonly Source[] history = new Source[Capacity];
        readonly Vector2[] circle = new Vector2[Sides];
        readonly List<Vector3> points = new List<Vector3>(3000);
        readonly List<int> faces = new List<int>(18000);
        readonly Mesh mesh;
        readonly MeshRenderer display;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        Source previous;
        int count, tick;
        float remainder;

        public BodyCurrents(MeshRenderer source)
        {
            var root = new GameObject("Body currents") { layer = source.gameObject.layer };
            root.transform.SetParent(source.transform,false);
            display = root.AddComponent<MeshRenderer>();
            display.enabled = false;
            display.sharedMaterial = source.sharedMaterial;
            display.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            properties.SetFloat("_Spray",3);
            mesh = new Mesh { name="Trailing water", hideFlags=HideFlags.DontSave };
            mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            for (int i=0; i<Sides; i++)
            {
                float a = i*(2*Mathf.PI/Sides);
                circle[i] = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
        }

        public void Dispose()
        {
            if (display) Object.Destroy(display.gameObject);
            if (mesh) Object.Destroy(mesh);
        }

        public void Clear()
        {
            display.enabled = false;
            count = 0;
            remainder = 0;
            previous = default;
        }

        static bool Continuous(Source a, Source b) =>
            Vector3.Dot(a.forward,b.forward)>.65f && (a.position-b.position).sqrMagnitude<1;

        public void Update(Vector3 ground, Vector3 motion, Vector3 slosh, float strength,
                           WaterSplash spray, float time, float dt)
        {
            if (dt<=0) return;
            var now = new Source { position=ground, forward=motion.normalized, slosh=slosh,
                                   strength=strength, time=time };
            if (count>0 || strength>.01f)
            {
                // Resample the controller path at a fixed rate. Interpolating
                // across an abrupt reversal would draw a fan across the face.
                bool join = Continuous(previous,now);
                remainder += dt;
                while (remainder>=Interval)
                {
                    remainder -= Interval;
                    float f = 1-remainder/dt;
                    var s = now;
                    if (join)
                    {
                        s.position = Vector3.Lerp(previous.position,ground,f);
                        s.forward = Vector3.Lerp(previous.forward,now.forward,f).normalized;
                        s.strength = Mathf.Lerp(previous.strength,strength,f);
                        s.slosh = Vector3.Lerp(previous.slosh,slosh,f);
                    }
                    s.time -= remainder;
                    s.tick = tick++;
                    count = Mathf.Min(Capacity,count+1);
                    System.Array.Copy(history,0,history,1,count-1);
                    history[0] = s;
                }
                while (count>0 && history[count-1].strength<.01f) count--;
            }
            previous = now;
            if (count==0 && !display.enabled) return;

            display.transform.SetPositionAndRotation(ground,Quaternion.identity);
            points.Clear();
            faces.Clear();
            for (int i=0; i<Streams.Length; i++) Draw(i,now,spray,dt);
            mesh.Clear();
            display.enabled = faces.Count>0;
            if (!display.enabled) return;
            mesh.SetVertices(points);
            mesh.SetTriangles(faces,0,false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            properties.SetFloat("_Clock",time);
            display.SetPropertyBlock(properties);
        }

        void Draw(int index, Source now, WaterSplash spray, float dt)
        {
            Stream stream = Streams[index];
            float seed = 2.4f*index;
            int last = -1;
            float detached = -1;
            Vector3 lastPoint = default;
            for (int j=-1; j<count; j++)
            {
                if (j<0 && remainder<.001f) continue;
                Source s = j<0 ? now : history[j];
                float age = now.time-s.time;
                float u = age/stream.life;
                if (u>=1) break;
                if (s.strength<.01f)
                {
                    if (last>=0) Cap(last,false);
                    last = -1;
                    continue;
                }

                // A sudden turn or takeoff severs the sheet. Draw the exposed
                // edge into a bead, then let the rest pinch off in its wake.
                Source newer = j>0 ? history[j-1] : now;
                bool cut = newer.strength<.01f || !Continuous(newer,s);
                if (cut)
                {
                    if (last>=0) Cap(last,false);
                    last = -1;
                    detached = age;
                    if (detached>=.22f) break;
                }

                // Each fold has its own launch angle. Gravity pulls the oldest
                // folds down, while the thinnest necks shed separate beads.
                float wave = seed + s.time*(10.4f+index*.93f);
                float roll = Mathf.Sin(wave+.83f*Mathf.Sin(.62f*wave));
                float curl = Mathf.Cos(1.53f*wave);
                Vector3 side = Vector3.Cross(Vector3.up,s.forward);
                float rear = index==1 ? .46f : .32f;
                Vector3 root = s.position + side*stream.side + Vector3.up*stream.height
                             - s.forward*rear + s.slosh*(stream.height*.49f);
                Vector3 velocity = -s.forward*(3.48f+.54f*roll)
                                 + side*(.87f*stream.side+.78f*curl)
                                 + Vector3.up*(stream.lift+.85f*roll);
                Vector3 p = root+WaterSplash.Offset(velocity,age);
                float phase = .5f+.5f*Mathf.Sin(2.93f*wave+.97f*curl);
                float pinch = Mathf.SmoothStep(0,1,(u-.28f)/.61f);
                float neck = Mathf.Lerp(1,.04f+1.25f*phase*phase,pinch);
                float scale = s.strength*neck*(1-.68f*u)*(1-Mathf.SmoothStep(0,1,(u-.86f)/.14f));
                scale *= Mathf.Clamp01((p.y-now.position.y)/.28f);
                if (detached>=0)
                {
                    float split = Mathf.SmoothStep(0,1,detached/.22f);
                    scale *= Mathf.SmoothStep(0,1,(age-detached)/.083f)*(1-split);
                    scale *= Mathf.Lerp(1,phase*phase,Mathf.Min(1,split*2));
                }

                // Emit at the actual moving end of a lobe, then leave flight
                // and splitting to the same simulation as the splash.
                float release = stream.life*(.63f+.21f*phase);
                bool shed = j>=0 && (s.tick+3*index)%6==0 && age>=release && age-dt<release;
                if (shed || (cut && age>=.053f && age-dt<.053f))
                {
                    Vector3 drift = WaterSplash.Velocity(velocity,age);
                    drift += side*(1.55f*roll)+Vector3.up*(.89f+1.52f*phase);
                    spray.Drip(p,drift,now.position.y,s.strength*(.051f+.083f*phase));
                }

                Vector3 center = p-now.position;
                float twist = .65f*roll+.94f*u*curl;
                Vector3 wide = (side*Mathf.Cos(twist)+Vector3.up*Mathf.Sin(twist))*stream.width;
                Vector3 thin = Vector3.Cross(s.forward,wide)*(stream.depth/stream.width);
                int row = points.Count;
                for (int k=0; k<Sides; k++)
                {
                    var a = circle[k];
                    float fold = a.y*(1+.22f*a.x*roll)+.46f*curl*a.x*a.x;
                    points.Add(center+scale*(wide*a.x+thin*fold));
                }
                if (last>=0 && (center-lastPoint).sqrMagnitude<.29f)
                {
                    for (int k=0; k<Sides; k++)
                    {
                        int next = (k+1)%Sides;
                        faces.Add(last+k); faces.Add(row+k); faces.Add(last+next);
                        faces.Add(last+next); faces.Add(row+k); faces.Add(row+next);
                    }
                }
                else
                {
                    if (last>=0) Cap(last,false);
                    Cap(row,true);
                }
                last = row;
                lastPoint = center;
            }
            if (last>=0) Cap(last,false);
        }

        void Cap(int row, bool front)
        {
            for (int k=1; k<Sides-1; k++)
            {
                faces.Add(row);
                faces.Add(row+(front ? k : k+1));
                faces.Add(row+(front ? k+1 : k));
            }
        }
    }
}
