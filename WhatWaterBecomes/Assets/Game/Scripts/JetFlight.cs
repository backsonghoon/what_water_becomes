using UnityEngine;

namespace WhatWaterBecomes
{
    // The nozzle is the only point attached to the player. Each slice of
    // water keeps the launch position, bearing and arc it had at the lip.
    internal sealed class JetFlight
    {
        public const float Radius = .77f;
        const float RangeTiles = 4;
        // Cubic metres per second at full pressure, independent of the
        // cosmetic spray budget, frame rate, turn rate and stretched skin.
        const double Discharge = 2.4;
        // Raise the exit speed with the reach to keep the time to impact.
        const float Speed = 54;
        public const float Horizontal = Speed*.70710678f;
        const float ContactRadius = .66f;
        const float FloorSkin = .05f;
        // At the course tile size, emissions are about 3 ms apart.
        // The extra history covers the last falling section beyond a ledge.
        // 108 samples to the end of Trace, plus as many as 27 new
        // launches before Sample on an 80 ms frame at the course tile size.
        const int Steps = 90, History = 144;
        public const int Capacity = History+2;

        struct Parcel
        {
            public Vector3 origin, heading;
            public float curve, end, width, crest, tear, peel;
            public double volume;
            public int stream;
            public Vector2 bias;
            public bool torn, swept, burst, water;
            public RaycastHit hit;

            public Vector3 Velocity(float s) => Horizontal*(heading+Vector3.up*(1-2*curve*s));

            public Vector3 Point(float s) =>
                origin+heading*s+Vector3.up*(s*(1-curve*s));
        }

        public struct Slice
        {
            public Vector3 center, spine, flow, side, up;
            public float distance, radius, contactRadius, crest, arc, stretch;
            public Vector2 bias;
            public bool split;
            public Vector4 plane;

            // Near a wall the open mouth can overlap the contact plane.
            // Release from the same clipped side as the visible stream.
            public Vector3 ReleaseCenter
            {
                get
                {
                    Vector3 normal = plane;
                    return center+normal*Mathf.Max(0,plane.w-Vector3.Dot(center,normal));
                }
            }
        }

        readonly Parcel[] history = new Parcel[History];
        readonly RaycastHit[] intersections = new RaycastHit[8];
        readonly WaterSplash spray;
        public readonly Slice[] rows = new Slice[Capacity];
        public int Count { get; private set; }
        public float TileSize { get; private set; }
        public RaycastHit Hit { get; private set; }
        public bool WetHit { get; private set; }
        public Vector3 Incoming { get; private set; }
        public float ImpactCrest { get; private set; }
        int head, count, stream;
        float spacing, range, remainder, seed;
        float pulseStart, pulseEnd, nextBurst;
        Vector3 previousLoad, load;
        Vector3 lastMouth, lastHeading;
        bool spinning;

        public JetFlight(WaterSplash spray) => this.spray = spray;

        public void Begin(float tile)
        {
            spinning = false;
            TileSize = tile;
            range = RangeTiles*tile;
            spacing = range/Steps;
            // Start the leading hemisphere inside the mouth.
            remainder = spacing-Radius*Horizontal/Speed;
            seed = spray.Range(0,100);
            load = default;
            pulseEnd = 0;
            nextBurst = spray.Range(.32f,.68f);
        }

        // Several sheets can leave the lip in one frame. Sample the same
        // launch history as the column, never across a dash discontinuity.
        public (Vector3 mouth, Vector3 heading, float crest) LaunchAt(float delay)
        {
            int i = Mathf.RoundToInt((delay*Horizontal-remainder)/spacing);
            if (i>=0 && i<count)
            {
                ref var p = ref history[(head+History-i)%History];
                if (p.stream==stream) return (p.origin,p.heading,p.crest);
            }
            return (lastMouth,lastHeading,count>0 ? history[head].crest : 0);
        }

