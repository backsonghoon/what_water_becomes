using UnityEngine;
using static WhatWaterBecomes.WaterForms;

namespace WhatWaterBecomes
{
    // A material point keeps the same neighbours throughout the morph. The only
    // seams in the parameterization are the poles, each represented by one vertex.
    internal sealed class LiquidSurface
    {
        const int Rings = 256;
        const int Sides = 128;
        const int Top = (Rings - 1) * Sides + 1;
        const float BallVolume = 4f * Mathf.PI / 3f;

        readonly Vector3[] vertices = new Vector3[Top+1];
        // Immutable reference pose for the current non-spherical shape.
        readonly Vector3[] rest = new Vector3[Top+1];
        int restForm;
        readonly int[] triangles = new int[(Rings-1)*Sides*6];
        readonly Vector2[,] profiles = new Vector2[Count+1,Rings];
        readonly float[] coordinate = new float[Rings];
        readonly float[] flutes = new float[Top+1];
        readonly Vector2[] sphere = new Vector2[Rings];
        readonly Vector2[] circle = new Vector2[Sides];
        readonly Vector4[] angular = new Vector4[Sides];

        public Mesh Mesh { get; }
        public WaterSplash Splash { get; private set; }
        public void EnableSplash() => Splash = new WaterSplash(Sides);
        public float Agitation { get; set; } = 1;
        public WaterWaves Flow { get; } = new WaterWaves(Top+1,Sides);
        public void BeginWave(float time)
        {
            Splash?.Begin();
            Flow.Begin(vertices,time);
        }

        public LiquidSurface()
        {
            Mesh = new Mesh { name = "Continuous water surface", hideFlags = HideFlags.DontSave };
            Mesh.MarkDynamic();
            var uv = new Vector2[vertices.Length];
            uv[Top] = Vector2.up;

            for (int j = 0; j < Sides; j++)
            {
                float a = j * (2 * Mathf.PI / Sides);
                circle[j] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                angular[j] = new Vector4(Mathf.Sin(3*a),Mathf.Cos(3*a),Mathf.Sin(5*a),Mathf.Cos(5*a));
            }

            int n = 0;
            for (int i = 1; i < Rings; i++)
            {
                float t = i / (float)Rings;
                float y = -Mathf.Cos(Mathf.PI*t);
                sphere[i] = new Vector2(Mathf.Sin(Mathf.PI*t), y);
                float s = .72f*t + .14f*(1+y);
                coordinate[i] = s;
                profiles[Ball,i] = Vector2.one*sphere[i].x;
                for (int id=Sword; id<=Count; id++) profiles[id,i] = Sample(id,s);
                int row = 1 + (i-1)*Sides;
                for (int j = 0; j < Sides; j++)
                {
                    int a = row+j, b = row+(j+1)%Sides;
                    int c = i == Rings-1 ? Top : a+Sides;
                    int d = i == 1 ? 0 : b-Sides;
                    triangles[n++] = a; triangles[n++] = c; triangles[n++] = b;
                    triangles[n++] = a; triangles[n++] = b; triangles[n++] = d;
                    uv[a] = new Vector2(circle[j].x, s);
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

        // In camera coordinates a vertex at depth z needs a camera distance of
        // at least |y| / tan(fov/2) - z. Sample each ring with a framing margin.
        public float FitDistance(Quaternion relative, float tan, float aspect)
        {
            var m = Matrix4x4.Rotate(relative);
            float xScale = 1/(tan*aspect*.86f), yScale = 1/(tan*.727f);
            float need = 0;
            var pose = !Flow.Active && restForm != 0 ? rest : vertices;
            for (int i=0; i<Top+4; i+=4)
            {
                var v = pose[Mathf.Min(i,Top)];
                float x = Mathf.Abs(m.m00*v.x + m.m01*v.y + m.m02*v.z)*xScale;
                float y = Mathf.Abs(m.m10*v.x + m.m11*v.y + m.m12*v.z)*yScale;
                float z = m.m20*v.x + m.m21*v.y + m.m22*v.z;
                need = Mathf.Max(need,Mathf.Max(x,y)-z);
            }
            return need;
        }

        static float Ease(float a, float b, float t)
        {
            float u = Mathf.Clamp01((t-a)/(b-a));
            return u*u*(3-2*u);
        }

        public void Update(int form, float time)
        {
            if (form==Ball)
            {
                restForm = 0;
                BuildForm(Ball,time);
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
            Splash?.Update(Flow,vertices);
            Mesh.vertices = vertices;
            Mesh.RecalculateNormals();
            Mesh.RecalculateBounds();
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

        void BuildForm(int form, float time)
        {
            float length = Height[form];
            bool ball = form==Ball;
            float half = length*.5f;
            vertices[0] = new Vector3(form==Bow ? BowArc(1) : 0,-half,0);
            vertices[Top] = new Vector3(form==Bow ? BowArc(1) : 0,half,0);
            if (ball)
            {
                vertices[0] += Current(0,time,0).drift;
                vertices[Top] += Current(1,time,0).drift;
            }
            int index = 1;
            for (int i=1; i<Rings; i++)
            {
                float s = coordinate[i];
                float y = ball ? sphere[i].y : (s-.5f)*length;
                float r = sphere[i].x;
                var section = ball ? Current(s,time,r) : default;
                Vector2 size = profiles[form,i];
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
