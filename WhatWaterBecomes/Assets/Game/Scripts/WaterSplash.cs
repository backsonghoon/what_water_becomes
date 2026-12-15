using System.Collections.Generic;
using UnityEngine;

namespace WhatWaterBecomes
{
    // Follow an actual breaking rim until the neck tears. From that instant
    // the sheet and its droplets have independent world-space trajectories.
    internal sealed class WaterSplash
    {
        const int Jets = 32, Drops = 16, Sides = 8;
        // Bound the cost of overlapping bursts on rapid input. Even with
        // every slot full, the shared mesh stays below 65,535 vertices.
        const int MaxSheets = 96, MaxDrops = 1500;
        struct Sheet
        {
            public Vector3 root, velocity, along, across, normal;
            public float length, width, bend, curl, roll, seed, spin, age, life;
            public bool wide;
        }
        struct Jet
        {
            public int rim;
            public Vector3 axis, tangent;
            public float start, release, length, speed, lift, fan;
            public Sheet lip;
            public bool attached;
        }
        struct Drop
        {
            public Vector3 origin, velocity;
            public float age, life, radius;
        }
        struct Spray
        {
            public float at, speed, lateral, lift, size, life;
        }

        readonly int sides;
        readonly System.Random random = new System.Random();
        readonly Jet[] jets = new Jet[Jets];
        readonly Spray[] spray = new Spray[Jets*Drops];
        readonly Sheet[] sheets = new Sheet[MaxSheets];
        readonly Drop[] drops = new Drop[MaxDrops];
        readonly Vector2[] circle = new Vector2[Sides];
        readonly List<Vector3> points = new List<Vector3>(26000);
        readonly List<Vector2> uv = new List<Vector2>(26000);
        readonly List<int> faces = new List<int>(150000);
        int sheetCount, dropCount;
        float previousPhase = 1;

        public Mesh Mesh { get; }
        public Matrix4x4 World { get; set; } = Matrix4x4.identity;
        public bool Visible => points.Count>0;

        public WaterSplash(int ringSize)
        {
            sides = ringSize;
            Mesh = new Mesh { name="Crests and spray", hideFlags=HideFlags.DontSave };
            Mesh.MarkDynamic();
            for (int i=0; i<Sides; i++)
            {
                float a = (2*Mathf.PI/Sides)*i;
                circle[i] = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
        }

        float Range(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
        static float Ease(float a, float b, float p) => Mathf.SmoothStep(0,1,(p-a)/(b-a));

        public void Begin()
        {
            // A new input cuts the remaining necks. Never redirect an
            // earlier burst or clear particles which are still in flight.
            previousPhase = 0;
            float offset = Range(0,1), wind = Range(-1,1);
            int count = random.Next(10,17);
            for (int i=0; i<Jets; i++)
            {
                if (jets[i].attached && sheetCount<MaxSheets)
                    sheets[sheetCount++] = jets[i].lip;

                // Pick the wide sections without replacement. Neighbours
                // can break together, leaving quieter gaps on other flanks.
                bool wide = random.Next(Jets-i)<count;
                if (wide) count--;
                int row = random.Next(2);
                float angle = offset + (i+Range(-.87f,.87f))/Jets;
                int j = Mathf.RoundToInt(Mathf.Repeat(angle,1)*sides)%sides;
                float yaw = j*2f*Mathf.PI/sides;
                Vector3 radial = new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw));
                float pitch = Range(-.47f,.47f)+(row==0 ? -.38f : .38f);
                float start = Range(.17f,.38f)+(i%5==0 ? .085f : 0);
                float power = Range(.72f,1.31f);
                float sign = random.Next(2)==1 ? 1 : -1;
                jets[i] = new Jet {
                    rim = j+row*sides, axis = radial*Mathf.Cos(pitch)+Vector3.up*Mathf.Sin(pitch),
                    tangent = new Vector3(-radial.z,0,radial.x),
                    start = start, release = start+Range(.155f,.282f),
                    length = power*(wide ? Range(1.04f,1.47f) : .87f), speed = power*Range(3.2f,5.7f),
                    fan = wind+Range(-1.65f,1.65f), lift = Range(-.82f,2.95f),
                    lip = new Sheet {
                        wide = wide, width = wide ? Range(.237f,.619f) : Range(.054f,.116f),
                        bend = sign*Range(.26f,.82f), curl = Range(-.56f,.56f),
                        roll = Range(-.85f,.85f), seed = Range(0,6.28f),
                        spin = sign*Range(1.8f,5.4f), life = wide ? Range(.38f,.67f) : Range(.21f,.45f)
                    }
                };
                for (int k=0; k<Drops; k++)
                {
                    float mass = k==0 ? 1 : Mathf.Pow(Range(0,1),2);
                    float spread = 1-mass*.58f;
                    spray[i*Drops+k] = new Spray {
                        // The last few beads peel off the sheet in mid-air.
                        at = k<11 ? Range(.32f,1) : 1+Range(.06f,.61f),
                        speed = Range(.88f,4.15f), lateral = spread*Range(-3.9f,3.9f),
                        lift = spread*Range(-3.2f,3.4f),
                        size = (.012f+.047f*mass)*Range(.72f,1.24f), life = Range(.48f,.94f)
                    };
                }
            }
        }

