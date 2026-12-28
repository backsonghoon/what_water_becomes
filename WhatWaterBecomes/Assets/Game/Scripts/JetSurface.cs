using Unity.Burst;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // One world-space mesh for the stream and its surface impacts.
    internal sealed class JetSurface
    {
        const int Sides = 24, Cap = 8;
        const int Folds = 8, FoldSides = 8;
        const float FoldPhase = 2.4f;
        const int FirstFilmRow = 2, MinFilmRows = 7;
        const int Across = 56, Down = 24, Rings = 10;
        const float PulseLife = .51f, PulseSpacing = .1f;
        const int Pulses = 1+(int)(PulseLife/PulseSpacing), Rays = 120, Bands = 8;
        const int Splashes = 18, SplashRays = Rays/4, SplashBands = Bands/2;
        const float SplashLife = .28f;
        const int Plumes = 18, Width = 32, Height = 9;
        // A single detached slice needs two short caps. Longer spans
        // share that budget and the main stream gets a full rounded nose.
        const int Capacity = JetFlight.Capacity*(5*Sides+2)+2*Cap*Sides
                           +JetFlight.Capacity*Folds*FoldSides
                           +(Across+1)*(Down+1)+Across*(Rings+1)+Pulses*Rays*(Bands+1)
                           +Splashes*SplashRays*(SplashBands+1)
                           +Plumes*2*(Width+1)*(Height+1);
        const float Gravity = 18;
        static readonly Vector2[] directions = Circle(Rays);
        readonly WaterSplash spray;
        readonly JetFlight jet;
        readonly MeshRenderer display;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        JetMesh geometry;

        RaycastHit contact;
        Vector3 forward, side;
        float floor, contactTime, released, nextBurst;

        internal struct Plume
        {
            public Vector3 origin, normal, along, across;
            public float span, reach, kick, age, life, seed, floor, bend;
            public float scale, fingers, curl;

            // Sample the same moving rim when scheduling drops and when
            // building the sheet, even for releases between two frames.
            public Vector3 Lip(float x, float time)
            {
                var sheet = new Fan(this,time);
                float h = sheet.Edge(this,x,out float rib);
                return sheet.Point(this,x,.9f*h,rib);
            }
        }
        readonly Plume[] plumes = new Plume[Plumes];
        int plumeCount;

        struct Pulse
        {
            // Keep the baked shoreline with its pulse when the pool is reordered.
            public int first, rays;
            public Vector3 origin;
            public float age, phase, reach, power, width, deceleration, drift;
            public bool raised;
        }

        readonly Pulse[] pulses = new Pulse[Pulses];
        readonly Pulse[] splashes = new Pulse[Splashes];
        int pulseCount, splashCount;
        float interval;
        public bool Draining => contactTime>0 || pulseCount>0 || splashCount>0 || plumeCount>0;

        static Vector2[] CrestProfile()
        {
            var curve = new Vector2[Bands+1];
            for (int i=0; i<=Bands; i++)
            {
                float u = 2f*i/Bands-1;
                curve[i] = new Vector2(u,.135f*Mathf.Exp(-11*u*u));
            }
            return curve;
        }

        static Vector2[] Circle(int count)
        {
            var ring = new Vector2[count];
            for (int j=0; j<count; j++)
            {
                float a = j*(2*Mathf.PI/count);
                ring[j] = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
            return ring;
        }

        public JetSurface(WaterSplash owner, Material material, JetFlight flight)
        {
            spray = owner;
            jet = flight;
            geometry.Create(owner.Wake.Terrain);
            for (int i=0; i<pulses.Length; i++) pulses[i] = new Pulse { first=i*Rays, rays=Rays };
            for (int i=0; i<splashes.Length; i++) splashes[i] = new Pulse { first=Pulses*Rays+i*SplashRays, rays=SplashRays };
            var root = new GameObject("Mouth jet") { layer=owner.gameObject.layer };
            root.transform.SetParent(owner.transform,false);
            display = root.AddComponent<MeshRenderer>();
            display.sharedMaterial = material;
            display.shadowCastingMode = ShadowCastingMode.Off;
            display.enabled = false;
            properties.SetFloat("_Spray",4);
            mesh = new Mesh { name="Water column", hideFlags=HideFlags.DontSave };
            mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        public void Dispose()
        {
            geometry.Dispose();
            if (mesh) Object.Destroy(mesh);
        }

        // Only the secondary ripple needs a waterline. A prop or the
        // underside of a bridge must not paint rings on the ground below.
        void Ripple(RaycastHit hit, Vector3 tangent, bool fresh)
        {
            var terrain = spray.Wake.Terrain;
            float height = hit.point.y;
            if (hit.normal.y<=0 || (Mathf.Abs(height-terrain.floor)>WaterTerrain.LevelTolerance &&
                Mathf.Abs(height-terrain.Height(hit.point))>WaterTerrain.Riser)) return;

            // The foam follows the landing, but each wave stays where the
            // jet struck. Space the crests by distance on a sweeping turn.
            if (pulseCount>0)
            {
                var last = pulses[pulseCount-1];
                if (last.age<PulseSpacing || (!fresh && last.age<interval &&
                    (last.origin-hit.point).sqrMagnitude<4)) return;
            }
            ref var wave = ref pulses[pulseCount++];
            wave.origin = hit.point;
            wave.age = 0;
            wave.phase = spray.Range(0,2*Mathf.PI);
            // Pick a profile once per impact. Small follow-up ripples can
            // catch a slower front without flickering between frames.
            wave.power = fresh ? spray.Range(.87f,1) : spray.Range(.55f,.94f);
            wave.reach = jet.TileSize*spray.Range(2.13f,2.73f);
            wave.width = spray.Range(.32f,.53f);
            TraceShore(ref wave,1.4f);
            interval = spray.Range(.14f,.41f);
            spray.Wake.Impulse(hit.point,fresh ? 1 : spray.Range(.36f,.62f),fresh ? default : tangent.normalized);
        }

        // A group of neighbouring drops makes one thin, fast crest.
        // Keep the main jet's spacing, pressure and pulse pool independent.
        public bool TrySpinSplash(Vector3 at, float radius, float age)
        {
            if (splashCount==Splashes) return false;
            for (int i=0; i<splashCount; i++)
                if (splashes[i].age<.14f && (splashes[i].origin-at).sqrMagnitude<1.21f) return false;

            ref var wave = ref splashes[splashCount++];
            wave.origin = at;
            wave.age = age;
            wave.phase = spray.Range(0,2*Mathf.PI);
            wave.power = spray.Range(.61f,.93f);
            wave.reach = spray.Range(.88f,1.58f)+3.2f*radius;
            wave.width = spray.Range(.24f,.39f);
            TraceShore(ref wave,.95f);
            return true;
        }

        void TraceShore(ref Pulse wave, float margin)
        {
            wave.deceleration = spray.Range(.58f,.94f);
            wave.drift = spray.Range(-1.8f,1.8f);
            var terrain = spray.Wake.Terrain;
            wave.raised = wave.origin.y>terrain.floor+WaterTerrain.LevelTolerance;
            int step = Rays/wave.rays;
            for (int j=0; j<wave.rays; j++)
            {
                var unit = directions[j*step];
                var direction = new Vector3(unit.x,0,unit.y);
                // Keep a dry cell at the lip of a drop so the interpolated
                // crest cannot sample the floor on the far side.
                geometry.shore[wave.first+j] = terrain.Spread(wave.origin,direction,wave.reach+margin,wave.raised,WaterTerrain.Cell);
            }
        }

        // The same splash unfolds in the plane of whatever the water
        // actually reached. Keep the last contact while the spray drains.
        public void Strike(float dt, bool fresh)
        {
            var hit = jet.Hit;
            var normal = hit.normal;
            fresh |= (contact.point-hit.point).sqrMagnitude>1.96f ||
                     Vector3.Dot(contact.normal,normal)<.8f;
            contact = hit;
            contactTime = (fresh ? 0 : contactTime)+dt;
            released = 0;
            floor = jet.Floor(hit.point+.14f*normal);
            var tangent = Vector3.ProjectOnPlane(jet.Incoming,normal);
            // Keep the foam stable even when the jet is normal to the
            // surface and its projected velocity crosses through zero.
            side = Vector3.Cross(normal,Mathf.Abs(normal.y)<.9f ? Vector3.up : Vector3.forward).normalized;
            forward = Vector3.Cross(side,normal);
            Ripple(hit,tangent,fresh);

            if (fresh) nextBurst = 0;
            if (nextBurst>0 || plumeCount>Plumes-3) return;
            // Stagger unequally spaced fans around the full rim. The
            // incoming current carries the far side further than the back.
            int count = Mathf.Min(Plumes-plumeCount,(int)spray.Range(3,6));
            float sector = 2*Mathf.PI/count;
            float phase = spray.Range(0,2*Mathf.PI);
            float power = (fresh ? 1.11f : spray.Range(.90f,1.08f))+.08f*jet.ImpactCrest;
            for (int i=0; i<count; i++)
            {
                float angle = phase+sector*(i+spray.Range(-.28f,.28f));
                float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                var dir = forward*c+side*s;
                float lead = Vector3.Dot(tangent,dir);
                float scale = spray.ImpactScale(jet.ImpactCrest);
                float fold = spray.Range(0,1);
                var p = new Plume {
                    origin=hit.point, normal=normal, floor=floor,
                    along=dir, across=side*c-forward*s,
                    scale=scale, span=scale*Mathf.Lerp(spray.Range(.52f,.85f),spray.Range(.97f,1.35f),fold),
                    reach=power*spray.Range(3.18f,4.24f)*(1+.31f*lead),
                    kick=spray.Range(.92f,2.60f)*(1-.18f*lead),
                    bend=spray.Range(-1,1), fingers=spray.Range(3.4f,7.9f),
                    curl=fold*spray.Range(.43f,1.08f),
                    age=dt*.5f-(i==0 ? 0 : spray.Range(0,.058f)),
                    life=spray.Range(.27f,.39f), seed=spray.Range(0,2*Mathf.PI)
                };
                plumes[plumeCount++] = p;
                spray.ImpactJet(p,fresh,count);
            }
            nextBurst = spray.Range(.111f,.193f);
        }

        public void Advance(float dt)
        {
            nextBurst = Mathf.Max(0,nextBurst-dt);
            for (int i=plumeCount-1; i>=0; i--)
            {
                plumes[i].age += dt;
                if (plumes[i].age>=plumes[i].life) plumes[i] = plumes[--plumeCount];
            }
            for (int i=splashCount-1; i>=0; i--)
            {
                splashes[i].age += dt;
                if (splashes[i].age<SplashLife) continue;
                var wave = splashes[i];
                splashes[i] = splashes[--splashCount];
                splashes[splashCount] = wave;
            }
            for (int i=0; i<pulseCount; i++) pulses[i].age += dt;
            while (pulseCount>0 && pulses[0].age>=PulseLife)
            {
                var expired = pulses[0];
                System.Array.Copy(pulses,1,pulses,0,--pulseCount);
                pulses[pulseCount] = expired;
            }
            if (contactTime>0)
            {
                released += dt;
                if (released>.38f) contactTime = 0;
            }
        }

        // Broad sheets curl over as pressure subsides. Narrower ones
        // separate into long fingers, with a different outline on each fan.
        readonly struct Fan
        {
            readonly float t, phase, grow, thin, fall, roll;
            public readonly float power;

            public Fan(in Plume p, float time)
            {
                t = time/p.life;
                phase = p.seed+4.2f*t;
                float rise = Mathf.Clamp01(t*2.26f);
                grow = rise*(2-rise);
                thin = 1-Mathf.SmoothStep(0,1,(t-.49f)/.51f);
                power = thin*grow;
                fall = .5f*Gravity*time*time;
                roll = p.curl*Mathf.SmoothStep(0,1,(t-.12f)/.55f);
            }

            public float Edge(in Plume p, float x, out float rib)
            {
                rib = Mathf.Sin(9*x+p.seed-.88f*t)+.44f*Mathf.Sin(21*x-.6f*phase);
                float tip = Mathf.Sin(p.fingers*x+p.seed+.33f*rib+.76f*t);
                float cut = (.33f-.17f*p.curl)*(tip*tip-.5f);
                return .47f+.37f*(1-x*x)+cut+.102f*rib;
            }

            public Vector3 Point(in Plume p, float x, float h, float rib)
            {
                float wave = Mathf.Sin(10*h-1.8f*phase+4*x);
                float fold = roll*h*h*h;
                float lift = (p.reach*(.72f+.28f*thin)*h-.94f*fold)*grow-.38f*power+.62f*(1-thin);
                float spread = p.span*x*(.38f+.62f*power)*(.9f+.28f*h+.11f*wave)+.067f*rib*lift
                             + grow*p.bend*h*(1.68f*h-.85f);
                float depth = .11f+grow*(.43f+.18f*rib+.104f*wave+
                              p.kick*(.12f+.98f*h*h)+.68f*fold)+.41f*(1-thin);
                var center = p.origin+p.along*lift+p.across*spread+p.normal*depth;
                center.y = Mathf.Max(p.floor+.016f,center.y-fall);
                return center;
            }
        }

        public void Draw(float clock)
        {
            if (jet.Count==0 && !Draining && !display.enabled) return;
            geometry.Draw(this,clock);
            mesh.Clear();
            display.enabled = geometry.indices>0;
            if (!display.enabled) return;
            mesh.SetVertices(geometry.points,0,geometry.count);
            mesh.SetUVs(0,geometry.uv,0,geometry.count);
            mesh.SetUVs(1,geometry.flow,0,geometry.count);
            mesh.SetIndices(geometry.faces,0,geometry.indices,MeshTopology.Triangles,0,false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            properties.SetFloat("_Clock",clock);
            properties.SetFloat("_JetTravel",clock*JetFlight.Horizontal);
            display.SetPropertyBlock(properties);
        }

        // Copy only live cross sections, ripples and impact fans. Their geometry
        // shares a single draw and the same terrain samples as the flight.
        [BurstCompile]
        struct JetMesh
        {
            public NativeArray<Vector3> points;
            public NativeArray<Vector2> uv, flow;
            public NativeArray<ushort> faces;
            public int count, indices;
            NativeArray<Vector2> circle, directions, profile;
            struct Film
            {
                public float distance, fold, curl, chop;
            }
            NativeArray<Film> films;
            NativeArray<int> strips;
            public NativeArray<float> shore;
            NativeArray<JetFlight.Slice> rows;
            NativeArray<Pulse> pulses;
            NativeArray<Plume> plumes;
            int rowCount, pulseCount, plumeCount;
            WaterTerrain terrain;
            Vector3 forward, side, incoming, point, normal;
            float floor, contactTime, released, tileSize;

            public void Create(WaterTerrain map)
            {
                terrain = map;
                const Allocator allocator = Allocator.Persistent;
                const NativeArrayOptions empty = NativeArrayOptions.UninitializedMemory;
                points = new NativeArray<Vector3>(Capacity,allocator,empty);
                uv = new NativeArray<Vector2>(Capacity,allocator,empty);
                flow = new NativeArray<Vector2>(Capacity,allocator,empty);
                faces = new NativeArray<ushort>(Capacity*6,allocator,empty);
                circle = new NativeArray<Vector2>(Circle(Sides),allocator);
                directions = new NativeArray<Vector2>(JetSurface.directions,allocator);
                profile = new NativeArray<Vector2>(CrestProfile(),allocator);
                films = new NativeArray<Film>(Folds*JetFlight.Capacity,allocator,empty);
                strips = new NativeArray<int>(Rays+1,allocator,empty);
                shore = new NativeArray<float>(Pulses*Rays+Splashes*SplashRays,allocator,empty);
                rows = new NativeArray<JetFlight.Slice>(JetFlight.Capacity,allocator,empty);
                pulses = new NativeArray<Pulse>(Pulses+Splashes,allocator,empty);
                plumes = new NativeArray<Plume>(Plumes,allocator,empty);
            }

            public void Dispose()
            {
                points.Dispose();
                uv.Dispose();
                flow.Dispose();
                faces.Dispose();
                circle.Dispose();
                directions.Dispose();
                profile.Dispose();
                films.Dispose();
                strips.Dispose();
                shore.Dispose();
                rows.Dispose();
                pulses.Dispose();
                plumes.Dispose();
            }

            public void Draw(JetSurface source, float clock)
            {
                rowCount = source.jet.Count;
                NativeArray<JetFlight.Slice>.Copy(source.jet.rows,rows,rowCount);
                SampleFilms(source.jet.rows,clock*JetFlight.Horizontal);
                pulseCount = source.pulseCount+source.splashCount;
                NativeArray<Pulse>.Copy(source.pulses,pulses,source.pulseCount);
                NativeArray<Pulse>.Copy(source.splashes,0,pulses,source.pulseCount,source.splashCount);
                plumeCount = source.plumeCount;
                NativeArray<Plume>.Copy(source.plumes,plumes,plumeCount);
                forward = source.forward;
                side = source.side;
                incoming = source.jet.Incoming;
                tileSize = source.jet.TileSize;
                point = source.contact.point;
                normal = source.contact.normal;
                floor = source.floor;
                contactTime = source.contactTime;
                released = source.released;
                Build(ref this,clock);
            }

            [BurstCompile]
            static void Build(ref JetMesh mesh, float clock)
            {
                mesh.count = mesh.indices = 0;
                if (mesh.rowCount>0) mesh.Tube(clock);
                if (mesh.contactTime>0)
                {
                    mesh.Foam(clock);
                    mesh.Runoff(clock);
                }
                for (int i=0; i<mesh.pulseCount; i++) mesh.Lake(mesh.pulses[i]);
                for (int i=0; i<mesh.plumeCount; i++) mesh.Crown(mesh.plumes[i]);
            }

            void Vertex(Vector3 position, Vector2 label, Vector2 motion)
            {
                points[count] = position;
                uv[count] = label;
                flow[count++] = motion;
            }

            void Quad(int a, int b, int c, int d)
            {
                faces[indices++] = (ushort)a;
                faces[indices++] = (ushort)b;
                faces[indices++] = (ushort)c;
                faces[indices++] = (ushort)c;
                faces[indices++] = (ushort)b;
                faces[indices++] = (ushort)d;
            }

            static Vector3 Clip(Vector3 point, Vector4 plane)
            {
                Vector3 n = plane;
                return point+n*Mathf.Max(0,plane.w-Vector3.Dot(point,n));
            }

            void Ring(in JetFlight.Slice row, float angle, float clock, float froth, bool join)
            {
                float scale = Mathf.Cos(angle);
                var along = Vector3.Cross(row.side,row.up);
                var center = row.spine+along*(row.radius*Mathf.Sin(angle));
                // The outside of the jet rolls more slowly than the water
                // beneath it. Break up the silhouette without steering the arc.
                float travel = row.distance+angle*row.radius;
                float run = clock*JetFlight.Horizontal;
                float roll = 1.39f*(row.distance-.88f*run)+row.bias.x;
                float ripple = 2.54f*(row.distance-.74f*run)+.84f*row.crest-row.bias.y;
                float free = Mathf.SmoothStep(0,1,row.distance/1.13f)*scale;
                float foam = .35f+froth+.19f*row.crest+.12f*Mathf.Sin(roll);
                float billow = free*(.076f+.025f*Mathf.Abs(row.crest));
                int ring = count;
                for (int j=0; j<Sides; j++)
                {
                    float theta = j*(2*Mathf.PI/Sides);
                    float wave = Mathf.Sin(theta+roll)+.86f*Mathf.Sin(3*theta-.78f*roll)
                               + .69f*Mathf.Sin(5*theta+ripple)+.44f*Mathf.Cos(9*theta-.81f*ripple);
                    var v = circle[j]*scale;
                    var normal = row.side*v.x+row.up*v.y;
                    Vertex(Clip(center+normal*(row.radius*(1+billow*wave)),row.plane),
                           new Vector2(travel,v.x),
                           new Vector2(v.y,Mathf.Clamp01(foam+.13f*wave+.18f*(1-scale))));
                    if (!join) continue;
                    int next = (j+1)%Sides;
                    Quad(ring-Sides+j,ring-Sides+next,ring+j,ring+next);
                }
            }

            void Pole(in JetFlight.Slice row, int ring, int direction)
            {
                int pole = count;
                var along = Vector3.Cross(row.side,row.up);
                Vertex(Clip(row.spine+along*(direction*row.radius),row.plane),
                       new Vector2(row.distance+direction*.5f*Mathf.PI*row.radius,0),
                       new Vector2(0,.86f));
                for (int j=0; j<Sides; j++)
                {
                    faces[indices++] = (ushort)(ring+j);
                    faces[indices++] = (ushort)(ring+(j+Sides+direction)%Sides);
                    faces[indices++] = (ushort)pole;
                }
            }

            // Sample the clock-dependent phase in the same arithmetic as the
            // flight. At long runtimes, even one ulp in travel can move a fold
            // across the break threshold. The eight vertices share this sample.
            void SampleFilms(JetFlight.Slice[] path, float travel)
            {
                if (rowCount<FirstFilmRow+MinFilmRows) return;
                for (int j=0; j<Folds; j++)
                {
                    float seed = j*FoldPhase;
                    float slip = travel*(.83f+.12f*Mathf.Sin(seed));
                    var side = circle[j*(Sides/Folds)];
                    for (int k=FirstFilmRow; k<rowCount; k++)
                    {
                        ref var row = ref path[k];
                        float lean = Vector2.Dot(row.bias,side);
                        float s = row.distance-slip+.37f*lean+.22f*row.crest;
                        float fold = .79f*Mathf.Sin(1.53f*s+seed)+.49f*Mathf.Sin(2.61f*s-1.7f*seed)
                                   + .86f*lean+.23f*row.crest;
                        float curl = Mathf.Sin(.91f*s+2*seed);
                        films[j*JetFlight.Capacity+k] = new Film {
                            distance=s, fold=fold, curl=curl, chop=Mathf.Sin(3.8f*s+seed+curl)
                        };
                    }
                }
            }

            // Slower films roll off the core and pull apart towards the end of
            // the arc. Keep their tips inside the water at a split or impact.
            void Films(int start, int end)
            {
                if (end-start+1<MinFilmRows) return;
                for (int j=0; j<Folds; j++)
                {
                    float seed = j*FoldPhase;
                    bool join = false;
                    for (int k=start; k<=end; k++)
                    {
                        var row = rows[k];
                        var film = films[j*JetFlight.Capacity+k];
                        float fold = film.fold;
                        float edge = Mathf.Min(k-start,end-k);
                        float lift = Mathf.SmoothStep(0,1,.54f+.49f*fold)*Mathf.SmoothStep(0,1,edge/5);
                        if (lift<.18f || row.stretch<.55f)
                        {
                            join = false;
                            continue;
                        }
                        float curl = film.curl;
                        float spread = Mathf.SmoothStep(0,1,row.distance/(2.7f*tileSize));
                        float angle = j*(2*Mathf.PI/Folds)+.26f*curl+.074f*fold;
                        var dir = new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                        var radial = row.side*dir.x+row.up*dir.y;
                        var across = row.up*dir.x-row.side*dir.y;
                        float radius = Mathf.Lerp(row.radius,JetFlight.Radius*row.stretch,.59f*lift);
                        float chop = film.chop;
                        float depth = .54f+lift*(.43f+.25f*spread+.11f*curl+.067f*chop);
                        float width = radius*(.063f+lift*(.49f+.13f*curl-.12f*chop));
                        int ring = count;
                        for (int i=0; i<FoldSides; i++)
                        {
                            var v = circle[i*(Sides/FoldSides)];
                            float ridge = .21f*v.x-.26f*v.y*v.y+.18f*chop*v.y;
                            var p = row.spine+radial*(radius*depth+width*ridge)+across*(width*v.y);
                            // Share the fraying edges of the impact spray. Here
                            // the foam travels along the film instead of rising.
                            Vertex(Clip(p,row.plane),
                                   new Vector2(seed+.38f*v.y+.086f*v.x+.051f*fold,.31f*film.distance+.13f*curl),
                                   new Vector2(.75f*lift,5.51f+.47f*Mathf.Abs(v.y)));
                            if (!join) continue;
                            int next = (i+1)%FoldSides;
                            Quad(ring-FoldSides+i,ring-FoldSides+next,ring+i,ring+next);
                        }
                        join = true;
                    }
                }
            }

            void Tube(float clock)
            {
                for (int start=0; start<rowCount;)
                {
                    int end = start;
                    while (end+1<rowCount && !rows[end+1].split) end++;
                    int caps = start==0 ? Cap : Mathf.Min(Cap,3+(end-start)/3);
                    float step = .5f*Mathf.PI/caps;
                    // The only open end is buried behind the cheek. Loose
                    // spans keep moving after a sharp pivot and close at both ends.
                    int ring = count;
                    if (start>0)
                        for (int k=1; k<caps; k++)
                            Ring(rows[start],step*(k-caps),clock,.36f,k>1);
                    for (int k=start; k<=end; k++)
                    {
                        int edge = start==0 ? end-k : Mathf.Min(end-k,k-start);
                        Ring(rows[k],0,clock,.36f*Mathf.Clamp01(1-edge*.1f),k>0);
                    }
                    for (int k=1; k<caps; k++) Ring(rows[end],step*k,clock,.36f,true);
                    Pole(rows[end],count-Sides,1);
                    if (start>0) Pole(rows[start],ring,-1);
                    Films(Mathf.Max(start,FirstFilmRow),end);
                    start = end+1;
                }
            }

            // A turbulent patch hides the seam between the tip and the sheets.
            void Foam(float clock)
            {
                float fill = Mathf.SmoothStep(0,1,contactTime/.11f);
                float strength = 1-Mathf.SmoothStep(0,1,released/.23f);
                if (strength<=0) return;
                for (int i=0; i<=Rings; i++)
                {
                    float v = i/(float)Rings;
                    float ridge = Mathf.Sin(Mathf.PI*v);
                    int ring = count;
                    for (int j=0; j<Across; j++)
                    {
                        float a = 2*Mathf.PI*j/Across;
                        float fold = Mathf.Sin(7*a-7*clock)+.57f*Mathf.Sin(11*a+12*clock);
                        float roll = Mathf.Sin(14*v-23*clock+2*fold+4*a);
                        var direction = side*Mathf.Cos(a)+forward*Mathf.Sin(a);
                        float width = (.54f+fill*(1.22f+.25f*fold+.13f*roll)+released*2)*v;
                        float rise = strength*(.08f+.055f*roll+fill*ridge*(.34f+.12f*fold+.11f*roll));
                        Vertex(point+direction*width+normal*Mathf.Max(.012f,rise-.048f*v),
                               new Vector2(2.7f*v,1.6f*Mathf.Cos(a)+.6f*fold),
                               new Vector2(strength*(1-v*v),2.85f+.16f*roll+.12f*fold));
                        if (i==0) continue;
                        int next = (j+1)%Across;
                        Quad(ring-Across+j,ring-Across+next,ring+j,ring+next);
                    }
                }
            }

            // Each impulse launches a single narrow crest. Broad folds alter
            // the radius and finer ripples break the reflected rim into arcs.
            void Lake(Pulse pulse)
            {
                int rays = pulse.rays;
                bool small = rays==SplashRays;
                int step = Rays/rays, stride = small ? Bands/SplashBands : 1;
                float t = pulse.age/(small ? SplashLife : PulseLife);
                float radius = Mathf.Lerp(small ? .18f : .74f,pulse.reach,t*(1+pulse.deceleration*(1-t)));
                float strength = pulse.power*(1-.31f*t)*(1-Mathf.SmoothStep(0,1,(t-.32f)/.68f));
                float drift = pulse.phase+pulse.drift*t;
                for (int j=0; j<rays; j++)
                {
                    strips[j] = count;
                    float a = j*(2*Mathf.PI/rays);
                    float roll = Mathf.Sin(2*a+drift)+.53f*Mathf.Sin(5*a-1.4f*drift);
                    // The smaller rings have fewer spokes. Keep their folds
                    // below the angular resolution of the mesh.
                    float chop = small ? Mathf.Sin(5*a-2*drift)+.51f*Mathf.Sin(9*a+drift)
                                       : Mathf.Sin(9*a-2*drift)+.62f*Mathf.Sin(17*a+drift);
                    float crest = radius*(1+.042f*roll)+(small ? .018f : .038f)*chop;
                    float span = pulse.width*(1+.22f*t+.14f*roll+.08f*chop);
                    if (small) span = Mathf.Min(.85f*crest,span);
                    float foam = .62f+.22f*roll+.28f*chop;
                    float arc = strength*Mathf.Clamp01(foam+.17f);
                    var unit = directions[j*step];
                    var dir = new Vector3(unit.x,0,unit.y);
                    for (int k=0; k<=Bands; k+=stride)
                    {
                        float u = profile[k].x;
                        float r = crest+span*u;
                        float room = shore[pulse.first+j]-r;
                        if (room<=0 && k==0) break;
                        float power = arc*Mathf.Clamp01(3.7f*room);
                        var p = pulse.origin+dir*Mathf.Min(r,shore[pulse.first+j]);
                        p.y = pulse.raised ? terrain.Height(p) : terrain.floor;
                        float rise = span*profile[k].y;
                        Vertex(p+Vector3.up*(.018f+power*rise),
                               new Vector2(u,foam),
                               new Vector2(power,4));
                        if (room<=0) break;
                    }
                }
                strips[rays] = count;
                // Adjacent rays have different radii and can reach the same
                // shore at different times. Never join across a missing band.
                for (int j=0; j<rays; j++)
                {
                    int next = (j+1)%rays;
                    int a = strips[j], b = strips[next];
                    int bands = Mathf.Min(strips[j+1]-a,strips[next+1]-b);
                    for (int k=1; k<bands; k++,a++,b++)
                    {
                        if (pulse.raised)
                        {
                            float low = Mathf.Min(Mathf.Min(points[a].y,points[b].y),
                                                  Mathf.Min(points[a+1].y,points[b+1].y));
                            float high = Mathf.Max(Mathf.Max(points[a].y,points[b].y),
                                                   Mathf.Max(points[a+1].y,points[b+1].y));
                            if (high-low>WaterTerrain.Riser+.15f) continue;
                        }
                        Quad(a,b,a+1,b+1);
                    }
                }
            }

            void Crown(in Plume p)
            {
                if (p.age<=0) return;
                var sheet = new Fan(p,p.age);
                float power = sheet.power;
                if (power<.026f) return;
                const int stride = 2*(Height+1);
                for (int j=0; j<=Width; j++)
                {
                    float x = 2f*j/Width-1;
                    float middle = 1-x*x;
                    float peak = sheet.Edge(p,x,out float rib);
                    for (int k=0; k<=Height; k++)
                    {
                        float u = k/(float)Height;
                        float h = u*peak;
                        var center = sheet.Point(p,x,h,rib);
                        // Gravity may return a curled sheet to the surface.
                        // Flatten the contact side instead of drawing through it.
                        float room = Vector3.Dot(center-p.origin,p.normal)-.012f;
                        center += p.normal*Mathf.Max(0,-room);
                        float thickness = Mathf.Sin(Mathf.PI*u)*middle*power*(.41f+.13f*rib)*p.scale;
                        int front = count;
                        var label = new Vector2(x+.045f*rib+p.seed,h);
                        var face = new Vector2(power,5+u);
                        Vertex(center+p.normal*thickness,label,face);
                        Vertex(center-p.normal*Mathf.Min(thickness,Mathf.Max(0,room)),label,face);
                        if (k==0 || j==0) continue;
                        Quad(front-stride-2,front-2,front-stride,front);
                        Quad(front-1,front-stride-1,front+1,front-stride+1);
                    }
                }
            }

            // Water left beneath the crown drains down in a much narrower,
            // broken sheet. Keep its leading edge off the floor until it arrives.
            void Runoff(float clock)
            {
                // Only gravity parallel to the contact can feed a curtain.
                var rise = Vector3.ProjectOnPlane(Vector3.up,normal);
                float fill = Mathf.Clamp01(contactTime/.13f);
                float strength = rise.sqrMagnitude*fill*(1-Mathf.SmoothStep(0,1,released/.38f));
                if (strength<.01f) return;
                var up = rise.normalized;
                var across = Vector3.Cross(up,normal);
                float tangent = Vector3.Dot(incoming,across);
                float drop = Mathf.Max(.1f,point.y-floor)/up.y;
                for (int j=0; j<=Across; j++)
                {
                    float u = 2f*j/Across-1;
                    float fold = Mathf.Sin(19*u-4*clock)+.52f*Mathf.Sin(31*u+3*clock);
                    float fringe = .77f+.10f*fold+.32f*(1-u*u);
                    float length = Mathf.Min(drop+1.2f,contactTime*9+released*12)*fringe;
                    for (int i=0; i<=Down; i++)
                    {
                        float v = i/(float)Down;
                        float ripple = Mathf.Sin(14*v-17*clock+u*5+fold);
                        float span = (1.16f+.55f*v+.09f*ripple)*strength;
                        float x = u*span+tangent*(.36f+.55f*v);
                        float y = .37f*strength-length*v-.5f*Gravity*released*released;
                        float z = .04f+(.21f+.10f*fold+.04f*ripple+.19f*u*u)*strength;
                        if (y<-drop+.28f)
                        {
                            float reach = Mathf.Min(1.4f,.28f-drop-y);
                            z += reach*(.66f+.13f*fold);
                            y = -drop+.28f/(1+reach*5);
                        }
                        int k = count;
                        var position = point+across*x+normal*z+up*y;
                        position.y = Mathf.Max(position.y,floor+.028f);
                        float edge = (1-u*u)*(1-v*v);
                        Vertex(position,
                               new Vector2(v*length,x),
                               new Vector2(strength*edge,2.37f+.21f*ripple+.13f*fold));
                        if (i>0 && j>0)
                        {
                            int last = k-(Down+1);
                            Quad(last-1,last,k-1,k);
                        }
                    }
                }
            }
        }
    }
}
