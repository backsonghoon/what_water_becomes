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
        const int DashRim = Rings*2/3;
        const float BallVolume = 4f * Mathf.PI / 3f;

        readonly Vector3[] vertices = new Vector3[Top+1];
        // Don't use a drained pool or a trailing dash sheet as the source
        // for the volume normalization of an interrupted manual morph.
        readonly Vector3[] transient = new Vector3[Top+1];
        // Immutable reference pose for the current non-spherical shape.
        readonly Vector3[] rest = new Vector3[Top+1];
        int restForm;
        readonly int[] triangles;
        readonly Vector2[,] profiles = new Vector2[Count,Rings];
        readonly float[] coordinate = new float[Rings];
        readonly float[] flutes = new float[Top+1];
        readonly Vector2[] sphere = new Vector2[Rings];
        static readonly Vector2[] circle = new Vector2[Sides];
        static readonly Vector4[] angular = new Vector4[Sides];
        static readonly Vector4[] folds = new Vector4[Sides];

        // A crest keeps its own outline for the entire event. Advance the
        // flow through these angular samples instead of re-rolling a vertex.
        readonly Vector2[] jets = new Vector2[Sides];
        readonly Column column = new Column();
        float dashPhase, dashLean;

        public void BeginDash(float phase, float lean)
        {
            dashPhase = phase;
            dashLean = lean;
            for (int j=0; j<Sides; j++)
            {
                float a = j*(2*Mathf.PI/Sides);
                float fold = .48f*Mathf.Cos(3*a+phase)+.34f*Mathf.Sin(5*a-1.6f*phase)
                           + .25f*Mathf.Sin(8*a+.63f*phase);
                float lobes = .51f*Mathf.Sin(4*a+phase)+.36f*Mathf.Sin(7*a-1.63f*phase)
                            + .15f*Mathf.Cos(11*a+.72f*phase);
                jets[j] = new Vector2(fold,lobes);
            }
        }

        public void BeginJump(float phase) => column.Begin(phase);

        public Mesh Mesh { get; }
        public Vector3[] Vertices => vertices;
        public float Agitation { get; set; } = 1;
        public WaterWaves Flow { get; } = new WaterWaves(Top+1,Sides);
        public void BeginWave(float time) => Flow.Begin(vertices,time);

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
            triangles = Topology(Rings,out var uv);
            for (int i = 1; i < Rings; i++)
            {
                float t = i / (float)Rings;
                float y = -Mathf.Cos(Mathf.PI*t);
                sphere[i] = new Vector2(Mathf.Sin(Mathf.PI*t), y);
                float s = .72f*t + .14f*(1+y);
                coordinate[i] = s;
                profiles[Ball,i] = Vector2.one*sphere[i].x;
                for (int id=Sword; id<Count; id++) profiles[id,i] = Sample(id,s);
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
                        flutes[a] += Mathf.Pow(Mathf.Max(0,1-Mathf.Sqrt(dx*dx*.27f+dy*dy)*.16f),1.5f);
                    }
                }
            }
            Mesh.vertices = vertices;
            Mesh.uv = uv;
            Mesh.triangles = triangles;
            Update(Ball,0);
        }

        // Keep the filament embedded even where a tip is thinner than a pixel.
        Vector3 RingCenter(int start) => .5f*(vertices[start]+vertices[start+Sides/2]);
        public Vector3 Bottom => RingCenter(1+3*Sides);
        public Vector3 TopPoint => RingCenter(Top-4*Sides);
        public Vector3 DashLip(int side, float inward=0)
        {
            int row = DashRim-Mathf.RoundToInt(.18f*Rings*inward);
            return transient[1+(row-1)*Sides+side];
        }

        static float Ease(float a, float b, float t)
        {
            float u = Mathf.Clamp01((t-a)/(b-a));
            return u*u*(3-2*u);
        }

        // Both the rig and the free drop use this clock across the handoff.
        // Each beat has a fast attack and a separate release, in jump phase.
        internal static float Pulse(float start, float peak, float end, float t) =>
            Ease(start,peak,t)*(1-Ease(peak,end,t));

        internal static float JumpStrain(float t) =>
            -.38f*Pulse(0,.056f,.134f,t)
            +.54f*Pulse(.083f,.228f,.425f,t)
            -.305f*Pulse(.352f,.494f,.661f,t)
            +.82f*Ease(.515f,.818f,t);

        public void Update(int form, float time, float pour=0, Vector3 foot=default, float landed=-1,
                           float flight=-1, Vector3 lag=default, float dash=0, float jet=1)
        {
            if (form==Ball)
            {
                // Once fully extended, the cached droplet only serves as a
                // starting pose if the player switches to another form.
                if ((pour<1 && (dash==0 || jet<1)) || restForm!=Ball || Flow.Active) BuildForm(Ball,time,flight);
                restForm = Ball;
            }
            else
            {
                if (form!=restForm)
                {
                    BuildForm(form,0);
                    System.Array.Copy(vertices,rest,vertices.Length);
                    restForm = form;
                }
                SurfaceRipples(time);
            }
            if (Flow.Active)
            {
                Flow.Deform(vertices,circle,angular,sphere);
                PreserveVolume(0);
                Mesh.uv2 = Flow.Surf;
            }
            // Use the existing ring buffer for both shapes. An interrupted jump
            // keeps its original outline until it has fed the horizontal flow.
            if (pour>0 && (dash==0 || jet<1))
                column.Shape(transient,vertices,time,pour,foot,landed,lag,LeadingHeight(flight));
            if (dash>0) Dash(time,dash,jet,pour>0 ? transient : vertices,flight>=0 && landed<0);
            Mesh.vertices = dash>0 || pour>0 ? transient : vertices;
            Mesh.RecalculateNormals();
            Mesh.RecalculateBounds();
        }

        // Sweep the rings from the rounded leading drop (+Z) over a flared
        // lip, then back inside the splash. Both sides share the same rim.
        void Dash(float time, float amount, float jet, Vector3[] source, bool airborne)
        {
            float pull = Ease(.15f,.96f,amount);
            float sink = Ease(0,.76f,amount);
            // Match the crouching skin during handoff. Raising the whole
            // rounded core here would push a second dome through the head.
            float crouch = Ease(.12f,.43f,amount)*(1-Ease(.49f,.78f,amount));
            var center = new Vector3(0,(airborne ? -.16f : -.48f)*sink-.26f*crouch,.355f*pull+.08f*crouch);
            var axis = new Vector3(0,.13f*sink,-.96f+.105f*pull);
            float flick = .36f*dashLean+.28f*Mathf.Sin(10*time+dashPhase);
            float curl = .5f+.5f*Mathf.Cos(12*time-dashPhase);
            float stride = .84f+.33f*curl;
            var plume = new Vector2(flick,1).normalized;
            const float rim = DashRim/(float)Rings;
            // Extend along the stroke, drawing the mass out of the trailing
            // edge. Scale from the waterline on land and from the centre in
            // flight. The three scale factors multiply to one.
            float reach = 1+.645f*amount;
            float height = Mathf.Pow(reach,-.71f);
            Vector3 squeeze = new Vector3(1/(height*reach),height,reach);
            Vector3 pivot = new Vector3(0,airborne ? 0 : -1.21f,.66f);
            Vector3 bias = pivot-Vector3.Scale(pivot,squeeze);
            transient[0] = Vector3.LerpUnclamped(source[0],Vector3.Scale(center-axis,squeeze)+bias,jet);
            transient[Top] = Vector3.LerpUnclamped(source[Top],Vector3.Scale(center+axis,squeeze)+bias,jet);
            int index = 1;
            for (int i=1; i<Rings; i++)
            {
                float s = i/(float)Rings;
                var origin = center+axis*sphere[i].y;
                float radius = sphere[i].x*(.96f-pull*(.17f+.26f*(1-Ease(.12f,.49f,s))));
                float lip = pull*Ease(.32f,rim,s)*(1-Ease(rim,.98f,s));
                // Carry fine folds back from the smooth nose into the sheet.
                float wave = 17*s-14*time+dashPhase;
                float a = wave+.47f*Mathf.Sin(1.41f*wave);
                float b = 1.81f*wave+.58f*Mathf.Cos(a);
                var roll = new Vector4(Mathf.Sin(a),Mathf.Cos(a),Mathf.Cos(b),Mathf.Sin(b));
                float churn = pull*Agitation*Ease(.13f,.49f,s);
                // Leave a broad neck behind the nose. The flank bulges just
                // before the return rim, like a wave beginning to overturn.
                origin.x += pull*radius*(.17f*dashLean*s+.14f*Mathf.Sin(7*s-.57f*wave));
                origin.y += lip*.14f*Mathf.Cos(8*s-.76f*wave);
                float lipRoll = lip*Ease(.50f,.71f,s);
                float hook = lip*Ease(.48f,.68f,s)*(1-Ease(.71f,.92f,s));
                // Separate the upper and returning faces along the normal
                // to the plume. A rolled lip has volume even in profile.
                float rollDepth = lip*(1-2*Ease(rim-.115f,rim+.115f,s));
                for (int j=0; j<Sides; j++,index++)
                {
                    var dir = circle[j];
                    float ridge = Vector4.Dot(angular[j],roll);
                    float crease = Vector4.Dot(folds[j],roll);
                    float r = radius*(1+churn*(.077f*ridge+.041f*crease+.13f*jets[j].x)*(.81f+.35f*dir.y));
                    // A broad crest folds back onto itself. Secondary lobes
                    // round off as the pressure reaches the returning lip.
                    float crest = Mathf.Max(0,Vector2.Dot(dir,plume));
                    crest *= crest;
                    crest *= crest;
                    float points = Ease(-.27f,.84f,jets[j].y+.10f*ridge);
                    float plumeTip = Ease(.25f,.976f,crest);
                    float wing = .5f+.5f*dir.x*dashLean;
                    float fringe = lip*(.23f+.38f*dir.x*dir.x+.12f*crest+.13f*jets[j].x)
                                 + lip*lip*stride*(1.18f*plumeTip+(1.08f-.70f*plumeTip)*points);
                    float thickness = rollDepth*(.13f+.125f*plumeTip+.061f*points);
                    float x = dir.x*(r+.5f*fringe+thickness)+lip*(.075f*ridge+flick*crest)
                            + lipRoll*dir.x*(.16f+.23f*wing);
                    float lift = crest*(.47f*fringe+.84f*lip*(1-lip))+.28f*hook*plumeTip
                               + .19f*lip*(1+dir.y+.37f*crease)+lipRoll*(.14f+.28f*wing);
                    float y = (dir.y*(r+thickness)+lift)*(1-.34f*crouch);
                    float rollBack = hook*(.11f+.26f*plumeTip+.08f*points)+1.28f*thickness;
                    var p = origin+new Vector3(x,y,rollBack-.53f*lip-fringe);
                    p = Vector3.Scale(p,squeeze)+bias;
                    transient[index] = jet==1 ? p : Vector3.LerpUnclamped(source[index],p,jet);
                }
            }
        }

        public const float RecoveryTime = .345f;
        // Accelerate the leading edge down from the apex.
        public static float LeadingHeight(float flight)
        {
            if (flight<.5f) return 0;
            float falling = 2*flight-1;
            return 1.96f*(1-falling*falling);
        }

        public static float StreamBend(float h) => h*(.53f+.47f*h);
        public static float StreamRadius(float h)
        {
            float cap = Mathf.Clamp01((h-.967f)/.033f);
            float waist = Mathf.Sin(Mathf.PI*h);
            float bulb = 1-Ease(.045f,.37f,h);
            float shoulder = Ease(.46f,.74f,h)*(1-Ease(.74f,.96f,h));
            return (.135f+.29f*(1-h*h)-.144f*waist*waist+.16f*bulb+.09f*shoulder)
                 * Mathf.Sqrt(1-cap*cap);
        }

        sealed class Column
        {
            readonly Vector2[] splashRim = new Vector2[Sides];
            public Vector2 Tip { get; private set; }
            public float Phase { get; private set; }

            public void Begin(float phase)
            {
                Phase = phase;
                Tip = new Vector2(Mathf.Sin(phase),Mathf.Cos(phase));
                for (int j=0; j<Sides; j++)
                {
                    float a = j*(2*Mathf.PI/Sides);
                    float edge = .12f*Mathf.Sin(3*a+phase)+.083f*Mathf.Cos(5*a-1.42f*phase)
                               + .052f*Mathf.Sin(8*a+.57f*phase)+.039f*Mathf.Cos(13*a-2.3f*phase);
                    float fingers = .54f*Mathf.Cos(5*a+phase)+.41f*Mathf.Cos(8*a-.67f*phase)
                                   +.31f*Mathf.Sin(13*a-.87f*phase);
                    splashRim[j] = new Vector2(edge,Mathf.Max(0,fingers));
                }
            }

            // From the bottom pole the rings run out under the splash, curl
            // over the rim and turn upwards into the tapered, rounded column.
            public void Shape(Vector3[] transient, Vector3[] vertices, float time, float pour,
                              Vector3 foot, float age, Vector3 lag, float noseHeight)
            {
                int top = transient.Length-1;
                int rows = 1+(top-1)/Sides;
                float spread = 1-Mathf.Pow(1-Mathf.Clamp01(age/.113f),2);
                float drain = 1-Ease(.12f,RecoveryTime,age);
                float column = 1-Ease(0,.143f,age);
                float crown = Ease(.012f,.105f,age)*(1-Ease(.13f,.26f,age));
                // Stretch downwards from the apex. The shrinking column flows
                // into a low mound, overlapping the returning character.
                float mound = Ease(.07f,.17f,age)*(1-Ease(.19f,.295f,age));
                float height = .21f+(3.76f-noseHeight)*column+.30f*mound;
                foot.y += .012f;
                transient[0] = pour==1 ? foot : Vector3.Lerp(vertices[0],foot,pour);
                var cap = foot+(Vector3.up*height+lag)*drain;
                transient[top] = pour==1 ? cap : Vector3.Lerp(vertices[top],cap,pour);
                int index = 1;
                for (int i=1; i<rows; i++)
                {
                    float s = i/(float)rows;
                    float angle = Mathf.Min(1,s/.13f)*Mathf.PI*.5f;
                    float under = Mathf.Sin(angle);
                    float rim = under*(1-Ease(.13f,.32f,s));
                    float h = Mathf.Max(0,(s-.32f)/.68f);
                    // Round the leading drop in flight, then flatten it on impact.
                    float nose = .15f*(1-Mathf.Cos(angle)) + .04f*Mathf.Min(1,s/.32f);
                    float y = Mathf.Lerp(nose,.19f*Ease(0,.32f,s),spread) + (height-.19f)*h;
                    float radius = StreamRadius(h)*under + 1.52f*spread*rim
                                 + .28f*mound*Mathf.Sin(Mathf.PI*h);

                    // Move folds down the stream, with smaller rolling creases
                    // tearing off its silhouette. Keep a smooth rounded tip.
                    float current = y + 5.6f*time + .1f*Phase;
                    float a = 2.4f*current + .56f*Mathf.Sin(3.9f*current);
                    float b = 4.2f*current + .31f*Mathf.Cos(2.5f*current);
                    float c = 7.2f*current + .42f*Mathf.Sin(a);
                    float d = 11.4f*current - .48f*Mathf.Cos(b);
                    var roll = new Vector4(Mathf.Cos(a),Mathf.Sin(a),Mathf.Sin(b),Mathf.Cos(b));
                    var fine = new Vector4(Mathf.Sin(c),Mathf.Cos(c),Mathf.Cos(d),Mathf.Sin(d));
                    float turbulence = (1-Ease(.81f,.99f,h))*column*Ease(0,.055f,h);
                    float splash = rim*spread;
                    float ridgeHeight = crown*Ease(.065f,.14f,s)*(1-Ease(.15f,.245f,s));
                    // A travelling constriction separates two lobes of the
                    // falling stream. Preserve its anchored foot and free tip.
                    float shift = .086f*turbulence;
                    float curlBias = .21f*Mathf.Sin(2*Mathf.PI*h)*turbulence;
                    radius *= 1+turbulence*(.16f*Mathf.Sin(12*h+1.2f*a)+.068f*Mathf.Cos(27*h+.7f*b));
                    var center = StreamBend(h)*lag + new Vector3(
                        shift*Mathf.Sin(.63f*a)+curlBias*Tip.x, y, shift*Mathf.Cos(.57f*b)+curlBias*Tip.y);
                    for (int j=0; j<Sides; j++,index++)
                    {
                        var dir = circle[j];
                        float ridge = Vector4.Dot(angular[j],roll);
                        float crease = Vector4.Dot(folds[j],fine);
                        float curl = Mathf.Max(0,.57f*ridge+.43f*crease);
                        float ripple = .067f*ridge+.039f*crease+.032f*curl*curl;
                        float edge = splashRim[j].x;
                        float r = radius*(1+turbulence*ripple+splash*edge);
                        float lip = splash*Ease(.04f,.13f,s)*Mathf.Max(0,.061f+.26f*edge+.038f*curl);
                        // The rim decelerates before the water behind it, forcing
                        // narrow fingers upwards and then inwards as it drains.
                        float fingers = splashRim[j].y;
                        lip += ridgeHeight*(.113f+.63f*fingers*fingers);
                        var p = center + new Vector3(dir.x*r,lip,dir.y*r);
                        Vector3 at = foot+p*drain;
                        transient[index] = pour==1 ? at : Vector3.LerpUnclamped(vertices[index],at,pour);
                    }
                }
            }
        }

        // The falling body hands its shape to this separate renderer at
        // impact. Subsequent dashes, turns and jumps cannot redirect it.
        internal sealed class Landing
        {
            const int Rows = 80;
            readonly Column column = new Column();
            readonly MeshRenderer display;
            readonly Mesh mesh;
            readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            readonly Vector3[] points = new Vector3[(Rows-1)*Sides+2];
            Vector3 tilt;
            float age, time;
            public bool Active => display.enabled;

            public Landing(WaterSplash owner, Material water)
            {
                var root = new GameObject("Landing surge") { layer = owner.gameObject.layer };
                root.transform.SetParent(owner.transform,false);
                display = root.AddComponent<MeshRenderer>();
                display.enabled = false;
                display.sharedMaterial = water;
                display.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mesh = new Mesh { name = "Collapsing water", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                var indices = Topology(Rows,out var uv);
                mesh.vertices = points;
                mesh.uv = uv;
                mesh.triangles = indices;
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                properties.SetFloat("_PlayerJump",1);
                properties.SetFloat("_Cascade",1);
            }

            public void Begin(LiquidSurface source, Vector3 point, Quaternion rotation,
                              Vector3 lag, float strength, float clock)
            {
                column.Begin(source.column.Phase);
                display.transform.SetPositionAndRotation(point,rotation);
                display.transform.localScale = Vector3.one*strength;
                tilt = Quaternion.Inverse(rotation)*lag;
                time = clock;
                age = 0;
                display.enabled = true;
                Advance(0);
            }

            public void Advance(float dt)
            {
                if (!Active) return;
                age += dt;
                if (age>=RecoveryTime)
                {
                    display.enabled = false;
                    return;
                }
                var bend = tilt*(1-Ease(0,.19f,age));
                column.Shape(points,null,time+age,1,Vector3.zero,age,bend,0);
                mesh.vertices = points;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                properties.SetFloat("_Clock",time+age);
                display.SetPropertyBlock(properties);
            }

            public void Dispose()
            {
                if (mesh) Object.Destroy(mesh);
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
                float amp = .034f*Agitation*Ease(0,.24f,sphere[i].x);
                var size = profiles[restForm,i];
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
            for (int i=1; i<Top; i++) vertices[i].z *= k;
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
            float bend = Agitation*.049f;
            float depth = Agitation*cap*.049f;
            return new Section {
                drift = new Vector3(
                    bend*(Mathf.Sin(a)+.53f*Mathf.Cos(b)+.23f*Mathf.Sin(c)),
                    Agitation*.059f*(.78f*Mathf.Sin(b*.77f)+.36f*Mathf.Sin(a+1.3f)),
                    bend*(.85f*Mathf.Cos(a-.55f)+.58f*Mathf.Sin(b+.33f)+.21f*Mathf.Cos(d))),
                stretch = depth*(.91f*Mathf.Cos(a+.45f)+.64f*Mathf.Sin(b)+.29f*Mathf.Cos(d)),
                lobes = depth*new Vector4(.69f*Mathf.Sin(c),.69f*Mathf.Cos(c),
                                         .34f*Mathf.Sin(d),.34f*Mathf.Cos(d)),
                roll = depth*new Vector2(Mathf.Cos(a),Mathf.Sin(a)),
                shear = depth*Mathf.Cos(b-.3f)
            };
        }

        void BuildForm(int form, float time, float flight=-1)
        {
            float length = Height[form];
            bool ball = form==Ball;
            float half = length*.5f;
            // Stretch the trailing pole upon release, then flatten briefly at
            // the apex. Reverse the taper before feeding the falling column.
            float pull = flight<0 || flight>=1 ? 0 : JumpStrain(flight);
            float split = Ease(.28f,.44f,flight)*(1-Ease(.51f,.71f,flight));
            float taper = pull*(.31f-.62f*Ease(.4f,.66f,flight));
            vertices[0] = new Vector3(form==Bow ? BowArc(1) : 0,-half,0);
            vertices[Top] = new Vector3(form==Bow ? BowArc(1) : 0,half,0);
            if (ball)
            {
                vertices[0] += Current(0,time,0).drift - Vector3.up*(pull+.8f*taper);
                vertices[Top] += Current(1,time,0).drift + Vector3.up*(pull-.8f*taper);
            }
            int index = 1;
            for (int i=1; i<Rings; i++)
            {
                float s = coordinate[i];
                float y = ball ? sphere[i].y : (s-.5f)*length;
                float r = sphere[i].x;
                var section = ball ? Current(s,time,r) : default;
                Vector2 size = profiles[form,i];
                if (flight>=0)
                {
                    // Inverse change in cross-sectional area for the local
                    // axial stretch. PreserveVolume corrects the residual.
                    size /= Mathf.Sqrt(1+pull-2*taper*y);
                    y += pull*y-taper*(y*y-.2f);
                    // The sphere still carries angular momentum at the apex.
                    // Swell one cheek before its satellite tears free.
                    float twist = split*r*Mathf.Sin(5.8f*s-7.4f*time+column.Phase);
                    section.drift += new Vector3(column.Tip.x,0,column.Tip.y)*(.22f*twist);
                    section.roll += column.Tip*(.14f*split*r);
                    section.lobes *= 1+1.29f*split;
                    section.shear += .11f*twist;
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
                float crest = Mathf.Max(0,s-.71f)*Height[Trident];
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
                vertices[i].x = vertices[i].x*k+1.16f*shift;
                vertices[i].y += .34f*shift;
                vertices[i].z *= k;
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