        // Analytic flight with linear drag and downward acceleration.
        // Both functions use time in seconds, independent of morph progress.
        const float Drag = .86f;
        static readonly Vector3 terminal = Vector3.down*(18f/Drag);
        static Vector3 Offset(Vector3 v, float t) =>
            terminal*t + (v-terminal)*((1-Mathf.Exp(-Drag*t))/Drag);
        static Vector3 Velocity(Vector3 v, float t) =>
            terminal + (v-terminal)*Mathf.Exp(-Drag*t);

        public void Update(WaterWaves flow, Vector3[] body)
        {
            float dt = flow.StepSeconds, p = flow.Phase;
            if (dt<=0 || (!flow.Active && !Visible && dropCount==0 && sheetCount==0)) return;
            points.Clear();
            uv.Clear();
            faces.Clear();
            int n = 0;
            for (int i=0; i<sheetCount; i++)
            {
                var f = sheets[i];
                f.age += dt;
                if (f.age<f.life) sheets[n++] = f;
            }
            sheetCount = n;
            n = 0;
            for (int i=0; i<dropCount; i++)
            {
                var d = drops[i];
                d.age += dt;
                if (d.age<d.life) drops[n++] = d;
            }
            dropCount = n;

            if (flow.Active)
                for (int i=0; i<Jets; i++) Break(i,p,dt,flow.Rim,body);
            else if (previousPhase<1)
            {
                // A coarse step can skip over release at short durations.
                // Cut any attached lips once, never on a later input.
                for (int i=0; i<Jets; i++)
                {
                    if (!jets[i].attached) continue;
                    Sheet f = jets[i].lip;
                    f.age = dt;
                    if (sheetCount<MaxSheets && f.age<f.life) sheets[sheetCount++] = f;
                    jets[i].attached = false;
                }
            }
            previousPhase = p;
            for (int i=0; i<sheetCount; i++) DrawSheet(sheets[i]);
            for (int i=0; i<dropCount; i++)
            {
                Drop d = drops[i];
                if (d.age<=0) continue;
                float r = d.radius*Ease(0,.021f,d.age)*(1-Ease(.63f,1,d.age/d.life));
                if (r<.0006f) continue;
                Vector3 v = Velocity(d.velocity,d.age);
                float ratio = 1+.82f*Mathf.Exp(-9*d.age)+.055f*v.magnitude;
                Bead(d.origin+Offset(d.velocity,d.age),v.sqrMagnitude>.0001f ? v.normalized : Vector3.down,r,ratio);
            }

            // The renderer is a child of the morph, but the airborne
            // positions must not rotate, bob or drift with that parent.
            Matrix4x4 local = World.inverse;
            for (int i=0; i<points.Count; i++) points[i] = local.MultiplyPoint3x4(points[i]);
            Mesh.Clear();
            if (!Visible) return;
            Mesh.SetVertices(points);
            Mesh.SetUVs(0,uv);
            Mesh.SetTriangles(faces,0,false);
            Mesh.RecalculateNormals();
            Mesh.RecalculateBounds();
        }