        public float Floor(Vector3 p)
        {
            if (Physics.Raycast(p+Vector3.up*FloorSkin,Vector3.down,out var hit,Mathf.Infinity,
                                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && hit.collider is not CharacterController) return hit.point.y;
            return WaterPlayer.FoundationHeight;
        }

        // Interpolate between short, irregular changes of pressure at the
        // lip. All the launches between two frames sample the same timeline.
        Vector3 Pressure(float time)
        {
            if (time>=pulseEnd)
            {
                pulseStart = pulseEnd>0 ? pulseEnd : time;
                pulseEnd = pulseStart+spray.Range(.035f,.079f);
                previousLoad = load;
                float angle = spray.Range(0,2*Mathf.PI);
                var turn = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*spray.Range(.35f,1);
                load = new Vector3(turn.x,turn.y,spray.Range(-1.16f,1.31f));
            }
            float u = Mathf.SmoothStep(0,1,(time-pulseStart)/(pulseEnd-pulseStart));
            return Vector3.Lerp(previousLoad,load,u);
        }

        // Freeze the trajectory at launch. In horizontal distance s a
        // 45-degree ballistic trajectory is y = y0 + s - k*s². Choose k
        // so the leading surface reaches the ground at the requested range.
        void Launch(Vector3 origin, Vector3 heading, float time)
        {
            float spread = count>0 && history[head].stream==stream ?
                (heading-history[head].heading).magnitude/spacing : 0;
            // The first sample of a sweep can still have the old bearing.
            if (spinning) spread = Mathf.Max(spread,WaterSpin.AngularSpeed/Horizontal);
            head = (head+1)%History;
            count = Mathf.Min(History,count+1);
            ref var p = ref history[head];
            // Keep the ground below tall props as the range reference.
            // On an uphill shot the probe can start under the terrain and
            // see only the hidden foundation. Retry from above the valley,
            // capping the rise so Trace still hits the face of a cliff.
            var target = origin+heading*range+Vector3.up*1.2f;
            float floor = Floor(target);
            if (floor<=WaterPlayer.FoundationHeight+.001f)
                floor = Mathf.Min(target.y+FloorSkin,spray.Wake.Terrain.Height(target));
            p = new Parcel {
                origin=origin, heading=heading, stream=stream, swept=spinning,
                volume=Discharge*(count==1 ? Radius/Speed : spacing/Horizontal),
                curve=(range+origin.y-floor-ContactRadius)/(range*range)
            };

            // The tilt and width travel with this water. Short ripples
            // break up stretches where successive pressures are similar.
            var pressure = Pressure(time);
            float ripple = Mathf.PerlinNoise(seed,time*33)-.5f;
            p.bias = new Vector2(pressure.x,pressure.y);
            p.crest = pressure.z+1.46f*ripple;
            p.width = Radius*Mathf.Clamp(.97f+.30f*p.crest,.64f,1.37f);
            // Neighbouring launches diverge by (s + nozzle depth) * spread.
            // A whip-thin sheet breaks into independent tumbling drops.
            p.tear = Mathf.Max(1.3f,(4.82f+.66f*p.crest)/Mathf.Max(.01f,spread)-.68f);
            Trace(ref p);
            if (p.tear>p.end-.48f) p.tear = float.PositiveInfinity;
            // Spin has its own whole-column breakup. On a steady stream,
            // release just the outer edge, at a different point per parcel.
            if (spinning || p.tear<=p.end || p.end<=1.5f) return;
            // Pick a raised crest after a quiet interval. Tag one launch
            // so the burst stays on its old path when the player turns.
            if (time>=nextBurst && p.crest>.36f && p.end>4)
            {
                p.burst = true;
                p.peel = spray.Range(.29f,.71f)*p.end;
                nextBurst = time+spray.Range(.43f,1.07f);
            }
            else p.peel = spray.Range(.48f,.73f*p.end);
        }

        // Even a nearly tangential shot can start with the sphere over
        // a wall. Sweep from inside the body and skip the player capsule.
        bool Sweep(Vector3 from, Vector3 delta, float length, out RaycastHit contact)
        {
            contact = default;
            // Slightly overlap chords to catch tangencies at a seam.
            int hits = Physics.SphereCastNonAlloc(from,ContactRadius,delta/length,intersections,length+.006f,
                                                  Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for (int j=0; j<hits; j++)
            {
                ref var hit = ref intersections[j];
                if (hit.distance<=0 || hit.collider is CharacterController) continue;
                if (!contact.collider || hit.distance<contact.distance) contact = hit;
            }
            return contact.collider;
        }

        // The course is static. Sweep each launch once, including the
        // ascent over stairs, the apex under bridges and the descending arc.
        void Trace(ref Parcel p)
        {
            const int chords = 10;
            float step = range/chords;
            var back = 1.22f*p.heading;
            if (Sweep(p.origin-back,back,back.magnitude,out p.hit)) return;
            var start = p.origin;
            for (int i=0; i<chords+2; i++)
            {
                // The separated spray traces its own flight. Keep a full
                // contact radius past the break for nearby walls and steps.
                if (p.swept && step*i>=p.tear+ContactRadius) break;
                var next = p.Point(step*(i+1));
                var delta = next-start;
                float span = delta.magnitude;
                if (Sweep(start,delta,span,out p.hit))
                {
                    p.end = step*(i+p.hit.distance/span);
                    // The sphere gives a blended normal right on a stair
                    // edge. Seat the foam on the tread just inside it.
                    var n = p.hit.normal;
                    if (n.y>.64f && n.y<.9999f)
                    {
                        var over = p.hit.point+.08f*Vector3.up-.024f*n;
                        if (p.hit.collider.Raycast(new Ray(over,Vector3.down),out var tread,.14f)
                            && tread.normal.y>.64f) p.hit = tread;
                    }
                    return;
                }
                start = next;
            }
            p.end = step*(chords+2);
        }

        void Scatter(in Parcel p, float s, float elapsed, float radius, double volume=0)
        {
            spray.TearJet(p.Point(s),p.Velocity(s),p.curve*Horizontal*Horizontal,
                          (p.end-s)/Horizontal,elapsed,radius,p.swept,volume);
        }

        // A dash can snap the nozzle away in a single frame. Let the
        // unsupported edge shed water without steering the old stream.
        void Separate(float elapsed)
        {
            for (int i=0; i<count; i++)
            {
                ref var p = ref history[(head+History-i)%History];
                float s = remainder+i*spacing;
                if (p.stream!=stream || s>=p.end || s>=p.tear || s>=2*Radius) break;
                float loss = 1-Mathf.SmoothStep(0,1,s/(2*Radius));
                if (i%2==0 && loss>.12f) Scatter(p,s,elapsed,p.width*Mathf.Sqrt(loss));
                p.width *= 1-.55f*loss;
                p.crest += .51f*loss;
            }
            stream++;
        }

        // A few straight launches can slip between successive spins. Tear
        // the unsupported column over part of a turn, before it can land
        // as a separate jet. Keep each parcel's original ballistic path.
        void Shear()
        {
            for (int i=0; i<count; i++)
            {
                ref var p = ref history[(head+History-i)%History];
                float s = remainder+i*spacing;
                if (p.stream!=stream) break;
                if (s>=p.end || s>=p.tear) continue;
                float travel = Horizontal*WaterSpin.Period*(.38f+.07f*p.crest);
                p.swept = true;
                p.tear = Mathf.Min(p.tear,s+Mathf.Min(travel,.8f*(p.end-s)));
            }
        }

        // Interpolate only the nozzle poses between input samples. Unwrap
        // the spin before interpolating so even a slow frame gets the full
        // sweep. An instantaneous pivot starts a separate stream.
        public void Pour(Vector3 mouth, Vector3 heading, float age, float dt, float elapsed,
                         float spinDegrees, bool pivot)
        {
            bool first = Count==0;
            if (spinDegrees>0 && !spinning) Shear();
            spinning = spinDegrees>0;
            if (first)
            {
                lastMouth = mouth;
                lastHeading = heading;
            }
            float angle = Vector3.SignedAngle(lastHeading,heading,Vector3.up);
            float turn = first ? 0 : spinDegrees+Mathf.DeltaAngle(spinDegrees,angle);
            if (pivot && Mathf.Abs(turn)>42)
            {
                Separate(elapsed);
                turn = 0;
                lastMouth += (heading-lastHeading)*.7f;
                lastHeading = heading;
            }
            float advance = Horizontal*elapsed;
            remainder += advance;
            while (remainder>=spacing)
            {
                remainder -= spacing;
                float delay = remainder/Horizontal;
                float u = Mathf.Clamp01(1-delay/dt);
                var bearing = Quaternion.AngleAxis(turn*u,Vector3.up)*lastHeading;
                var origin = Vector3.Lerp(lastMouth-.7f*lastHeading,mouth-.7f*heading,u)+.7f*bearing;
                Launch(origin,bearing,age-delay);
            }
            lastMouth = mouth;
            lastHeading = heading;
            Sample(mouth,heading,advance);
            Frame();
        }

        // The solid sweep remains valid for the life of a parcel. Water,
        // however, can rise or recede after launch. Trace only the part of
        // the descending arc actually travelled this frame, stopping at
        // the first of the moving surface, breakup and solid contact.
        void MeetWater(ref Parcel p,float s,float advance)
        {
            if (p.curve<=0) return;
            float end = Mathf.Min(Mathf.Min(s,p.end),p.tear);
            float start = Mathf.Max(s-advance,.5f/p.curve);
            if (end<=start) return;
            float low = start;
            int steps = Mathf.CeilToInt((end-start)/.16f);
            for (int j=1;j<=steps;j++)
            {
                float high = Mathf.Lerp(start,end,(float)j/steps);
                var at = p.Point(high);
                if (!spray.Wake.SurfaceAt(at,out float y) || at.y-ContactRadius>y)
                {
                    low = high;
                    continue;
                }
                for (int k=0;k<5;k++)
                {
                    float t = .5f*(low+high);
                    var mid = p.Point(t);
                    if (spray.Wake.SurfaceAt(mid,out float surface) && mid.y-ContactRadius<=surface)
                    {
                        high = t;
                        at = mid;
                        y = surface;
                    }
                    else low = t;
                }
                p.end = high;
                at.y = y;
                p.hit.point = at;
                p.hit.normal = Vector3.up;
                p.water = true;
                return;
            }
        }

        void Sample(Vector3 mouth, Vector3 heading, float advance)
        {
            Hit = default;
            WetHit = false;
            var aim = (heading+Vector3.up)*.70710678f;
            // Seat the open seam well inside the bowl, even while both
            // body meshes contract during a change of form. The water
            // reaches its full diameter at the lip (distance zero).
            rows[0] = new Slice {
                center=mouth-Radius*aim, flow=aim, distance=-Radius, radius=.40f*Radius
            };
            Count = 1;
            if (count>0)
                rows[Count++] = new Slice {
                    center=mouth-.55f*aim, flow=aim, distance=-.55f, radius=.70f*Radius
                };
            if (count==0)
            {
                float depth = (remainder-spacing)*Speed/Horizontal;
                rows[Count++] = new Slice {
                    center=mouth+aim*depth, flow=aim, distance=depth, radius=Radius
                };
                return;
            }
            bool gap = false;
            int last = stream;
            for (int i=0; i<count; i++)
            {
                ref var p = ref history[(head+History-i)%History];
                float s = remainder+i*spacing;
                if (p.volume>0) MeetWater(ref p,s,advance);
                bool ended = s>=p.end;
                bool split = gap || p.stream!=last;
                if (p.peel>0 && s>=p.peel && !p.swept)
                {
                    float at = p.peel;
                    p.peel = 0;
                    float elapsed = (s-at)/Horizontal;
                    if (p.burst)
                        spray.BurstJet(p.Point(at),p.Velocity(at),p.bias,p.width,elapsed);
                    else
                        spray.PeelJet(p.Point(at),p.Velocity(at),p.curve*Horizontal*Horizontal,p.width,
                                      (p.end-at)/Horizontal,elapsed);
                }
                if (s>=p.tear)
                {
                    if (!p.torn)
                    {
                        Scatter(p,p.tear,(s-p.tear)/Horizontal,p.width,p.volume);
                        p.volume = 0;
                        p.torn = true;
                    }
                    gap = true;
                    continue;
                }
                if (ended)
                {
                    if (p.volume>0)
                    {
                        var landing = p.water || p.hit.collider ? p.hit.point : p.Point(p.end);
                        spray.Wake.Pour(landing,p.hit.normal,p.Velocity(p.end),p.volume,ContactRadius);
                        p.volume = 0;
                    }
                    // Impacts belong to the water arriving now,
                    // never to a ray from the current head pose.
                    if ((!split || s-p.end<advance) && !WetHit && !Hit.collider && (p.water || p.hit.collider))
                    {
                        Hit = p.hit;
                        WetHit = p.water;
                        Incoming = p.Velocity(p.end).normalized;
                        ImpactCrest = p.crest;
                    }
                    if (split) continue;
                    s = p.end;
                }
                var point = p.Point(s);
                var flow = p.heading+Vector3.up*(1-2*p.curve*s);
                // Never skin across a gap left by a wall or a sudden change
                // of floor height. The older water keeps flying on its own.
                if ((point-rows[Count-1].center).sqrMagnitude>2.25f) split = true;
                var row = new Slice {
                    center=point, flow=flow, radius=Mathf.Lerp(Radius,p.width,Mathf.SmoothStep(0,1,s/.82f)),
                    distance=s, crest=p.crest, split=split,
                    bias=p.bias*Mathf.SmoothStep(0,1,Mathf.Min(s,p.end-s)/1.45f)
                };
                // Leave a progressively smaller core as the outer films spread.
                row.radius *= 1-.23f*Mathf.SmoothStep(0,1,s/(.74f*range));
                if ((p.water || p.hit.collider) && p.end-s<ContactRadius)
                    row.radius = Mathf.Max(row.radius,ContactRadius-.22f*(p.end-s));
                row.radius *= Mathf.SmoothStep(.45f,1,(p.tear-s)/.86f);
                // Only clip the approaching tip against the local plane.
                // A distant high platform must not lift the rest of the arc.
                if ((p.water || p.hit.collider) && p.end-s<2*Radius)
                {
                    var n = p.hit.normal;
                    row.plane = new Vector4(n.x,n.y,n.z,Vector3.Dot(n,p.hit.point)+.018f);
                    // The rendered arc can sit just above its swept chord.
                    // Once it arrives, keep enough water to reach the face
                    // even as the stream stretches and its surface ripples.
                    if (ended) row.contactRadius = Vector3.Dot(n,point-p.hit.point);
                    if (Count==2) rows[0].plane = rows[1].plane = row.plane;
                }
                rows[Count++] = row;
                last = p.stream;
                gap = ended;
            }
        }

        // Round only sudden changes of tangent. A box filter of a corner
        // displaces the skin by a quadratic falloff on either side. Measure
        // that distance along the water, since a turn stretches the samples.
        // Keep the outlet, split ends, ballistic positions and hits fixed.
        void Smooth()
        {
            for (int i=0; i<Count; i++) rows[i].spine = rows[i].center;
            for (int start=2; start<Count;)
            {
                int end = start;
                while (end+1<Count && !rows[end+1].split)
                {
                    var delta = rows[end+1].center-rows[end].center;
                    rows[end+1].arc = rows[end].arc+delta.magnitude;
                    end++;
                }

                for (int i=start+1; i<end; i++)
                {
                    var left = rows[i].center-rows[i-1].center;
                    var right = rows[i+1].center-rows[i].center;
                    var bend = right.normalized-left.normalized;
                    if (bend.sqrMagnitude<.012f) continue;
                    float arc = rows[i].arc;
                    float h = Mathf.Min(2.05f,Mathf.Min(arc,rows[end].arc-arc));
                    if (h<.05f) continue;
                    bend *= Mathf.SmoothStep(0,1,(bend.sqrMagnitude-.012f)/.11f)/(4*h);
                    int first = i;
                    while (first>start+1 && rows[first-1].arc>arc-h) first--;
                    for (int k=first; k<end && rows[k].arc<arc+h; k++)
                    {
                        float x = h-Mathf.Abs(arc-rows[k].arc);
                        rows[k].spine += bend*(x*x);
                    }
                }
                start = end+1;
            }
        }

        // A parcel's velocity and the tangent of the stream are different
        // during a turn. Transport the cross section along the latter,
        // keeping the former for ballistic spray and release.
        void Frame()
        {
            Smooth();
            Vector3 tangent = rows[0].flow, side = Vector3.Cross(Vector3.up,tangent).normalized;
            for (int i=0; i<Count; i++)
            {
                ref var row = ref rows[i];
                int a = i, b = i;
                for (int j=0; j<2; j++)
                {
                    if (a>2 && !rows[a].split) a--;
                    if (b+1<Count && !rows[b+1].split) b++;
                }
                var chord = rows[b].spine-rows[a].spine;
                float length = chord.magnitude;
                float rest = (rows[b].distance-rows[a].distance)*row.flow.magnitude;
                row.flow.Normalize();
                float free = Mathf.SmoothStep(0,1,row.distance/.58f);
                var along = row.flow;
                row.stretch = 1;
                if (i>0 && length>.0001f)
                {
                    // Lengthening a strip of water thins it. Under a dash
                    // the same volume can pile up close to the outlet.
                    row.stretch = Mathf.Sqrt(Mathf.Clamp(rest/length,.086f,1.38f));
                    along = free>=1 ? chord/length : Vector3.Slerp(row.flow,chord/length,free);
                }
                if (row.split || Vector3.Dot(tangent,along)<-.85f)
                    side = Vector3.Cross(Mathf.Abs(along.y)<.98f ? Vector3.up : Vector3.right,along).normalized;
                else
                    side = (side-(tangent+along)*(Vector3.Dot(side,along)/(1+Vector3.Dot(tangent,along)))).normalized;
                row.side = side;
                row.up = Vector3.Cross(along,side);
                tangent = along;
                if (i>2 && !row.split)
                    row.stretch = Mathf.Lerp(row.stretch,rows[i-1].stretch,.54f/(.54f+row.arc-rows[i-1].arc));
            }
            // Distribute strain over a short length of water on either
            // side of a bend. Preserve the pressure waves carried by it.
            for (int i=Count-1; i>=2; i--)
            {
                ref var row = ref rows[i];
                if (i+1<Count && !rows[i+1].split)
                    row.stretch = Mathf.Lerp(row.stretch,rows[i+1].stretch,.54f/(.54f+rows[i+1].arc-row.arc));
                row.radius *= Mathf.Lerp(1,row.stretch,Mathf.SmoothStep(0,1,row.distance/.58f));
                row.radius = Mathf.Max(row.radius,row.contactRadius);
                // Shift only the visible spine, leaving the mouth, collision
                // sweeps and impact points on the original ballistic path.
                row.spine += (row.side*row.bias.x+row.up*row.bias.y)*(.38f*row.radius);
            }
        }

        public void Detach()
        {
            // Sample equal volumes of the surviving water, including
            // detached tails. A long spiral must not create extra mass.
            // Transfer every unfinished slice, including the fraction of a
            // launch remaining at the lip. The detached beads carry it until
            // their own collision, rather than landing on the last target.
            double volume = Count==0 ? 0 : Discharge*(count==0 ?
                (remainder-spacing)/Horizontal+Radius/Speed : remainder/Horizontal);
            for (int i=0;i<count;i++)
            {
                ref var p = ref history[(head+History-i)%History];
                volume += p.volume;
                p.volume = 0;
            }
            if (Count<=2 && volume>0) spray.Wake.Pour(lastMouth,Vector3.zero,Vector3.zero,volume,.2f);
            for (int i=2; i<Count; i+=5)
            {
                int k = Mathf.Min(i+(int)spray.Range(0,5),Count-1);
                ref var row = ref rows[k];
                var center = row.ReleaseCenter;
                double share = volume*Mathf.Min(5,Count-i)/(Count-2);
                spray.BreakJet(center,row.flow,row.side,row.up,row.radius,Floor(center),share);
            }
            Count = head = count = stream = 0;
            Hit = default;
            WetHit = false;
        }
    }
}
