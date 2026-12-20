using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace WhatWaterBecomes
{
    // The wave travels in the surface's material coordinates. Each crest is
    // part of the same closed mesh, including the thin sheet below its lip.
    internal sealed class WaterWaves
    {
        // Reuse the job's storage between morphs. It runs synchronously so
        // spray can sample this frame's exact rim before releasing a jet.
        CrestJob crest;
        // One private sequence per body. Sample it only when the player
        // chooses a new shape so the flow stays coherent at any frame rate.
        readonly System.Random random = new System.Random();
        readonly Vector4[] currents;
        float swellAngle, chopAngle, twist, peak = .42f, meeting, backwash;
        float phase = 1;
        float turn, carried, lastTravel, energy, curlRate, breaker;

        // One clock drives the silhouette, thickness, ripples and framing.
        public float Reach { get; private set; } = 1;
        public bool Active => phase < 1;
        public float Phase => phase;
        // Fractional ring coordinates of the two breaking wave fronts.
        public float[] Rim { get; }
        public NativeArray<Vector2> Surf => crest.surf;
        public float Surge => carried*(1-Reach) + Pulse*(1-carried*(1-Reach));
        float Pulse => Ease(0,peak,Reach)*(1-Ease(peak,1,Reach));

        // Separate the journey of a thin crest from the full morph distance.
        // Otherwise a crest can cross several rows of vertices in one frame.
        float Front => Mathf.Lerp(.125f,.585f,Reach);
        public float Travel => carried>0 ? Mathf.Lerp(lastTravel,Front,Ease(0,peak,Reach)) : Front;

        public WaterWaves(int sides)
        {
            Rim = new float[2*sides];
            currents = new Vector4[sides];
        }

        public void Dispose() => crest.Dispose();

        public void Begin(Vector3[] points, float time)
        {
            // Capture even a half-built crest. No reset to a rest mesh when
            // the player selects another form during a wave.
            if (!crest.points.IsCreated) crest.Allocate(points.Length,currents.Length);
            crest.source.CopyFrom(points);
            lastTravel = Travel;
            carried = Surge;
            if (carried>0) crest.oldSurf.CopyFrom(crest.surf);
            phase = Reach = 0;
            turn = Mathf.Repeat(time*1.47f + Range(0,2*Mathf.PI),2*Mathf.PI);
            swellAngle = Range(0,2*Mathf.PI);
            chopAngle = Range(0,2*Mathf.PI);
            twist = (random.Next(2)==0 ? -1 : 1)*Range(.78f,1.33f);
            peak = Range(.37f,.48f);
            meeting = Range(.52f,.71f);
            backwash = Range(.79f,1.25f);
            energy = Range(.99f,1.26f);
            curlRate = Range(2.65f,4.42f);
            breaker = Range(0,2*Mathf.PI);
        }

        float Range(float lo, float hi) => Mathf.Lerp(lo,hi,(float)random.NextDouble());

        // A returning front moves down the sheet towards the outgoing lip.
        // Adjacent arcs share timing and momentum. A curved seam of white
        // water travels around the body as the two fronts coalesce.
        void SampleCurrents()
        {
            float drift = twist*(Reach-.4f);
            for (int j=0; j<currents.Length; j++)
            {
                float a = j*(2*Mathf.PI/currents.Length);
                float eddy = Mathf.Sin(2*a+swellAngle+2.1f*drift);
                float chop = Mathf.Cos(5*a+chopAngle-3.2f*drift);
                float join = meeting + .068f*eddy + .036f*chop;
                float gap = (.32f+.045f*eddy)*(1-Ease(.11f,join,Reach));
                float force = backwash*(.74f+.39f*eddy+.22f*chop);
                float impact = force*Ridge(4.2f*(Reach-join+.053f));
                currents[j] = new Vector4(gap,force,impact,Mathf.Sin(3*a+breaker-curlRate*drift));
            }
        }

        public void Advance(float dt, float duration, AnimationCurve progress)
        {
            if (!Active) return;
            phase += dt/Mathf.Max(duration,.01f);
            // Round accumulated frame time at exact 30/60/120 Hz boundaries.
            if (phase >= 1-1e-6f) phase = 1;
            Reach = phase==1 ? 1 : Mathf.Clamp01(progress.Evaluate(phase));
        }

        static float Ease(float a, float b, float x) => Mathf.SmoothStep(0,1,(x-a)/(b-a));

        // The crest joins the sheet with zero slope and curvature.
        static float Ridge(float d)
        {
            float k = Mathf.Max(0,1-d*d);
            return k*k*k;
        }

        static Vector4 Harmonics(float a, float b, float first, float second)
        {
            return new Vector4(first*Mathf.Cos(a),first*Mathf.Sin(a),
                               second*Mathf.Cos(b),second*Mathf.Sin(b));
        }

        public void Deform(Vector3[] points, Vector2[] circle, Vector4[] angular, Vector2[] sphere, bool revealFace)
        {
            SampleCurrents();
            crest.points.CopyFrom(points);
            crest.currents.CopyFrom(currents);
            crest.reach = Reach;
            crest.p = Front;
            crest.wave = Pulse*(1-carried*(1-Reach));
            crest.turn = turn;
            crest.twist = twist;
            crest.swellAngle = swellAngle;
            crest.chopAngle = chopAngle;
            crest.curlRate = curlRate;
            crest.energy = energy;
            crest.revealFace = revealFace;
            crest.resume = carried>0;
            if (!crest.circle.IsCreated) crest.SetProfile(circle,angular,sphere);
            crest.Run();
            crest.points.CopyTo(points);
            crest.rim.CopyTo(Rim);
        }

        [BurstCompile]
        struct CrestJob : IJob
        {
            [ReadOnly] public NativeArray<Vector3> source;
            [ReadOnly] public NativeArray<Vector2> oldSurf, circle, sphere;
            [ReadOnly] public NativeArray<Vector4> angular, currents, fine, ripples;
            public NativeArray<Vector3> points;
            public NativeArray<Vector2> surf;
            public NativeArray<float> rim, previousRow;
            public float reach, p, wave, turn, twist, swellAngle, chopAngle, curlRate, energy;
            public bool revealFace, resume;

            public void Allocate(int count, int sides)
            {
                source = new NativeArray<Vector3>(count,Allocator.Persistent);
                points = new NativeArray<Vector3>(count,Allocator.Persistent);
                surf = new NativeArray<Vector2>(count,Allocator.Persistent);
                oldSurf = new NativeArray<Vector2>(count,Allocator.Persistent);
                rim = new NativeArray<float>(2*sides,Allocator.Persistent);
                previousRow = new NativeArray<float>(sides,Allocator.Persistent);
                currents = new NativeArray<Vector4>(sides,Allocator.Persistent);
            }

            public void SetProfile(Vector2[] directions, Vector4[] angles, Vector2[] profile)
            {
                circle = new NativeArray<Vector2>(directions,Allocator.Persistent);
                angular = new NativeArray<Vector4>(angles,Allocator.Persistent);
                sphere = new NativeArray<Vector2>(profile,Allocator.Persistent);
                ripples = new NativeArray<Vector4>(circle.Length,Allocator.Persistent);
                fine = new NativeArray<Vector4>(circle.Length,Allocator.Persistent);
                for (int j=0; j<circle.Length; j++)
                {
                    float a = 2*Mathf.PI*j/circle.Length;
                    ripples[j] = new Vector4(Mathf.Sin(14*a),Mathf.Cos(14*a),
                                             Mathf.Sin(19*a),Mathf.Cos(19*a));
                    fine[j] = new Vector4(Mathf.Sin(7*a),Mathf.Cos(7*a),
                                          Mathf.Sin(11*a),Mathf.Cos(11*a));
                }
            }

            public void Dispose()
            {
                if (!points.IsCreated) return;
                source.Dispose();
                points.Dispose();
                surf.Dispose();
                oldSurf.Dispose();
                rim.Dispose();
                previousRow.Dispose();
                currents.Dispose();
                if (!circle.IsCreated) return;
                circle.Dispose();
                angular.Dispose();
                sphere.Dispose();
                ripples.Dispose();
                fine.Dispose();
            }

            public void Execute()
            {
                float lift = .22f*Mathf.Cos(5*p-.91f);
                int last = points.Length-1;
                points[0] = Vector3.Lerp(source[0],points[0],reach);
                points[last] = Vector3.Lerp(source[last],points[last],reach);
                var axis = new Vector2(Mathf.Cos(turn),Mathf.Sin(turn));
                int index = 1;
                for (int j=0; j<circle.Length; j++) previousRow[j] = -1;
                for (int i=1; i<sphere.Length; i++)
                {
                    float u = 2f*i/sphere.Length-1;
                    float cap = sphere[i].x;
                    // Compress along the axis as the water spreads, then release
                    // the same volume into the silhouette. Both poles stay free.
                    float squeeze = .62f*wave*u*(1-u*u);
                    float bend = 2.2f*u + turn;
                    float roll = curlRate*p*twist + 5.4f*u + .81f*Mathf.Sin(bend);
                    var swell = Harmonics(swellAngle+roll,turn-.63f*roll,.65f,.40f);
                    var chop = Harmonics(1.63f*roll+chopAngle,turn-1.9f*roll,.63f,.37f);
                    var riffle = Harmonics(24*u-8*p+swellAngle,39*u+9*p+chopAngle,.61f,.39f);
                    var warp = Harmonics(bend-1.54f*p,2.3f*bend+2*p,.061f,.027f);
                    float skew = .084f*Mathf.Sin(bend+1.7f*p);
                    float sway = .084f*cap*wave;
                    Vector3 curl = new Vector3(sway*Mathf.Sin(14*u-8*p+turn),0,
                                                sway*Mathf.Cos(17*u-9*p-turn));

                    // Draw water out of the whole cross section, including the
                    // old shape. Work around each ring's own centre so bent
                    // profiles can spread in every direction without drifting.
                    int opposite = index+circle.Length/2;
                    var start = source[index]+source[opposite];
                    var end = points[index]+points[opposite];
                    var center = .5f*Vector3.Lerp(start,end,reach);
                    for (int j=0; j<circle.Length; j++,index++)
                    {
                        var current = currents[j];
                        float broad = Vector4.Dot(angular[j],swell);
                        float fineWave = Vector4.Dot(fine[j],chop);
                        float ripple = Vector4.Dot(ripples[j],riffle);
                        float offset = cap*(skew + Vector4.Dot(angular[j],warp)
                                          + .122f*Vector2.Dot(circle[j],axis)+.014f*fineWave+.006f*ripple);
                        float d = Mathf.Abs(u+offset)-p;
                        // Follow the same warped lip as the surface, interpolating
                        // across rows instead of jumping to a nearest vertex.
                        float before = previousRow[j], now = u+offset;
                        if (before < -p && now >= -p)
                            rim[j] = i-1 + (-p-before)/(now-before);
                        if (before < p && now >= p)
                            rim[j+circle.Length] = i-1 + (p-before)/(now-before);
                        previousRow[j] = now;
                        float lip = Ridge(9.2f*d);
                        float sheet = Ridge(4.0f*(d+.048f));
                        float wake = Ridge(6.4f*(d+.246f));
                        float returning = Ridge(8.6f*(d-current.x))*current.y;
                        float collision = current.z*Ridge(6.5f*(d-.015f));
                        float fingers = Mathf.Max(0,.46f+.64f*broad+.37f*fineWave);
                        // A cross-current hits one flank before the other. Its
                        // crest overtakes the lip and lifts alternate sections.
                        float breakerLift = current.w*u + .45f*current.z;
                        float height = .41f+.52f*fingers+.37f*fingers*fingers;
                        height *= energy*(1+.29f*breakerLift);
                        // A thinner sheet lets the lip travel farther without
                        // adding water. Its wake fills from the centre outwards,
                        // with the tips thickening last as the crest folds back.
                        float crest = (.37f*sheet+2.08f*lip)*height;
                        crest += returning*(.57f-.21f*broad+.16f*fineWave);
                        crest += collision*(.27f+.20f*current.w+.14f*fineWave);
                        // Short corrugations break up the raised edge but remain
                        // attached to it. Keep a broad lip as the fingers rise.
                        crest += (.30f*lip+.19f*returning+.24f*collision)*ripple;
                        float high = Mathf.Max(0,crest-2.53f);
                        crest -= high*high/(high+1.63f);
                        float radius = (crest + .23f*wake*(1-.56f*broad)
                                     + .048f*broad+.033f*fineWave)*wave*cap;
                        float thin = wave*(.36f+.37f*Ease(-.17f,.07f,d));
                        Vector3 v = Vector3.Lerp(source[index],points[index],reach);
                        // Sweep the rim tangentially and turn the far edge over
                        // as the swell breaks. The root stays with its material ring.
                        float sweep = twist*(.092f*radius + wave*(.056f*current.w*sheet
                                          - .093f*returning + .06f*collision*current.w));
                        float radial = 1-.5f*sweep*sweep;
                        var dir = circle[j];
                        v.x += (center.x-v.x)*thin + (dir.x*radial-dir.y*sweep)*radius + curl.x;
                        v.z += (center.z-v.z)*thin + (dir.y*radial+dir.x*sweep)*radius + curl.z;
                        float rollUp = .10f*Vector2.Dot(dir,axis)+.089f*broad+.083f*breakerLift;
                        float rise = radius*(lift+.17f*u-.11f*broad + radius*rollUp);
                        // Let the crest turn over before it can yank the camera.
                        v.y += rise/Mathf.Sqrt(1+1.45f*rise*rise) - squeeze;
                        // Pull the two streams together and lift just the mixing
                        // region. The signed curl reverses on the opposite flank.
                        v.y += wave*cap*(.18f*collision*current.w - .16f*u*returning
                                         + .055f*ripple*(lip+returning));
                        // As the character returns, split the two crests around
                        // its cheeks. Keep this part of the original ball intact
                        // so the face can ride the core instead of a breaking lip.
                        if (revealFace)
                        {
                            float window = Ease(.12f,.71f,dir.y)*(1-Ease(.39f,.86f,Mathf.Abs(u)));
                            v = Vector3.LerpUnclamped(v,points[index],window);
                        }
                        points[index] = v;
                        // x marks the breaking rim, y the retreating, aerated water.
                        Vector2 previous = resume ? oldSurf[index]*(1-reach) : default;
                        surf[index] = previous + wave*cap*new Vector2(
                            lip*Mathf.Min(1,height)+.48f*returning,
                            .53f*sheet+.42f*wake+.32f*returning+.93f*collision);
                    }
                }
            }
        }
    }
}