        void Break(int index, float p, float dt, float[] rim, Vector3[] body)
        {
            ref Jet jet = ref jets[index];
            if (p<=jet.start || previousPhase>=jet.release) return;
            float duration = jet.release-jet.start;
            float t = (p-jet.start)/duration;
            float last = (previousPhase-jet.start)/duration;
            float step = Mathf.Max(1e-6f,t-last);
            int ring = Mathf.FloorToInt(rim[jet.rim]);
            int anchor = 1+(ring-1)*sides+jet.rim%sides;
            Vector3 root = Vector3.Lerp(body[anchor],body[anchor+sides],rim[jet.rim]-ring);
            Vector3 position = World.MultiplyPoint3x4(root);
            Sheet lip = jet.lip;
            Vector3 old = jet.attached ? lip.root : position;
            Vector3 impulse = Vector3.ClampMagnitude((position-old)/dt,7);
            lip.root = Vector3.Lerp(old,position,(1-last)/step);
            lip.along = World.MultiplyVector(jet.axis).normalized;
            lip.across = World.MultiplyVector(jet.tangent).normalized;
            lip.normal = Vector3.Cross(lip.across,lip.along);
            lip.velocity = lip.along*jet.speed + lip.across*jet.fan + Vector3.up*jet.lift + .28f*impulse;
            lip.length = jet.length*Ease(0,1.12f,t);
            lip.age = Mathf.Max(0,t-1)*dt/step;
            jet.lip = lip;
            jet.attached = t<1 && lip.length>.008f;
            if (jet.attached) DrawSheet(lip);
            if (t>=1 && sheetCount<MaxSheets) sheets[sheetCount++] = lip;

            for (int k=0; k<Drops && dropCount<MaxDrops; k++)
            {
                Spray s = spray[index*Drops+k];
                float eventTime = Mathf.Min(1,s.at);
                if (last>=eventTime || t<eventTime) continue;
                float delay = Mathf.Max(0,s.at-1)*lip.life;
                float age = (t-eventTime)*dt/step - delay;
                Vector3 start = Vector3.Lerp(old,position,(eventTime-last)/step);
                lip.root = start;
                lip.length = jet.length*Ease(0,1.12f,eventTime);
                lip.age = delay;
                float u = .76f+.2f*Mathf.Sin(lip.seed+k*3.71f);
                Section(lip,u,out Vector3 center,out Vector3 side,out _);
                Vector3 launch = Velocity(lip.velocity,delay)+lip.along*s.speed+
                                 lip.across*s.lateral+lip.normal*s.lift;
                drops[dropCount++] = new Drop {
                    origin = center + side*(k%2==0 ? .86f : -.86f),
                    velocity = launch, radius = s.size, life = s.life, age = age
                };
            }
        }

