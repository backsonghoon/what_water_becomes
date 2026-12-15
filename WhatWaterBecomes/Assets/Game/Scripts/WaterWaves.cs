using UnityEngine;

namespace WhatWaterBecomes
{
    // The wave travels in the surface's material coordinates. Each crest is
    // part of the same closed mesh, including the thin sheet below its lip.
    internal sealed class WaterWaves
    {
        readonly Vector3[] source;
        readonly Vector2[] oldSurf;
        readonly Vector4[] fine;
        float phase = 1;
        float turn, carried;

        // The silhouette responds immediately. The rest of the transition is
        // spent moving the displaced water into the two ends of the form.
        public float Reach => 1 - Mathf.Pow(1-phase,3)*(1-.8f*phase);
        public float Phase => phase;
        public bool Active => phase < 1;
        public Vector2[] Surf { get; }
        public float Surge => carried*(1-Reach) + Pulse*(1-carried*(1-Reach));
        float Pulse => Ease(0,.23f,phase)*(1-Ease(.36f,1,phase));

        public WaterWaves(int vertices, int sides)
        {
            source = new Vector3[vertices];
            Surf = new Vector2[vertices];
            oldSurf = new Vector2[vertices];
            fine = new Vector4[sides];
            for (int j=0; j<sides; j++)
            {
                float a = 2*Mathf.PI*j/sides;
                fine[j] = new Vector4(Mathf.Sin(7*a),Mathf.Cos(7*a),
                                      Mathf.Sin(11*a),Mathf.Cos(11*a));
            }
        }

        public void Begin(Vector3[] points, float time)
        {
            // Capture even a half-built crest. No reset to a rest mesh when
            // the player selects another form during a wave.
            System.Array.Copy(points,source,points.Length);
            carried = Surge;
            if (carried>0) System.Array.Copy(Surf,oldSurf,Surf.Length);
            else System.Array.Clear(oldSurf,0,oldSurf.Length);
            phase = 0;
            turn = time*1.47f;
        }

        public void Advance(float dt, float response)
        {
            phase = Mathf.Min(1,phase+dt/(1.9f*response));
        }

        static float Ease(float a, float b, float x) => Mathf.SmoothStep(0,1,(x-a)/(b-a));

        // Compact crest with a flat tangent at both edges.
        static float Ridge(float d)
        {
            float k = Mathf.Max(0,1-d*d);
            return k*k;
        }

        static Vector4 Harmonics(float a, float b, float first, float second)
        {
            return new Vector4(first*Mathf.Cos(a),first*Mathf.Sin(a),
                               second*Mathf.Cos(b),second*Mathf.Sin(b));
        }

        public void Deform(Vector3[] points, Vector2[] circle, Vector4[] angular, Vector2[] sphere)
        {
            float p = phase, reach = Reach;
            float carry = carried*(1-reach);
            float wave = Pulse*(1-carry);
            float front = 1.35f*p - .037f;
            int last = points.Length-1;
            points[0] = Vector3.LerpUnclamped(source[0],points[0],reach);
            points[last] = Vector3.LerpUnclamped(source[last],points[last],reach);
            var axis = new Vector2(Mathf.Cos(turn),Mathf.Sin(turn));
            int index = 1;
            for (int i=1; i<sphere.Length; i++)
            {
                float u = 2f*i/sphere.Length-1;
                float cap = sphere[i].x;
                float bend = 2.2f*u + turn;
                float roll = 2.7f*p + 5.4f*u + .81f*Mathf.Sin(bend);
                var swell = Harmonics(turn+roll,.81f*turn-.63f*roll,.72f,.39f);
                var chop = Harmonics(1.63f*roll+turn,turn*2.1f-1.9f*roll,.66f,.34f);
                var warp = Harmonics(bend-1.54f*p,2.3f*bend+2*p,.086f,.051f);
                float skew = .084f*Mathf.Sin(bend+1.7f*p);
                float sway = .06f*cap*wave;
                Vector3 curl = new Vector3(sway*Mathf.Sin(14*u-8*p+turn),0,
                                            sway*Mathf.Cos(17*u-9*p-turn));

                // Hold back a fraction of the thickness ahead of the crest.
                // Width fills in from the middle out as its water returns.
                var center = .5f*(points[index]+points[index+circle.Length/2]);
                for (int j=0; j<circle.Length; j++,index++)
                {
                    float broad = Vector4.Dot(angular[j],swell);
                    float fineWave = Vector4.Dot(fine[j],chop);
                    float offset = cap*(skew + Vector4.Dot(angular[j],warp)
                                      + .114f*Vector2.Dot(circle[j],axis)+.034f*fineWave);
                    float d = Mathf.Abs(u+offset)-front;
                    float lip = Ridge(9.65f*d);
                    float sheet = Ridge(3.9f*(d+.036f));
                    float wake = Ridge(6.8f*(d+.234f));
                    float fingers = Mathf.Max(0,.46f+.69f*broad+.31f*fineWave);
                    float height = .33f+.38f*fingers+.58f*fingers*fingers;
                    float ripple = .074f*broad+.043f*fineWave;
                    // A broad, thin sheet feeds a taller curled edge. Its
                    // trailing ripple collapses back onto the new profile.
                    float radius = ((.29f*sheet+1.02f*lip)*height
                                  + .205f*wake*(1-.66f*broad) + ripple)*wave*cap;
                    Vector3 target = points[index];
                    float thin = .46f*wave*Ease(-.12f,.09f,d);
                    target.x += (center.x-target.x)*thin;
                    target.z += (center.z-target.z)*thin;
                    Vector3 v = Vector3.LerpUnclamped(source[index],target,reach);
                    v.x += circle[j].x*radius + curl.x;
                    v.z += circle[j].y*radius + curl.z;
                    v.y += radius*(.16f*broad+.19f*u);
                    points[index] = v;
                    // x marks the breaking rim, y the retreating, aerated water.
                    Surf[index] = oldSurf[index]*(1-reach) + wave*cap*new Vector2(
                        lip*Mathf.Min(1,height), .57f*sheet+.43f*wake);
                }
            }
        }
    }
}
