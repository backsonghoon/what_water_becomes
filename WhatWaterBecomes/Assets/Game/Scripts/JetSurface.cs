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
        const int Plumes = 18, Width = 32, Height = 9;
        // A single detached slice needs two short caps. Longer spans
        // share that budget and the main stream gets a full rounded nose.
        const int Capacity = JetFlight.Capacity*(5*Sides+2)+2*Cap*Sides
                           +JetFlight.Capacity*Folds*FoldSides
                           +(Across+1)*(Down+1)+Across*(Rings+1)
                           +Plumes*2*(Width+1)*(Height+1);
        const float Gravity = 18, MinGroundNormalY = .45f;
        readonly WaterSplash spray;
        readonly JetFlight jet;
        readonly MeshRenderer display;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        JetMesh geometry;

        RaycastHit contact;
        GroundPatch ground;
        Vector3 forward, side;
        float floor, contactTime, released, nextBurst;

        // A single tangent plane misses the uphill lip of a hollow. Sample
        // eight directions at one and two metres on the same collider.
        // The tip and all its fans share the slopes, even after a turn.
        internal readonly struct GroundPatch
        {
            readonly Vector3 origin, normal, side, forward;
            readonly Vector4 axes, diagonals, outerAxes, outerDiagonals;

            public GroundPatch(RaycastHit hit, Vector3 side, Vector3 forward)
            {
                origin = hit.point;
                normal = hit.normal;
                this.side = side;
                this.forward = forward;
                var a = (side+forward).normalized;
                var b = (side-forward).normalized;
                axes = Sample(hit,side,forward,1);
                diagonals = Sample(hit,a,b,1);
                outerAxes = Sample(hit,side,forward,2);
                outerDiagonals = Sample(hit,a,b,2);
            }

            public bool Fits(in RaycastHit hit) =>
                (origin-hit.point).sqrMagnitude<.0025f && Vector3.Dot(normal,hit.normal)>.9995f;

            static Vector4 Sample(in RaycastHit hit, Vector3 a, Vector3 b, float reach) =>
                new Vector4(Probe(hit,a,reach),Probe(hit,-a,reach),Probe(hit,b,reach),Probe(hit,-b,reach));

            static float Probe(in RaycastHit hit, Vector3 direction, float reach)
            {
                float height = .45f*reach;
                var ray = new Ray(hit.point+reach*direction+height*hit.normal,-hit.normal);
                return hit.collider.Raycast(ray,out var rim,height-.005f) && Vector3.Dot(hit.normal,rim.normal)>.55f
                    ? (height-rim.distance)/reach : 0;
            }

            static float Rise(Vector4 h, float x, float y) =>
                Mathf.Max(h.x*x,-h.y*x)+Mathf.Max(h.z*y,-h.w*y);

            public float Lift(Vector3 offset)
            {
                if (normal.y==0) return 0;
                float x = Vector3.Dot(offset,side), y = Vector3.Dot(offset,forward);
                float r2 = x*x+y*y;
                if (r2>=9) return 0;
                // Use the higher of the two projections, rotated 45 degrees
                // apart. Keep the strike point fixed and fade past the rim.
                float near = Mathf.Max(Rise(axes,x,y),.70710678f*Rise(diagonals,x+y,x-y));
                if (r2<=1) return near*Mathf.Min(1,16*r2);
                float r = Mathf.Sqrt(r2);
                float far = Mathf.Max(Rise(outerAxes,x,y),.70710678f*Rise(outerDiagonals,x+y,x-y));
                return Mathf.Lerp(near,far,r-1)*Mathf.Min(1,3-r);
            }
        }

        internal struct Plume
        {
            public GroundPatch ground;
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

        float rippleDelay, spinDelay;
        Vector3 lastSpin, lastRipple;
        public bool Draining => contactTime>0 || plumeCount>0;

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
            geometry.Create();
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

        // Deliver pressure to the actual wet cell. A hit on a boulder can
        // still make a transient spray fan but cannot draw a surface ring.
        void Ripple(Vector3 point,Vector3 tangent,bool fresh)
        {
            if (rippleDelay>0 && (lastRipple-point).sqrMagnitude<3.5f) return;
            lastRipple = point;
            rippleDelay = .49f;
            spray.Wake.Impulse(point,fresh?1.08f:.35f,fresh?default:tangent.normalized);
        }

        public bool TrySpinSplash(Vector3 at,float radius,float age)
        {
            if (!spray.Wake.InPool(at) || (spinDelay>0 && (lastSpin-at).sqrMagnitude<1.21f)) return false;
            lastSpin = at;
            spinDelay = .14f-age;
            spray.Wake.Return(at,radius,6.3f);
            return true;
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
            var surface = hit.point;
            var tangent = Vector3.ProjectOnPlane(jet.Incoming,normal);
            bool dry = false;
            if (fresh) nextBurst = 0;
            if (normal.y>=MinGroundNormalY)
            {
                // Only the ripple needs a pool. On solid ground the spray
                // opens at the actual impact, tangent to the hillside.
                if (spray.Wake.Lake(surface,out float level))
                {
                    surface.y = level;
                    normal = Vector3.up;
                    Ripple(surface,tangent,fresh);
                }
                else if (normal.y>.7f && spray.Wake.WaterLevel(surface,out var pool)
                         && (jet.WetHit || pool>surface.y+.065f))
                {
                    // The runoff solver already takes the jet's momentum.
                    // A swept water hit already sits on the free surface.
                    surface.y = pool;
                    normal = Vector3.up;
                }
                else dry = true;
                floor = surface.y;
                if (!dry) { contact.point=surface; contact.normal=normal; }
            }
            else
            {
                // Hand the leading edge of a wall rivulet back to the
                // stream when it reaches the foot of the rock.
                var foot = surface+normal*.37f;
                floor = foot.y = jet.Floor(foot);
                if (spray.Wake.WaterLevel(foot,out float line))
                {
                    floor = foot.y = line;
                    if (contactTime*9>=surface.y-floor) Ripple(foot,normal,false);
                }
            }
            // Keep the foam stable even when the jet is normal to the
            // surface and its projected velocity crosses through zero.
            side = Vector3.Cross(normal,Mathf.Abs(normal.y)<.9f ? Vector3.up : Vector3.forward).normalized;
            forward = Vector3.Cross(side,normal);
            if (!dry) ground = default;
            else if (fresh || !ground.Fits(hit)) ground = new GroundPatch(hit,side,forward);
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
                    origin=surface, normal=normal, floor=floor, ground=ground,
                    along=dir, across=side*c-forward*s,
                    scale=scale, span=scale*Mathf.Lerp(spray.Range(.52f,.85f),spray.Range(.97f,1.35f),fold),
                    reach=power*spray.Range(3.18f,4.24f)*(1+.31f*lead),
                    kick=spray.Range(.92f,2.60f)*(1-.18f*lead),
                    bend=spray.Range(-1,1), fingers=spray.Range(3.4f,7.9f),
                    curl=fold*spray.Range(.43f,1.08f),
                    age=dt*.5f-(i==0 ? 0 : spray.Range(0,.058f)),
                    life=spray.Range(.27f,.39f), seed=spray.Range(0,2*Mathf.PI)
                };
                // Bound falling drops by the lowest corner of this fan.
                // Clamping to the impact height would flatten its downhill
                // side in midair. Crown clips the sheet to the hit plane.
                if (normal.y>=MinGroundNormalY)
                    p.floor += Mathf.Min(0,p.along.y*p.reach)-Mathf.Abs(p.across.y)*p.span;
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
            rippleDelay -= dt;
            spinDelay -= dt;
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

        // Only the stream itself and the impact fans require geometry.
        [BurstCompile]
        struct JetMesh
        {
            public NativeArray<Vector3> points;
            public NativeArray<Vector2> uv, flow;
            public NativeArray<ushort> faces;
            public int count, indices;
            NativeArray<Vector2> circle;
            struct Film
            {
                public float distance, fold, curl, chop;
            }
            NativeArray<Film> films;
            NativeArray<JetFlight.Slice> rows;
            NativeArray<Plume> plumes;
            GroundPatch ground;
            int rowCount, plumeCount;
            Vector3 forward, side, incoming, point, normal;
            float floor, contactTime, released, tileSize;

            public void Create()
            {
                const Allocator allocator = Allocator.Persistent;
                const NativeArrayOptions empty = NativeArrayOptions.UninitializedMemory;
                points = new NativeArray<Vector3>(Capacity,allocator,empty);
                uv = new NativeArray<Vector2>(Capacity,allocator,empty);
                flow = new NativeArray<Vector2>(Capacity,allocator,empty);
                faces = new NativeArray<ushort>(Capacity*6,allocator,empty);
                circle = new NativeArray<Vector2>(Circle(Sides),allocator);
                films = new NativeArray<Film>(Folds*JetFlight.Capacity,allocator,empty);
                rows = new NativeArray<JetFlight.Slice>(JetFlight.Capacity,allocator,empty);
                plumes = new NativeArray<Plume>(Plumes,allocator,empty);
            }

            public void Dispose()
            {
                points.Dispose();
                uv.Dispose();
                flow.Dispose();
                faces.Dispose();
                circle.Dispose();
                films.Dispose();
                rows.Dispose();
                plumes.Dispose();
            }

            public void Draw(JetSurface source, float clock)
            {
                rowCount = source.jet.Count;
                NativeArray<JetFlight.Slice>.Copy(source.jet.rows,rows,rowCount);
                SampleFilms(source.jet.rows,clock*JetFlight.Horizontal);
                plumeCount = source.plumeCount;
                NativeArray<Plume>.Copy(source.plumes,plumes,plumeCount);
                forward = source.forward;
                side = source.side;
                incoming = source.jet.Incoming;
                tileSize = source.jet.TileSize;
                point = source.contact.point;
                normal = source.contact.normal;
                ground = source.jet.Hit.collider ? source.ground : default;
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
                if (mesh.contactTime>0 && mesh.normal.y<MinGroundNormalY)
                {
                    mesh.Foam(clock);
                    mesh.Runoff(clock);
                }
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

            Vector3 Clip(Vector3 position, Vector4 plane)
            {
                Vector3 n = plane;
                if (n.y>=MinGroundNormalY && Vector3.Dot(n,normal)>.9995f)
                    plane.w += ground.Lift(position-point);
                return position+n*Mathf.Max(0,plane.w-Vector3.Dot(position,n));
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
                    float radius = Mathf.Max(row.contactRadius,row.radius*(1+billow*wave));
                    Vertex(Clip(center+normal*radius,row.plane),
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
                        var offset = center-p.origin;
                        float room = Vector3.Dot(offset,p.normal)-.012f-p.ground.Lift(offset);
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
                        y = Mathf.Max(y,-drop+.028f);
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