        // The base flares as a sheet leaves the rim. The leading edge
        // curls over, folds sideways and narrows into a frayed tongue.
        static void Section(Sheet s, float u, out Vector3 center, out Vector3 side, out Vector3 depth)
        {
            float t = s.age/s.life;
            float shrink = 1-Ease(.53f,1,t);
            float angle = s.spin*s.age*(.57f+.83f*u);
            Vector3 axis = s.along*Mathf.Cos(angle)+s.normal*Mathf.Sin(angle);
            Vector3 up = Vector3.Cross(s.across,axis);
            float twist = s.roll*(u+.55f*t)+.46f*t*Mathf.Sin(6*u+s.seed);
            Vector3 span = s.across*Mathf.Cos(twist)+up*Mathf.Sin(twist);
            Vector3 normal = Vector3.Cross(span,axis);
            float fold = s.seed+.87f*Mathf.Sin(7*u+s.seed)+s.age*11;
            float ripple = Mathf.Sin(16*u-fold);
            float arc = u*u*(1.43f-.68f*u);
            float scale = s.length*(1-.32f*t)*shrink;
            center = s.root + Offset(s.velocity,s.age) + scale*(
                axis*(u+.52f*t*(u-.45f)) + span*(s.curl*arc+.051f*u*ripple)
                + up*(s.bend*(arc-.34f*Mathf.Sin(4.5f*u))+.041f*u*Mathf.Sin(24*u+fold)));
            float growth = Mathf.Min(1,s.length*2.2f);
            float width = growth*shrink*s.width;
            float flare = s.wide ? .18f+.82f*Mathf.Sin(2.97f*u) : .19f+.97f*(1-u)*(1-u);
            // As the sheet stretches, uneven thinning forms narrow necks
            // between lobes. Keep the two sides deliberately asymmetric.
            float neck = .5f+.5f*Mathf.Cos(11*u+s.seed-3*t);
            flare *= 1-(.32f+.61f*t)*neck*neck;
            side = span*(width*flare*(1+.24f*ripple+.14f*Mathf.Cos(31*u+fold))*(1-.55f*t));
            depth = normal*(width*(s.wide ? .126f : .45f)*(.78f+.24f*Mathf.Sin(21*u+fold)));
        }

        void DrawSheet(Sheet s)
        {
            if (s.age>.984f*s.life) return;
            int first = points.Count;
            int rows = s.wide ? 19 : 11;
            Section(s,0,out var root,out _,out _);
            points.Add(root);
            for (int i=1; i<=rows; i++)
            {
                float u = i/(rows+1f);
                Section(s,u,out var center,out var side,out var depth);
                float wave = Mathf.Sin(10*u+s.seed+7*s.age);
                float scallop = s.wide ? .35f*Mathf.Sin(21*u-14*s.age+s.seed) : 0;
                for (int j=0; j<Sides; j++)
                {
                    Vector2 c = circle[j];
                    // Cup the thin face and scallop the edge.
                    float fold = s.wide ? c.x*c.x*(1.42f*wave+.66f*c.x) : 0;
                    points.Add(center+side*(c.x+scallop*c.x*c.x)+depth*(c.y+fold));
                }
            }
            Section(s,1,out var tip,out _,out _);
            points.Add(tip);
            Connect(first,rows);
            for (int i=first; i<points.Count; i++) uv.Add(Vector2.one);
        }

        void Bead(Vector3 center, Vector3 direction, float r, float ratio)
        {
            Vector3 a = Vector3.Cross(direction,Mathf.Abs(direction.y)<.93f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(a,direction);
            Vector3 axis = direction*(r*ratio);
            r /= Mathf.Sqrt(ratio);
            int first = points.Count;
            points.Add(center-axis);
            Ring(center-.7071f*axis,a*(.63f*r),b*(.63f*r));
            Ring(center,a*r,b*r);
            Ring(center+.7071f*axis,a*(.76f*r),b*(.76f*r));
            points.Add(center+axis);
            Connect(first,3);
            for (int i=first; i<points.Count; i++) uv.Add(Vector2.zero);
        }

        void Ring(Vector3 center, Vector3 a, Vector3 b)
        {
            for (int i=0; i<Sides; i++)
                points.Add(center+circle[i].x*a+circle[i].y*b);
        }

        void Connect(int first, int rows)
        {
            int last = first+1+rows*Sides;
            for (int i=0; i<rows; i++)
            {
                int start = first+1+i*Sides;
                for (int j=0; j<Sides; j++)
                {
                    int a = start+j, b = start+(j+1)%Sides;
                    faces.Add(a); faces.Add(i+1==rows ? last : a+Sides); faces.Add(b);
                    faces.Add(a); faces.Add(b); faces.Add(i==0 ? first : b-Sides);
                }
            }
        }
    }
}
