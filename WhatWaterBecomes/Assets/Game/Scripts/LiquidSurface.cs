using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using UnityEngine;
using static WhatWaterBecomes.WaterForms;

namespace WhatWaterBecomes
{
    // A material point keeps the same neighbours throughout the morph. The only
    // seams in the parameterization are the poles, each represented by one vertex.
    internal sealed class LiquidSurface
    {
        const int Rings = 256;
        public const int Sides = 128;
        const int Top = (Rings - 1) * Sides + 1;
        const float BallVolume = 4f * Mathf.PI / 3f;

        Shape shape;
        readonly Vector2[] sphere = new Vector2[Rings];
        static readonly Vector2[] circle = new Vector2[Sides];
        static readonly Vector4[] angular = new Vector4[Sides];
        static readonly Vector4[] folds = new Vector4[Sides];

        // A dash pulls several patches of the same closed surface. Their
        // centres and footprints stay in material coordinates until release.
        struct DashJet
        {
            public int row, side, rows, sides;
            public Vector3 reach, bend;
            public float phase, delay, pinch, fork, split, snap;
        }
        readonly DashJet[] jets = new DashJet[6];
        int jetCount;

        public int BeginDash(System.Random random, float volume)
        {
            float Range(float low, float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            shape.dashPhase = Range(0,2*Mathf.PI);
            shape.dashVolume = volume;
            // Rotate the strongest pull away from the last one. Jitter the
            // other sectors independently so their roots can fan or merge.
            float start = jetCount==0 ? Range(0,Sides) : jets[0].side+Range(.21f,.79f)*Sides;
            int least = volume>.57f ? 4 : 3;
            int count = random.Next(least,least+3);
            if (count==jetCount) count = least+(count-least+random.Next(1,3))%3;
            jetCount = count;
            for (int k=0; k<jetCount; k++)
            {
                bool lead = k==0;
                float angle = start+(lead ? 0 : k+Range(-.28f,.28f))*Sides/jetCount;
                int side = Mathf.RoundToInt(angle)%Sides;
                var dir = circle[side];
                float width = (.78f+.39f*volume)*(lead ? Range(.84f,1.15f) : Range(.49f,1.05f));
                int rows = Mathf.RoundToInt(Rings*.18f*width);
                int row = Mathf.RoundToInt(Rings*Range(.55f,lead ? .756f : .8f));
                float fan = Range(.14f,.91f);
                float lift = Range(.04f,.68f)+Mathf.Max(0,dir.y)*Range(.04f,.63f);
                float length = lead ? Range(1.12f,1.81f) : Range(.32f,1.36f);
                bool wide = lead || Range(0,1)<.36f;
                jets[k] = new DashJet {
                    side = side, row = Mathf.Min(row,Rings-rows), rows = rows,
                    sides = Mathf.RoundToInt((wide ? 21 : 15)*width),
                    reach = new Vector3(dir.x*fan,lift,-length*(.91f+.18f*volume)),
                    bend = new Vector3(Range(-.32f,.32f),Range(-.21f,.42f),0),
                    phase = Range(0,2*Mathf.PI), delay = Range(.06f,.47f),
                    pinch = wide ? Range(.12f,.34f) : Range(.36f,.63f),
                    fork = wide ? Range(.13f,.72f) : 0, split = Range(-.27f,.27f)
                };
            }
            // Share only the skirts. Overlapping two full-strength tips
            // would stretch their common vertices twice.
            for (int k=0; k<jetCount; k++)
            {
                ref var a = ref jets[k];
                ref var b = ref jets[(k+1)%jetCount];
                // Stagger the cuts across the outward stroke. Keep the
                // strongest tip intact long enough to reach its full length.
                float jitter = a.phase/(2*Mathf.PI);
                a.snap = k==0 ? Mathf.Lerp(.44f,.55f,jitter)
                    : Mathf.Lerp(.31f,.59f,(k-1+jitter)/(jetCount-1));
                int gap = (b.side-a.side+Sides)%Sides;
                int limit = Mathf.RoundToInt(.57f*gap);
                a.sides = Mathf.Min(a.sides,limit);
                b.sides = Mathf.Min(b.sides,limit);
            }
            shape.jetCount = jetCount;
            shape.jets.CopyFrom(jets);
            return jetCount;
        }

        public void BeginJump(float phase)
        {
            shape.jumpPhase = phase;
            shape.bulge = new Vector2(Mathf.Sin(phase),Mathf.Cos(phase));
        }

        // Sample the actual moving surface once when a bead separates.
        public Vector3 DropPoint(float fraction, int side)
        {
            int row = Mathf.Clamp(Mathf.RoundToInt(fraction*Rings),1,Rings-1);
            return shape.vertices[1+(row-1)*Sides+side];
        }

        // The drop can keep its spin while the player turns in mid-air.
        // Sample the front at the current heading, between angular samples.
        public Vector3 DropFace(Vector3 direction, float compression, float jet)
        {
            float side = Mathf.Atan2(direction.z,direction.x)*(Sides/(2*Mathf.PI));
            int j = Mathf.FloorToInt(side);
            float row = Mathf.Lerp(.54f,.69f,compression)*Rings;
            int ring = Mathf.FloorToInt(row);
            int first = 1+(ring-1)*Sides;
            int a = first+(j+Sides)%Sides, b = first+(j+Sides+1)%Sides;
            var low = Vector3.LerpUnclamped(shape.vertices[a],shape.vertices[b],side-j);
            var high = Vector3.LerpUnclamped(shape.vertices[a+Sides],shape.vertices[b+Sides],side-j);
            var point = Vector3.LerpUnclamped(low,high,row-ring);
            if (jet<=0) return point;

            // When the south pole becomes the nose, the intermediate
            // surface lies inside the straight path between the two tips.
            // Follow its actual meridian at the desired eye height.
            point = Vector3.Lerp(point,DashFace,jet);
            Vector3 previous = shape.transient[0];
            for (int i=1; i<=Rings/2; i++)
            {
                Vector3 next = shape.transient[1+(i-1)*Sides+Sides/4];
                if (previous.y<=point.y && point.y<=next.y)
                    return Vector3.Lerp(previous,next,Mathf.InverseLerp(previous.y,next.y,point.y));
                previous = next;
            }
            return point;
        }

        public Vector3 DashFace => shape.dashFace;
        public Vector3 DashCenter => shape.dashCenter;
        public Mesh Mesh { get; }
        public NativeArray<Vector3> Vertices => shape.vertices;
        public float Agitation { get; set; } = 1;
        public WaterWaves Flow { get; } = new WaterWaves(Sides);
        public void BeginWave(float time) => Flow.Begin(shape.vertices,time);

        static LiquidSurface()
        {
            for (int j = 0; j < Sides; j++)
            {
                float a = j * (2 * Mathf.PI / Sides);
                circle[j] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                angular[j] = new Vector4(Mathf.Sin(3*a),Mathf.Cos(3*a),Mathf.Sin(5*a),Mathf.Cos(5*a));
                folds[j] = new Vector4(Mathf.Sin(8*a),Mathf.Cos(8*a),Mathf.Sin(13*a),Mathf.Cos(13*a));
            }
        }

        static int[] Topology(int rows, out Vector2[] uv)
        {
            int top = 1+(rows-1)*Sides;
            uv = new Vector2[top+1];
            uv[top] = Vector2.up;
            int[] indices = new int[(rows-1)*Sides*6];
            int n = 0;
            for (int i=1; i<rows; i++)
            {
                float t = i/(float)rows;
                float s = .72f*t+.14f*(1-Mathf.Cos(Mathf.PI*t));
                int row = 1+(i-1)*Sides;
                for (int j=0; j<Sides; j++)
                {
                    int a = row+j, b = row+(j+1)%Sides;
                    int c = i == rows-1 ? top : a+Sides;
                    int d = i == 1 ? 0 : b-Sides;
                    indices[n++] = a; indices[n++] = c; indices[n++] = b;
                    indices[n++] = a; indices[n++] = b; indices[n++] = d;
                    uv[a] = new Vector2(circle[j].x, s);
                }
            }
            return indices;
        }

        public LiquidSurface()
        {
            Mesh = new Mesh { name = "Continuous water surface", hideFlags = HideFlags.DontSave };
            Mesh.MarkDynamic();
            var triangles = Topology(Rings,out var uv);
            shape.Create(triangles,jets.Length);
            for (int i = 1; i < Rings; i++)
            {
                float t = i / (float)Rings;
                float y = -Mathf.Cos(Mathf.PI*t);
                sphere[i] = new Vector2(Mathf.Sin(Mathf.PI*t), y);
                float s = .72f*t + .14f*(1+y);
                shape.coordinate[i] = s;
                shape.profiles[Ball*Rings+i] = Vector2.one*sphere[i].x;
                for (int id=Sword; id<Count; id++) shape.profiles[id*Rings+i] = Sample(id,s);
                int row = 1 + (i-1)*Sides;
                for (int j = 0; j < Sides; j++)
                {
                    int a = row+j;
                    // Alternating rows of rounded peaks on the star-shaped form.
                    float azimuth = j*(2*Mathf.PI/Sides);
                    for (int band=-1; band<=1; band++)
                    {
                        float arc = Mathf.DeltaAngle(azimuth*Mathf.Rad2Deg,22.5f*band);
                        float dx = Mathf.Repeat(arc+22.5f,45)-22.5f;
                        float dy = (s-.795f-.085f*band)*130;
                        shape.flutes[a] += Mathf.Pow(Mathf.Max(0,1-Mathf.Sqrt(dx*dx*.27f+dy*dy)*.16f),1.5f);
                    }
                }
            }
            shape.sphere.CopyFrom(sphere);
            Mesh.SetVertices(shape.vertices);
            Mesh.uv = uv;
            Mesh.triangles = triangles;
            Update(Ball,0);
        }

        public void Dispose()
        {
            Flow.Dispose();
            shape.Dispose();
        }

        // Keep the filament embedded even where a tip is thinner than a pixel.
        Vector3 RingCenter(int start) => .5f*(shape.vertices[start]+shape.vertices[start+Sides/2]);
        public Vector3 Bottom => RingCenter(1+3*Sides);
        public Vector3 TopPoint => RingCenter(Top-4*Sides);

        public float DashSnap(int jet) => jets[jet].snap;

        // Sample both the drawn-out tip and the thinning shoulders of a jet.
        public Vector3 DashLip(int jet, float inward, float across)
        {
            ref var j = ref jets[jet];
            int row = j.row-Mathf.RoundToInt(inward*j.rows);
            if (j.fork>0) across = j.split+Mathf.Sign(across)*(.245f+.58f*Mathf.Abs(across));
            int side = (j.side+Mathf.RoundToInt(across*j.sides)+Sides)%Sides;
            return shape.transient[1+(row-1)*Sides+side];
        }

        static float Ease(float a, float b, float t)
        {
            float u = Mathf.Clamp01((t-a)/(b-a));
            return u*u*(3-2*u);
        }

        internal static float Pulse(float start, float peak, float end, float t) =>
            Ease(start,peak,t)*(1-Ease(peak,end,t));

        public void Update(int form, float time, WaterBounce drop=null, Vector3 lag=default,
                           float dash=0, float jet=1, float clearance=0, bool returning=false,
                           float dashProgress=0)
        {
            shape.agitation = Agitation;
            shape.jumping = drop!=null;
            shape.stretch = drop?.Stretch ?? 0;
            shape.taper = drop?.Taper ?? 0;
            shape.pressure = drop?.Pressure ?? 0;
            shape.lag = lag;
            // A full dash leaves the original sphere untouched until the blend back.
            if (form!=Ball || dash==0 || jet<1 || shape.restForm!=Ball || Flow.Active)
                Shape.Build(ref shape,form,time);

            if (Flow.Active)
            {
                Flow.Deform(shape.vertices,circle,angular,sphere,returning);
                Shape.Normalize(ref shape);
                Mesh.SetUVs(1,Flow.Surf);
            }
            if (dash>0) Shape.Stretch(ref shape,time,dash,jet,clearance,dashProgress);
            Mesh.SetVertices(dash>0 ? shape.transient : shape.vertices);
            Mesh.RecalculateNormals();
            Mesh.RecalculateBounds();
        }

        public const float RecoveryTime = .345f;
        // Only the ejected sheet stays at the impact site. Its rolled rim
        // has the same profile for rendering and for delayed bead releases.
        internal sealed class Landing
        {
            const int Rows = 36;
            readonly MeshRenderer display;
            readonly Mesh mesh;
            readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            readonly Vector3[] points = new Vector3[(Rows-1)*Sides+2];
            readonly Vector3[] edge = new Vector3[Sides];
            readonly Vector3[] rim = new Vector3[Sides];
            readonly float[] bank = new float[Sides];
            const int Samples = WaterSplash.Bank.Samples;
            readonly float[] profile = new float[Samples*Sides];
            float depth;
            Vector3 drift;
            float age, time, scale, tempo;
            public bool Active => display.enabled;

            public Landing(WaterSplash owner, Material water)
            {
                var root = new GameObject("Landing surge") { layer = owner.gameObject.layer };
                root.transform.SetParent(owner.transform,false);
                display = root.AddComponent<MeshRenderer>();
                display.enabled = false;
                display.sharedMaterial = water;
                display.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mesh = new Mesh { name = "Splash crown", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                var indices = Topology(Rows,out var uv);
                // The disc rolls back on itself. Both sides share the same
                // material point all the way around the rim, without a UV seam.
                for (int i=1; i<Rows; i++)
                {
                    float r = Mathf.Sin(Mathf.PI*i/Rows);
                    for (int j=0; j<Sides; j++) uv[1+(i-1)*Sides+j] = circle[j]*r;
                }
                uv[^1] = Vector2.zero;
                mesh.vertices = points;
                mesh.uv = uv;
                mesh.triangles = indices;
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                properties.SetFloat("_PlayerJump",1);
                properties.SetFloat("_Cascade",1);
            }

            public void Begin(WaterSplash.Bank support, Vector3 carried, Vector3 facing, WaterBounce bounce,
                              float phase, float elapsed, float clock)
            {
                display.transform.position = support.center;
                depth = support.depth;
                drift = carried*.038f;
                scale = bounce.SprayScale;
                tempo = bounce.Tempo;
                time = clock-elapsed;
                age = 0;
                for (int j=0; j<Sides; j++)
                {
                    float a = j*(2*Mathf.PI/Sides);
                    var dir = new Vector3(circle[j].x,0,circle[j].y);
                    float ripple = .11f*Mathf.Sin(3*a+phase)+.083f*Mathf.Cos(5*a-1.42f*phase)
                                 + .052f*Mathf.Sin(8*a+.57f*phase)+.04f*Mathf.Cos(13*a-2.3f*phase);
                    float finger = .5f+.5f*Mathf.Cos(11*a+phase+1.3f*Mathf.Sin(4*a+.61f*phase));
                    float front = Ease(.35f,.95f,Vector3.Dot(dir,facing));
                    var v = dir*(1.57f+ripple+.13f*finger)+drift;
                    bank[j] = support.Reach(v.normalized,out _,profile,j*Samples);
                    v.y = (1-.81f*front)*(.18f+(.56f+1.2f*ripple)*finger*finger*finger);
                    edge[j] = v*scale;
                }
                display.enabled = true;
                Advance(elapsed);
            }

            Vector3 Lip(int j, float t)
            {
                float spread = 1-Mathf.Pow(1-Mathf.Clamp01(t/.154f),2);
                float crown = Ease(.009f,.105f,t)*(1-Ease(.12f,.246f,t));
                float drain = 1-Ease(.15f,RecoveryTime,t);
                float push = spread*drain;
                var p = edge[j]*push;
                p.x += circle[j].x*(.51f*drain);
                p.z += circle[j].y*(.51f*drain);
                p.y = .014f+(.065f+edge[j].y*crown)*drain;
                return p;
            }

            // Turn excess reach over the edge instead of suspending a flat
            // disc in mid-air. The supporting distance never follows JJudy.
            Vector3 Spill(int j, Vector3 p, float seconds)
            {
                if (depth<=0) return p;
                float r = Mathf.Sqrt(p.x*p.x+p.z*p.z);
                float sample = Mathf.Min(Samples-1,r/WaterTerrain.Cell);
                int i = Mathf.Min(Samples-2,(int)sample);
                int k0 = j*Samples+i;
                p.y += Mathf.Lerp(profile[k0],profile[k0+1],sample-i);
                float over = r-bank[j];
                if (over<=0) return p;
                float k = (bank[j]+over/(1+1.5f*over))/r;
                p.x *= k;
                p.z *= k;
                float loose = Ease(0,.58f,over);
                p.y = Mathf.Max(.014f-depth,p.y*(1-.64f*loose)-loose*(.16f*over+9*seconds*seconds));
                return p;
            }

            public bool Peak(int j) => edge[j].y>edge[(j+Sides-1)%Sides].y && edge[j].y>=edge[(j+1)%Sides].y;
            public Vector3 Release(int j, float seconds) => display.transform.position+Spill(j,Lip(j,seconds*tempo),seconds);

            public void Advance(float dt)
            {
                if (!Active) return;
                age += dt;
                float t = age*tempo;
                if (t>=RecoveryTime)
                {
                    display.enabled = false;
                    return;
                }
                for (int j=0; j<Sides; j++) rim[j] = Lip(j,t);
                float thickness = (.14f+.11f*scale)*(1-Ease(.09f,RecoveryTime,t));
                points[0] = Vector3.up*.014f;
                points[^1] = Vector3.up*(.014f+thickness);
                int k = 1;
                for (int i=1; i<Rows; i++)
                {
                    float angle = Mathf.PI*i/Rows;
                    float r = Mathf.Sin(angle);
                    float side = -Mathf.Cos(angle);
                    float ridge = Ease(.69f,1,r);
                    float y = .014f+thickness*(.5f+.5f*side)*(1-.77f*ridge);
                    for (int j=0; j<Sides; j++, k++)
                    {
                        var p = rim[j]*r;
                        p.y = y+(rim[j].y-.014f-.115f*thickness)*ridge;
                        points[k] = Spill(j,p,age);
                    }
                }
                mesh.vertices = points;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                properties.SetFloat("_Clock",time+age);
                properties.SetFloat("_Breakage",scale*Ease(.009f,.094f,t)*(1-Ease(.126f,RecoveryTime,t)));
                display.SetPropertyBlock(properties);
            }

            public void Dispose()
            {
                if (mesh) Object.Destroy(mesh);
            }
        }

        // The body, the morph and the emission samples share one vertex buffer.
        // A stroke writes to a second surface so it never stretches the next morph.
        [BurstCompile]
        struct Shape
        {
            public NativeArray<Vector3> vertices, transient;
            NativeArray<Vector3> rest;
            NativeArray<int> triangles;
            public NativeArray<Vector2> profiles, sphere;
            public NativeArray<float> coordinate, flutes;
            NativeArray<Vector2> circle;
            NativeArray<Vector4> angular, folds;
            NativeArray<float> heights;
            public NativeArray<DashJet> jets;
            public int jetCount, restForm;
            public float agitation, dashPhase, dashVolume, jumpPhase;
            public Vector2 bulge;
            public Vector3 dashCenter, dashFace, lag;
            [MarshalAs(UnmanagedType.U1)] public bool jumping;
            public float stretch, taper, pressure;

            public void Create(int[] indices, int jetCapacity)
            {
                const Allocator allocator = Allocator.Persistent;
                vertices = new NativeArray<Vector3>(Top+1,allocator);
                transient = new NativeArray<Vector3>(Top+1,allocator);
                rest = new NativeArray<Vector3>(Top+1,allocator);
                triangles = new NativeArray<int>(indices,allocator);
                profiles = new NativeArray<Vector2>(Count*Rings,allocator);
                coordinate = new NativeArray<float>(Rings,allocator);
                flutes = new NativeArray<float>(Top+1,allocator);
                sphere = new NativeArray<Vector2>(Rings,allocator);
                circle = new NativeArray<Vector2>(LiquidSurface.circle,allocator);
                angular = new NativeArray<Vector4>(LiquidSurface.angular,allocator);
                folds = new NativeArray<Vector4>(LiquidSurface.folds,allocator);
                heights = new NativeArray<float>(Height,allocator);
                jets = new NativeArray<DashJet>(jetCapacity,allocator);
            }

            public void Dispose()
            {
                vertices.Dispose();
                transient.Dispose();
                rest.Dispose();
                triangles.Dispose();
                profiles.Dispose();
                coordinate.Dispose();
                flutes.Dispose();
                sphere.Dispose();
                circle.Dispose();
                angular.Dispose();
                folds.Dispose();
                heights.Dispose();
                jets.Dispose();
            }

            [BurstCompile]
            public static void Build(ref Shape shape, int form, float time)
            {
                if (form==Ball)
                {
                    shape.BuildForm(Ball,time);
                    shape.restForm = Ball;
                    return;
                }
                if (form!=shape.restForm)
                {
                    shape.BuildForm(form,0);
                    shape.rest.CopyFrom(shape.vertices);
                    shape.restForm = form;
                }
                shape.SurfaceRipples(time);
            }

            [BurstCompile]
            public static void Normalize(ref Shape shape) => shape.PreserveVolume(0);

            [BurstCompile]
            public static void Stretch(ref Shape shape, float time, float amount, float jet, float clearance, float progress)
                => shape.Dash(time,amount,jet,clearance,progress);

            // Keep the forehead, cheeks and belly together as a rounded leading
            // mass. Only the selected patches are pulled into the wake.
            void Dash(float time, float amount, float jet, float clearance, float progress)
            {
                float pull = Ease(.12f,.96f,amount);
                float sink = Ease(0,.76f,amount);
                float crouch = Ease(.12f,.43f,amount)*(1-Ease(.49f,.78f,amount));
                float air = Ease(0,.72f,clearance);
                // Let the cheek lead. Most of the extra length comes from
                // pulling the belly and tail back, thinning both cross axes.
                float speed = pull*(1-Ease(.53f,.82f,progress));
                var center = new Vector3(0,(-.39f+.31f*air)*sink-.22f*crouch,
                                         .16f*pull+.06f*crouch-.23f*speed);
                var axis = new Vector3(0,.083f*sink,-.96f-.235f*pull-.61f*speed);
                float height = .96f-.136f*pull-.21f*crouch-.173f*speed;
                float width = .96f+.094f*pull-.185f*speed;
                dashCenter = center;
                transient[0] = center-axis;
                float back = pull*(.23f+.38f*dashVolume);
                transient[Top] = center+axis-Vector3.forward*back;
                dashFace = transient[0]+new Vector3(0,.243f-.065f*speed,-.05f-.061f*speed);
                int index = 1;
                for (int i=1; i<Rings; i++)
                {
                    float s = i/(float)Rings;
                    float r = sphere[i].x;
                    var origin = center+axis*sphere[i].y;
                    float wave = 17*s-14*time+dashPhase;
                    float a = wave+.47f*Mathf.Sin(1.41f*wave);
                    float b = 1.81f*wave+.58f*Mathf.Cos(a);
                    var roll = new Vector4(Mathf.Sin(a),Mathf.Cos(a),Mathf.Cos(b),Mathf.Sin(b));
                    float churn = pull*agitation*Ease(.13f,.5f,s)*r;
                    // Bias the volume towards the face, with a narrow waist
                    // that travels back down the drop as the nose brakes.
                    r *= 1+speed*(.22f-.46f*Ease(.19f,.78f,s));
                    origin.z -= back*Ease(.37f,.92f,s);
                    float web = .13f*churn*Ease(.45f,.78f,s);
                    origin.x += churn*.073f*Mathf.Sin(7*s-.57f*wave);
                    origin.y += churn*.054f*Mathf.Cos(8*s-.76f*wave);
                    for (int j=0; j<Sides; j++,index++)
                    {
                        var dir = circle[j];
                        float ridge = Vector4.Dot(angular[j],roll);
                        float crease = Vector4.Dot(folds[j],roll);
                        float radius = r*(1+churn*(.059f*ridge+.037f*crease)*(.78f+.26f*dir.y));
                        float crest = Mathf.Max(0,dir.y);
                        crest *= crest;
                        crest *= crest;
                        float crown = crest*crest*churn;
                        transient[index] = origin+new Vector3(dir.x*radius*width+.108f*crown,
                            dir.y*radius*height+.29f*crown,-.28f*crown-web*(ridge+.74f*crease));
                    }
                }

                for (int k=0; k<jetCount; k++) PullJet(jets[k],time,amount,air,progress);
                // Ease the entire underside up from the waterline, including
                // vertices on the shared boundary of neighbouring pulls.
                float sole = -1.12f-clearance;
                for (int i=0; i<=Top; i++)
                {
                    var point = transient[i];
                    float depth = sole-point.y;
                    if (depth>0) point.y = sole-depth/(1+depth*6);
                    transient[i] = jet<1 ? Vector3.LerpUnclamped(vertices[i],point,jet) : point;
                }
            }

            void PullJet(DashJet jet, float time, float amount, float air, float progress)
            {
                // The body stays closed. Draw the neck in, then recoil just this
                // patch while the severed tip carries on in world space.
                float recoil = Ease(jet.snap,jet.snap+.115f,progress);
                float pull = Ease(jet.delay,.99f,amount)*(1-recoil);
                if (pull<=0) return;
                float squeeze = Ease(jet.snap-.14f,jet.snap,progress)*(1-recoil);
                var root = transient[1+(jet.row-1)*Sides+jet.side];
                float phase = 16*time+jet.phase;
                float sway = Mathf.Sin(phase);
                float roll = Mathf.Cos(phase);
                var reach = jet.reach+new Vector3(.16f*sway,.21f*roll,-.12f*sway);
                reach.y += .67f*air*Mathf.Min(0,circle[jet.side].y);
                var bend = jet.bend+new Vector3(.16f*roll,-.15f*sway,0);
                var curl = new Vector3(.18f*sway,.23f*roll,0);
                // Side-facing patches start almost edge-on to the stroke.
                // Roll their outer edge into a bead instead of a knife edge.
                var radial = new Vector3(circle[jet.side].x,circle[jet.side].y,0);
                var rim = radial*(1.85f*jet.rows/Rings*(1-sphere[jet.row].y));
                for (int i=1-jet.rows; i<jet.rows; i++)
                {
                    float v = i/(float)jet.rows;
                    int first = 1+(jet.row+i-1)*Sides;
                    for (int j=1-jet.sides; j<jet.sides; j++)
                    {
                        float u = j/(float)jet.sides;
                        // A broad sheet divides around a shallower channel.
                        // A narrow one feeds a single bead past a pinching neck.
                        float lateral = u*u;
                        if (jet.fork>0) lateral *= .13f+.87f*lateral;
                        float w = 1-lateral-v*v;
                        if (w<=0) continue;
                        w *= w;
                        float t = w*(1.9f-.9f*w);
                        if (jet.fork>0)
                        {
                            float gap = (u-jet.split+.14f*v)*3.08f;
                            float notch = Mathf.Max(0,1-gap*gap);
                            t *= 1-jet.fork*notch*notch;
                        }
                        float arc = 4*t*(1-t);
                        float neck = jet.pinch*Pulse(.04f,.57f+.09f*roll,.96f,t);
                        neck = Mathf.Lerp(neck,.94f,squeeze*Pulse(.14f,.565f,.87f,t));
                        float cap = Ease(.64f,.97f,t);
                        int index = first+(jet.side+j+Sides)%Sides;
                        Vector3 offset = transient[index]-root;
                        Vector3 curve = reach*t+arc*(bend+curl*(2*t-1));
                        curve += curl*(.58f*u*t);
                        curve -= cap*(rim*v+Vector3.forward*(.65f*offset.z));
                        transient[index] += pull*(curve-(neck-.12f*cap)*offset);
                    }
                }
            }

            // Two travelling waves on the skin. Equal and opposite displacements
            // on opposite sides keep the centre of each section fixed. Leave the
            // axial coordinates and both tips exactly on the reference contour.
            void SurfaceRipples(float t)
            {
                vertices[0] = rest[0];
                vertices[Top] = rest[Top];
                int v = 1;
                for (int i=1; i<Rings; i++)
                {
                    float s = coordinate[i];
                    float a = 43*s - 6.8f*t + .84f*Mathf.Sin(13*s+3.9f*t);
                    float b = 78*s + 9.5f*t + 1.2f*Mathf.Cos(a*.56f);
                    float c = 129*s - 13.6f*t + .72f*Mathf.Sin(b*.8f);
                    Vector4 wave = new Vector4(Mathf.Sin(a),Mathf.Cos(a),
                                                .52f*Mathf.Sin(b),.52f*Mathf.Cos(b));
                    float crest = .32f*Mathf.Sin(c);
                    // Protect small details and let taller crests run over broad faces.
                    float amp = .034f*agitation*Ease(0,.24f,sphere[i].x);
                    var size = profiles[restForm*Rings+i];
                    float dx = Mathf.Min(amp*.58f,.090f*size.x);
                    float dz = Mathf.Min(amp,.132f*size.y);
                    for (int j=0; j<Sides/2; j++,v++)
                    {
                        var dir = circle[j];
                        float x = dir.x*dir.x-dir.y*dir.y, z = 2*dir.x*dir.y;
                        float d = wave.x*x+wave.y*z + wave.z*(x*x-z*z)+wave.w*2*x*z + crest;
                        Vector3 delta = new Vector3(dx*dir.x*d,0,dz*dir.y*d);
                        vertices[v] = rest[v]+delta;
                        vertices[v+Sides/2] = rest[v+Sides/2]-delta;
                    }
                    v += Sides/2;
                }
                // Volume is linear in depth. Correct only this axis so the
                // front contour, including curved and forked forms, never drifts.
                float k = BallVolume / Volume();
                for (int i=1; i<Top; i++)
                {
                    var point = vertices[i];
                    point.z *= k;
                    vertices[i] = point;
                }
            }

            // Only the free sphere moves in bulk.
            struct Section
            {
                public Vector3 drift;
                public Vector4 lobes;
                public Vector2 roll;
                public float stretch, shear;
            }

            Section Current(float s, float t, float cap)
            {
                float u = s-.5f;
                float a = u*6.4f - t*3.55f;
                float b = u*10.2f + t*4.73f;
                float c = 2.19f*a + .75f*Mathf.Sin(b*.64f);
                float d = 2.51f*b + .66f*Mathf.Sin(a*.7f);
                float bend = agitation*.049f;
                float depth = agitation*cap*.049f;
                return new Section {
                    drift = new Vector3(
                        bend*(Mathf.Sin(a)+.53f*Mathf.Cos(b)+.23f*Mathf.Sin(c)),
                        agitation*.059f*(.78f*Mathf.Sin(b*.77f)+.36f*Mathf.Sin(a+1.3f)),
                        bend*(.85f*Mathf.Cos(a-.55f)+.58f*Mathf.Sin(b+.33f)+.21f*Mathf.Cos(d))),
                    stretch = depth*(.91f*Mathf.Cos(a+.45f)+.64f*Mathf.Sin(b)+.29f*Mathf.Cos(d)),
                    lobes = depth*new Vector4(.69f*Mathf.Sin(c),.69f*Mathf.Cos(c),
                                             .34f*Mathf.Sin(d),.34f*Mathf.Cos(d)),
                    roll = depth*new Vector2(Mathf.Cos(a),Mathf.Sin(a)),
                    shear = depth*Mathf.Cos(b-.3f)
                };
            }

            static float DropHeight(float y, float scale, float taper, float pressure, out float gradient)
            {
                // A thin gas pocket dimples the underside. The surrounding
                // annulus reaches the waterline first. Correct the integral
                // volume after adding the dimple and the travelling ripples.
                float lower = Mathf.Max(0,-y);
                float cube = lower*lower*lower;
                // The teardrop narrows at the trailing tip only. Leave the
                // leading half rounded until the air film pushes against it.
                float tail = Mathf.Max(0,taper<0 ? y : -y);
                float fourth = tail*tail*tail*tail;
                gradient = scale*(1-1.16f*taper*y+2.75f*Mathf.Abs(taper)*fourth);
                return scale*(y-taper*(.58f*(y*y-.2f)+.55f*tail*fourth))+.24f*pressure*cube*cube;
            }

            void BuildForm(int form, float time)
            {
                float length = heights[form];
                bool ball = form==Ball;
                float half = length*.5f;
                float scale = 1+stretch;
                float pressure = Mathf.Min(1.3f,this.pressure);
                float split = !jumping ? 0 : Ease(.02f,.18f,-stretch)*(1-Ease(0,.4f,pressure));
                vertices[0] = new Vector3(form==Bow ? BowArc(1) : 0,-half,0);
                vertices[Top] = new Vector3(form==Bow ? BowArc(1) : 0,half,0);
                if (ball)
                {
                    vertices[0] = Current(0,time,0).drift + Vector3.up*DropHeight(-1,scale,taper,pressure,out _);
                    vertices[Top] = Current(1,time,0).drift + Vector3.up*DropHeight(1,scale,taper,pressure,out _)+lag;
                }
                int index = 1;
                for (int i=1; i<Rings; i++)
                {
                    float s = coordinate[i];
                    float y = ball ? sphere[i].y : (s-.5f)*length;
                    float r = sphere[i].x;
                    var section = ball ? Current(s,time,r) : default;
                    Vector2 size = profiles[form*Rings+i];
                    if (jumping)
                    {
                        // Trade height for area in each ring. The trailing pole
                        // stretches and thins, the leading cheek stays full.
                        float axial = DropHeight(y,scale,taper,pressure,out float gradient);
                        size *= (1+.14f*pressure*Ease(.18f,.92f,-y))/Mathf.Sqrt(gradient);
                        section.drift += lag*Ease(-.85f,1,y);
                        y = axial;
                        float twist = split*r*Mathf.Sin(5.8f*s-7.4f*time+jumpPhase);
                        section.drift += new Vector3(bulge.x,0,bulge.y)*(.093f*twist);
                        section.roll += bulge*(.055f*split*r);
                        section.lobes *= 1+.37f*split;
                        section.shear += .061f*twist;
                    }
                    float ridges = form switch
                    {
                        Sword => Ease(.075f,.094f,s)*Ease(.211f,.195f,s),
                        Axe or Mace or Scythe or Hammer or Trident => Ease(.09f,.10f,s)*Ease(.303f,.29f,s),
                        Bow => Ease(.406f,.42f,s)*Ease(.594f,.58f,s),
                        _ => 0
                    };
                    float flow = ball ? 1 + .004f*r*Mathf.Sin(30*s+time*7.6f) + .002f*r*Mathf.Cos(59*s-time*12) : 1;
                    size *= flow*(1+ridges*.065f*Mathf.Cos(326*s));
                    float facet = form==Sword ? Ease(.275f,.354f,s) : form==Spear ? Ease(.67f,.71f,s) : 0;
                    float center = form==Bow ? BowArc(s) : 0;
                    float bend = form==Scythe ? Ease(.78f,.83f,s) : 0;
                    center -= bend*Mathf.Max(0,size.x-.29f);
                    float a = time*6.9f + 23*s, b = time*10.4f - 39*s;
                    Vector4 phase = new Vector4(.006f*Mathf.Cos(a),.006f*Mathf.Sin(a),
                                                .003f*Mathf.Cos(b),.003f*Mathf.Sin(b));
                    phase *= ball ? r : 0;
                    float hammer = form==Hammer ? Ease(.705f,.74f,s)*Ease(.98f,.958f,s) : 0;
                    float trident = form==Trident ? Ease(.643f,.709f,s) : 0;
                    float crest = Mathf.Max(0,s-.71f)*heights[Trident];
                    float crown = form==Axe ? Ease(.72f,.76f,s)*Ease(.941f,.908f,s) : 0;
                    float guard = form==Sword ? Ease(.21f,.23f,s)*Ease(.32f,.274f,s) : 0;
                    for (int j=0; j<Sides; j++,index++)
                    {
                        var dir = circle[j];
                        // Elliptical and finer travelling ripples alter the
                        // outline and thickness, independent of the rigid pose.
                        float oval = section.roll.x*(dir.x*dir.x-dir.y*dir.y)
                                   + section.roll.y*(2*dir.x*dir.y);
                        float ripple = 1 + Vector4.Dot(phase,angular[j]);
                        float x = dir.x*size.x*ripple;
                        float z = dir.y*size.y*ripple*(1-facet*.57f*Mathf.Abs(dir.x));
                        float u = Mathf.Abs(x);
                        float h = y;

                        if (guard > 0)
                        {
                            float d = Mathf.Max(0,u-.36f);
                            h += guard*.78f*d*d;
                        }
                        if (crown > 0)
                        {
                            float wing = Ease(.36f,1.54f,u);
                            h += crown*(s-.83f)*12.1f*wing;
                            z *= 1-.47f*wing;
                        }
                        if (hammer > 0)
                        {
                            // Round the block corners and sculpt the two end bands.
                            float edge = Ease(.82f,1.36f,u);
                            float ring = Ease(.82f,.95f,u)*Ease(1.09f,.99f,u);
                            h += hammer*(s-.847f)*(edge*.74f+ring*.86f);
                            z *= 1+hammer*(1.46f*dir.x*dir.x+.22f*ring);
                        }
                        if (bend > 0)
                        {
                            float d = Mathf.Max(0,-(x+center)-.23f);
                            h -= bend*.313f*d*d;
                        }
                        float peak = form==Mace ? flutes[index] : 0;
                        if (peak > 0)
                        {
                            x *= 1+peak*.72f;
                            z *= 1+peak*.72f;
                            h += peak*(s-.795f)*6.5f;
                        }
                        if (trident > 0)
                        {
                            // Stretch three regions of one broad cap. Equivalent
                            // to a positive vertical scale at every fixed x.
                            float mid = 1-Ease(0,.128f,u);
                            float side = Ease(.756f,.955f,u)*(1-Ease(.955f,1.115f,u));
                            float reach = Mathf.Max(mid,side*.865f);
                            h -= trident*crest*(1-reach)*.945f;
                            x *= 1 - trident*(.27f-.07f*Ease(.76f,.94f,s));
                            z *= 1 - trident*.32f*mid;
                        }
                        // Displace completed features together. The current must
                        // not move samples across a narrow branch of a profile.
                        float swell = 1 + section.stretch + oval + Vector4.Dot(section.lobes,angular[j]);
                        x *= swell;
                        z *= swell;
                        h += section.shear*(.62f*x-.41f*z);
                        vertices[index] = new Vector3(x+center,h,z) + section.drift;
                    }
                }

                PreserveVolume(form==Scythe ? 1 : 0);
            }

            // Keep the signed volume of the core and all the moving crests
            // constant without changing how far the two poles have travelled.
            void PreserveVolume(float shift)
            {
                float k = Mathf.Sqrt(BallVolume / Volume());
                for (int i=0; i<=Top; i++)
                {
                    var point = vertices[i];
                    point.x = point.x*k+1.16f*shift;
                    point.y += .34f*shift;
                    point.z *= k;
                    vertices[i] = point;
                }
            }

            float Volume()
            {
                double v = 0;
                for (int i=0; i<triangles.Length; i+=3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i+1]];
                    var c = vertices[triangles[i+2]];
                    v += a.x*(b.y*c.z-b.z*c.y) + a.y*(b.z*c.x-b.x*c.z) + a.z*(b.x*c.y-b.y*c.x);
                }
                return (float)(v/6);
            }
        }
    }
}
