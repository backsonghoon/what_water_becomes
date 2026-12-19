using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhatWaterBecomes
{
    // Age existing particles before WaterMorph emits this frame's particles.
    // Newly released particles already carry their fractional frame age.
    [DefaultExecutionOrder(-100), AddComponentMenu("")]
    internal sealed class WaterSplash : MonoBehaviour
    {
        const int Jets = 48, Drops = 26, LargeDrops = 6, Sides = 8;
        // Each large bead sheds one more drop. Reserve the small mesh for
        // every bead first, then spend spare 16-bit indices on bigger ones.
        const int MaxSheets = 88, MaxDrops = 2400;
        const int SmallSides = 6, LargeSides = 12;
        const int SmallVerts = 2+2*SmallSides, LargeVerts = 2+3*LargeSides;
        const int BulbRows = 8, BulbSides = 16, BulbVerts = 2+BulbRows*BulbSides;
        const int MaxVertices = 65534;
        struct Sheet
        {
            public Vector3 root, velocity, along, across, normal;
            public float length, width, bend, curl, roll, seed, spin, age, life, sweep;
            public bool wide, impact, airborne;
        }
        struct WallFilm
        {
            public WaterPlayer.Impact hit;
            public Vector3 across;
            public float age, seed;
        }
        const float FilmLife = .56f;
        const int FilmSides = 128;
        static readonly Vector2[] edgeRing = Circle(FilmSides);
        readonly WallFilm[] films = new WallFilm[2];
        int filmCount;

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
            public Vector3 origin, velocity, neck;
            public float age, life, radius, stretch;
            public bool settle;
        }
        // Two material points leave the crest with different velocities.
        // The neck between them bows, pinches, then feeds the leading bead.
        struct Strand
        {
            public Vector3 root, baseSpeed, tipSpeed, bow, tug;
            public int rim;
            public float radius, age, life, floor, seed;
        }
        struct Ringlet
        {
            public Vector3 point;
            public float age, size, seed;
        }
        readonly Strand[] strands = new Strand[36];
        readonly Ringlet[] rings = new Ringlet[16];
        const int NeckRows = 13, RingSides = 24;
        static readonly Vector2[] rippleCircle = Circle(RingSides);
        int strandCount, ringCount;
        float spacing = .23f, nextPeel, pourSeed;
        int streamCount;

        struct Spray
        {
            public float at, speed, lateral, lift, size, life, stretch, split;
        }

        const int RingSize = LiquidSurface.Sides;
        readonly System.Random random = new System.Random();
        readonly Jet[] jets = new Jet[Jets];
        readonly Spray[] spray = new Spray[Jets*Drops];
        readonly Sheet[] sheets = new Sheet[MaxSheets];
        readonly Drop[] drops = new Drop[MaxDrops];
        static readonly Vector2[] circle = Circle(Sides), thread = Circle(4);
        static readonly Vector2[] bulbRing = Circle(BulbSides);
        static readonly Vector2[] smallRing = Circle(SmallSides), largeRing = Circle(LargeSides);
        readonly List<Vector3> points = new List<Vector3>(MaxVertices);
        readonly List<Vector2> uv = new List<Vector2>(MaxVertices);
        readonly List<int> faces = new List<int>(MaxVertices*6);
        int sheetCount, dropCount;
        float previousPhase = 1;

        Mesh mesh;
        MeshRenderer display;
        MaterialPropertyBlock properties;
        float clock, wakeDistance, dashDrops, wakeSide = 1;
        bool draining;
        Vector3 streamBase, streamLag;
        float streamHeight, streamAmount;

        public static WaterSplash Create(MeshRenderer emitter)
        {
            // Identity scene root. Neither the renderer nor any live particle
            // retains a reference to the emitter or its transform hierarchy.
            var root = new GameObject("Breaking water") { layer = emitter.gameObject.layer };
            if (root.scene!=emitter.gameObject.scene)
                SceneManager.MoveGameObjectToScene(root,emitter.gameObject.scene);
            var system = root.AddComponent<WaterSplash>();
            system.mesh = new Mesh { name="Crests and spray", hideFlags=HideFlags.DontSave };
            system.mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = system.mesh;
            system.display = root.AddComponent<MeshRenderer>();
            system.display.enabled = false;
            system.display.sharedMaterial = emitter.sharedMaterial;
            system.display.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            system.properties = new MaterialPropertyBlock();
            system.properties.SetFloat("_Spray",1);
            return system;
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }

        public void StopEmitting()
        {
            CutJets();
            draining = true;
        }

        internal void CutJets()
        {
            for (int i=0; i<Jets; i++)
            {
                if (!jets[i].attached) continue;
                if (sheetCount<MaxSheets) sheets[sheetCount++] = jets[i].lip;
                jets[i].attached = false;
            }
            previousPhase = 1;
        }

        static Vector2[] Circle(int count)
        {
            var ring = new Vector2[count];
            for (int i=0; i<count; i++)
            {
                float a = (2*Mathf.PI/count)*i;
                ring[i] = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
            return ring;
        }

        internal float Range(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
        static float Ease(float a, float b, float p) => Mathf.SmoothStep(0,1,(p-a)/(b-a));

        public void Begin()
        {
            // A new input cuts the remaining necks. Never redirect an
            // earlier burst or clear particles which are still in flight.
            CutJets();
            previousPhase = 0;
            float offset = Range(0,1), wind = Range(-1.8f,1.8f);
            float cross = Range(0,2*Mathf.PI);
            int count = random.Next(18,24);
            int remaining = Jets*3/4;
            for (int i=0; i<Jets; i++)
            {
                // Thin jets outrun the folding sheets. A second, lower
                // front breaks just as the new silhouette pulls together.
                bool early = i%4==0, late = i%4==2;
                bool wide = !early && random.Next(remaining)<count;
                if (!early) remaining--;
                if (wide) count--;
                int row = random.Next(2);
                float angle = offset + (i+Range(-.87f,.87f))/Jets;
                int j = Mathf.RoundToInt(Mathf.Repeat(angle,1)*RingSize)%RingSize;
                float yaw = j*2f*Mathf.PI/RingSize;
                Vector3 radial = new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw));
                float pitch = Range(-.47f,.47f)+(row==0 ? -.47f : .47f);
                float swell = Mathf.Sin(3*yaw+cross);
                float start = early ? Range(.105f,.17f) : late ? Range(.41f,.52f) :
                              Range(.205f,.325f)-.035f*swell;
                float power = Range(.89f,1.18f)+.17f*swell;
                float sign = random.Next(2)==1 ? 1 : -1;
                jets[i] = new Jet {
                    rim = j+row*RingSize, axis = radial*Mathf.Cos(pitch)+Vector3.up*Mathf.Sin(pitch),
                    tangent = new Vector3(-radial.z,0,radial.x),
                    start = start, release = start+(early ? Range(.12f,.175f) : Range(.16f,.25f)),
                    length = power*(wide ? Range(1.4f,1.93f) : Range(1.06f,1.83f))*(late ? .82f : 1),
                    speed = power*(early ? Range(6.7f,8.8f) : Range(4.1f,6.9f)),
                    fan = wind+Range(-2.7f,2.7f), lift = Range(-1.1f,late ? 2.1f : 4.4f),
                    lip = new Sheet {
                        wide = wide, width = wide ? Range(.38f,.78f) : Range(.083f,.16f),
                        bend = sign*Range(.32f,.87f), curl = Range(-.72f,.72f),
                        roll = Range(-1.22f,1.22f), seed = Range(0,6.28f),
                        spin = sign*Range(2.3f,5.85f), life = wide ? Range(.38f,.61f) : Range(.22f,.39f)
                    }
                };
                for (int k=0; k<Drops; k++)
                {
                    bool large = k<LargeDrops, fine = k>=16;
                    float spread = large ? .52f : fine ? 1 : .77f;
                    // Stagger the release of each size class. The fastest
                    // spray escapes first, heavy globs tear off the lip.
                    float at = k%3==2 ? 1+Range(.04f,.58f) :
                               large ? Range(.66f,1) : Range(.26f,1);
                    spray[i*Drops+k] = new Spray {
                        at = at, speed = spread*Range(.6f,6.6f),
                        lateral = spread*Range(-5.9f,5.9f), lift = spread*Range(-5.2f,5.7f),
                        size = large ? Range(.051f,.094f) : fine ? Range(.012f,.025f) : Range(.025f,.049f),
                        stretch = Range(.65f,large ? 2.6f : 1.68f),
                        split = large ? Range(.055f,.16f) : 0,
                        life = fine ? Range(.38f,.72f) : Range(.58f,.97f)
                    };
                }
            }
        }

        // Analytic flight with linear drag and downward acceleration.
        // Both functions use time in seconds, independent of morph progress.
        const float Drag = .86f, FanRise = .125f;
        static readonly Vector3 terminal = Vector3.down*(18f/Drag);
        static Vector3 Offset(Vector3 v, float t) =>
            terminal*t + (v-terminal)*((1-Mathf.Exp(-Drag*t))/Drag);
        static Vector3 Velocity(Vector3 v, float t) =>
            terminal + (v-terminal)*Mathf.Exp(-Drag*t);

        // Invert Offset so each low arc lands at its own point on the floor.
        static Vector3 Launch(Vector3 displacement, float life)
        {
            float travel = (1-Mathf.Exp(-Drag*life))/Drag;
            return terminal + (displacement-terminal*life)/travel;
        }

        // A transverse split keeps both drops on the same vertical arc.
        void Satellite(Drop parent, Vector3 scatter)
        {
            if (dropCount>=MaxDrops) return;
            float split = parent.life*Range(.16f,.37f);
            drops[dropCount++] = new Drop {
                origin = parent.origin+Offset(parent.velocity,split), radius = .43f*parent.radius,
                velocity = Velocity(parent.velocity,split)+scatter,
                age = parent.age-split, life = parent.life-split, stretch = 1.34f
            };
        }

        static float TimeToFloor(float height, Vector3 velocity)
        {
            // Bound the exponential term in Offset by its asymptote, then
            // bisect the descending crossing, even when the drop starts upward.
            float low = 0, high = (height+Mathf.Max(0,velocity.y-terminal.y)/Drag)/(-terminal.y);
            for (int i=0; i<12; i++)
            {
                float t = .5f*(low+high);
                if (height+Offset(velocity,t).y>0) low = t;
                else high = t;
            }
            return high;
        }

        // Heavy drops often clear the platform they left. Predict that
        // crossing before fade-out and let them fall to the lower floor.
        // TouchDown still verifies the actual endpoint before rippling.
        static float ReturnTime(Vector3 origin, Vector3 velocity, float floor)
        {
            float life = TimeToFloor(origin.y-floor,velocity);
            var end = origin+Offset(velocity,life);
            if (Physics.Raycast(end+Vector3.up*.13f,Vector3.down,out var hit,Mathf.Infinity,
                                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.normal.y>.94f && hit.collider is not CharacterController && hit.point.y<floor-.05f)
                life = TimeToFloor(origin.y-hit.point.y,velocity);
            return life;
        }

        // The large drop and its connecting tube follow the same curved
        // flight. Randomness belongs to the launch, never the render loop.
        internal void Fling(Vector3 origin, Vector3 baseSpeed, Vector3 tipSpeed, float floor,
                            float radius, float age=0, int rim=-1)
        {
            if (draining || dropCount>=MaxDrops || origin.y<=floor || radius<.02f) return;
            float life = ReturnTime(origin,tipSpeed,floor);
            if (life<=age) return;
            var bead = new Drop {
                origin=origin, velocity=tipSpeed, age=age, life=life, radius=radius,
                stretch=Range(.74f,1.6f), settle=true
            };
            Vector3 span = tipSpeed-baseSpeed;
            Vector3 across = Vector3.Cross(span,Vector3.up).normalized;
            if (strandCount<strands.Length && life>.12f)
            {
                float duration = Mathf.Min(.76f*life,Range(.14f,.255f));
                bead.neck = span.normalized*duration;
                strands[strandCount++] = new Strand {
                    root=origin, baseSpeed=baseSpeed, tipSpeed=tipSpeed, rim=rim,
                    bow=across*Range(-.24f,.24f)+Vector3.up*Range(-.26f,.16f),
                    floor=floor, radius=radius, age=age, life=duration, seed=Range(0,6.28f)
                };
            }
            drops[dropCount++] = bead;
            if (Range(0,1)<.78f) Satellite(bead,across*Range(-1.9f,1.9f));
        }

        void DrawStrand(Strand s)
        {
            if (s.age<=0) return;
            float t = s.age/s.life;
            float open = Ease(0,.21f,t);
            float pinch = Ease(.43f,1,t);
            var tail = Offset(s.baseSpeed,s.age)+s.tug;
            var span = Offset(s.tipSpeed,s.age)-tail;
            if (span.sqrMagnitude<.0025f) return;
            var axis = span.normalized;
            var side = Vector3.Cross(axis,Mathf.Abs(axis.y)<.91f ? Vector3.up : Vector3.right).normalized;
            // Keep a compact neck on short jets, then let it sag as the
            // heavier bead stretches it out. Never bend back past its root.
            var curl = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(s.bow,axis),.36f*span.magnitude)*open;
            var start = s.root+tail;
            float wiggle = Mathf.Min(.042f*open,.068f*span.magnitude);
            float radius = 1.18f*s.radius*open*(1-pinch);
            int first = points.Count;
            for (int i=0; i<=NeckRows+1; i++)
            {
                float u = i/(NeckRows+1f);
                float bow = 4*u*(1-u);
                float wave = 12*u-6*t+s.seed;
                var sway = curl+side*(wiggle*Mathf.Sin(wave));
                var p = start+span*u+bow*sway;
                p.y = Mathf.Max(s.floor+.016f,p.y);
                if (i==0 || i==NeckRows+1) points.Add(p);
                else
                {
                    var tangent = (span+4*(1-2*u)*sway+side*(12*bow*wiggle*Mathf.Cos(wave))).normalized;
                    var up = Vector3.Cross(side,tangent).normalized;
                    float bead = .5f+.5f*Mathf.Cos(wave);
                    float cap = Mathf.Sqrt(Mathf.Clamp01(3.3f*bow));
                    float r = radius*cap*(.91f-.56f*bow+.24f*bead*bead)*(1-.76f*pinch*bow);
                    Ring(p,Vector3.Cross(tangent,up)*r,up*(.89f*r),circle);
                }
            }
            Connect(first,NeckRows,Sides);
            for (int j=first; j<points.Count; j++) uv.Add(Vector2.one);
        }

        // A returning glob leaves a tiny capillary ring and a short rebound.
        // Check the actual floor so a drop beyond a step cannot ripple in air.
        void TouchDown(Drop d)
        {
            if (ringCount==rings.Length || d.age-d.life>.1f) return;
            Vector3 at = d.origin+Offset(d.velocity,d.life);
            if (!Physics.Raycast(at+Vector3.up*.13f,Vector3.down,out var hit,.26f,
                                 Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.normal.y<.94f || hit.collider is CharacterController) return;
            rings[ringCount++] = new Ringlet {
                point=hit.point+Vector3.up*.012f, age=d.age-d.life,
                size=Mathf.Clamp(d.radius*Range(2.3f,3.8f),.19f,.48f), seed=Range(0,6.28f)
            };
        }

        void DrawRing(Ringlet ring)
        {
            float t = ring.age/.31f;
            float radius = ring.size*(.15f+t*(1.62f-.77f*t));
            float thickness = Mathf.Min(.032f*(1-t),.64f*radius);
            int first = points.Count;
            for (int j=0; j<RingSides; j++)
            {
                var v = rippleCircle[j];
                Vector3 along = new Vector3(v.x,0,v.y);
                float crest = Mathf.Sin(6*Mathf.PI*j/RingSides+ring.seed+4*t);
                float r = radius*(1+.086f*crest);
                points.Add(ring.point+along*(r-thickness));
                points.Add(ring.point+along*r+Vector3.up*(thickness*(1+.6f*crest)));
                points.Add(ring.point+along*(r+thickness));
                int a = first+3*j, b = first+3*((j+1)%RingSides);
                for (int k=0; k<2; k++,a++,b++)
                {
                    faces.Add(a); faces.Add(b); faces.Add(a+1);
                    faces.Add(a+1); faces.Add(b); faces.Add(b+1);
                }
            }
            for (int j=first; j<points.Count; j++)
                uv.Add(new Vector2(3,(j-first)%3==1 ? 1-t : 0));
            if (t>.001f && t<.59f)
            {
                float hop = Mathf.Sin(t*Mathf.PI/.59f);
                Bead(ring.point+Vector3.up*(.63f*ring.size*hop),Vector3.up,.17f*ring.size*hop,1.7f,false);
            }
        }

        public void Drip(Vector3 origin, Vector3 velocity, float floorY, float radius, float delay=0)
        {
            float height = origin.y-floorY;
            if (draining || dropCount>=MaxDrops || height<=0 || radius<=0) return;
            bool settle = radius>.075f;
            float life = settle ? ReturnTime(origin,velocity,floorY) : TimeToFloor(height,velocity);
            var drop = new Drop {
                origin = origin, velocity = velocity, radius = radius, life = life, age = -delay,
                stretch = Range(.54f,1.38f), settle = settle
            };
            drops[dropCount++] = drop;
            float angle = Range(0,2*Mathf.PI);
            Satellite(drop,new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*Range(.48f,.86f));
        }

        // Sample the same growing sheet we render, including its scalloped lip.
        static Vector3 Lip(Sheet fan, float age, float u, float edge)
        {
            fan.age = age;
            fan.length *= Ease(0,FanRise,age);
            Section(fan,u,out var center,out var side,out var depth);
            var origin = Edge(fan,u,edge,center,side,depth);
            if (fan.impact) origin.y = Mathf.Max(fan.root.y,origin.y);
            return origin;
        }

        // The root either slides over the floor or falls from an airborne
        // starting height. Droplets leave the moving edge at different times.
        void Crest(Vector3 ground, Vector3 reach, Vector3 drift, float width, float life,
                   int beads, float age=0, float height=0, float sweep=0)
        {
            if (sheetCount>=MaxSheets) return;
            var across = Vector3.Cross(reach,Vector3.up).normalized;
            var along = reach.normalized;
            var fan = new Sheet {
                wide = width>.14f, impact = height==0, airborne = height>0,
                root = ground+Vector3.up*(height+.025f),
                length = reach.magnitude, width = width, age = age, life = life, sweep = sweep,
                along = along, across = across, normal = Vector3.Cross(across,along),
                velocity = Launch(drift-Vector3.up*height,life),
                bend = Range(.04f,.25f), curl = Range(-.33f,.33f),
                roll = Range(-.64f,.64f), spin = Range(.48f,1.78f), seed = Range(0,2*Mathf.PI)
            };
            sheets[sheetCount++] = fan;
            reach.y = 0;
            for (int i=0; i<beads && dropCount<MaxDrops; i++)
            {
                float edge = i%2==0 ? 1 : -1;
                float release = Range(.052f,.44f*life);
                var origin = Lip(fan,release,Range(.58f,1),edge);
                var end = ground+drift+reach*Range(.81f,1.78f)+across*(edge*Range(.1f,2.2f)*width);
                float flight = fan.airborne ? life-release+Range(.02f,.16f) :
                               Mathf.Sqrt((origin.y-ground.y)/9)+Range(.07f,.22f);
                bool large = i%4==0;
                float radius = large ? Range(.044f,.078f) : Range(.014f,.038f);
                var drop = new Drop {
                    origin = origin, velocity = Launch(end-origin,flight), radius = Mathf.Min(radius,.5f*width),
                    age = age-release, life = flight, stretch = Range(.78f,2.13f)
                };
                drops[dropCount++] = drop;
                if (large) Satellite(drop,across*(edge*Range(.64f,1.62f)));
            }
        }

        // Emit by distance along the actual path. Backdate each crest
        // within this frame so the two sides stay staggered even at low FPS.
        public void Wake(Vector3 ground, Vector3 velocity, float strength, float runoff, float dt, bool dashing)
        {
            float speed = velocity.magnitude;
            if (draining || strength<=0 || speed<.01f || dt<=0) return;
            var forward = velocity/speed;
            wakeDistance += speed*dt;
            while (wakeDistance>=spacing)
            {
                wakeDistance -= spacing;
                spacing = dashing ? Range(.18f,.39f) : Range(.21f,.41f);
                float age = wakeDistance/speed;
                var at = ground-velocity*age;
                if (Range(0,1)<.71f) wakeSide = -wakeSide;
                var side = Vector3.Cross(forward,Vector3.up)*wakeSide;
                var back = (side*Range(.48f,1.62f)-forward).normalized;
                var foot = at+side*Range(.42f,.71f)-forward*Range(.02f,.31f);
                if (dashing)
                {
                    // Break up the two sides of the wake: low fans skim the
                    // ground while occasional narrow tips peel off the flanks.
                    float lift = Range(0,1);
                    foot += side*Range(-.28f,.25f)-forward*Range(0,.38f);
                    var reach = back*Range(.52f,1.39f)+Vector3.up*(.18f+lift*lift*1.14f);
                    var drift = side*Range(.66f,1.58f)-forward*Range(.1f,.72f);
                    Crest(foot,reach*strength,drift,(.36f-.25f*lift)*strength,Range(.23f,.4f),12,age);
                }
                else
                {
                    float flick = Range(0,1);
                    var reach = back*Range(.83f,1.51f)+Vector3.up*(.22f+flick*flick*.97f);
                    Crest(foot,reach*strength,back*(Range(.68f,1.31f)*strength),Range(.18f,.39f)*strength,
                          Range(.28f,.42f),random.Next(5,11),age,sweep:Range(-.78f,.78f));
                    if (flick>.59f && strength>.64f)
                    {
                        var launch = foot+side*.23f+Vector3.up*Range(.10f,.26f);
                        var kick = back*Range(3.1f,5.55f)+Vector3.up*Range(2.68f,4.76f);
                        Fling(launch,forward*.85f+Vector3.up*1.32f,kick,ground.y,Range(.08f,.135f),age);
                    }
                }

                // A heavier drop rolls off the flank with some forward momentum.
                if (dropCount>=MaxDrops) continue;
                var origin = at+side*Range(1.02f,1.27f)+Vector3.up*Range(.72f,1.18f);
                var end = at+side*Range(1.39f,1.92f)+forward*(Mathf.Min(speed,5.5f)*Range(.04f,.17f));
                float flight = Range(.30f,.57f);
                drops[dropCount++] = new Drop {
                    origin = origin, velocity = Launch(end-origin,flight), radius = Range(.046f,.098f)*strength,
                    age = age, life = flight, stretch = 1.45f
                };

                // Sample a changing point across the rounded back. The bead
                // starts inside the moving skin and falls free as it passes.
                if (runoff<.1f || dropCount>=MaxDrops) continue;
                float angle = Range(-1.04f,1.04f);
                var outward = side*Mathf.Sin(angle)-forward*Mathf.Cos(angle);
                float height = Range(.88f,1.76f);
                var start = at+outward*(1.03f-.32f*Mathf.Abs(height-1.2f))+Vector3.up*height;
                var travel = outward*Range(.16f,.76f)+side*Range(-.28f,.28f)-Vector3.up*height;
                float life = Mathf.Sqrt(height/9)+Range(.04f,.15f);
                var bead = new Drop {
                    origin = start, velocity = Launch(travel,life), radius = Range(.039f,.095f)*runoff,
                    age = age, life = life, stretch = Range(.34f,.78f)
                };
                drops[dropCount++] = bead;
                if (bead.radius>.056f) Satellite(bead,side*Range(.6f,1.36f));
            }
        }

        // The heel pulls a strand out of the trailing film. The next
        // footfall throws a lower, broader fan across the ground.
        public void StepSplash(Vector3 ankle, Vector3 side, Vector3 facing, float floor, float strength, bool lifting)
        {
            var ground = ankle+side*.16f;
            ground.y = floor;
            if (lifting)
            {
                var back = (side*Range(.54f,1.54f)-facing).normalized;
                var v = back*Range(3.2f,5.8f)+Vector3.up*Range(3.42f,5.24f);
                var root = Vector3.Lerp(ground,ankle,.66f);
                Fling(root,.85f*facing+Vector3.up*1.1f,v*strength,floor,Range(.104f,.17f)*strength);
                if (Range(0,1)<.64f)
                    Crest(ground,(back*.85f+Vector3.up*Range(.78f,1.39f))*strength,
                          back*Range(.64f,1.37f),Range(.14f,.27f)*strength,Range(.26f,.43f),9,
                          sweep:Range(-.84f,.84f));
            }
            else
            {
                var reach = side*Range(.8f,1.44f)+facing*Range(-.66f,.39f)+Vector3.up*Range(.21f,.67f);
                Crest(ground,reach*strength,side*(1.17f*strength),Range(.24f,.42f)*strength,
                      Range(.24f,.36f),random.Next(8,15));
            }
        }

        // Let beads break free of the moving upper lip. They carry some
        // forward momentum but stay in world space as the body reforms.
        public void Peel(LiquidSurface surface, Transform source, Vector3 velocity, float floorY, float dt)
        {
            if (dt<=0) return;
            // The base clings to the moving lip until the neck thins.
            // Retain the last displacement at release, even on a wall hit.
            for (int i=0; i<strandCount; i++)
            {
                ref var s = ref strands[i];
                if (s.rim<0 || s.age>.43f*s.life) continue;
                var lip = source.TransformPoint(surface.DashLip(s.rim));
                s.tug = Vector3.ClampMagnitude(lip-s.root-Offset(s.baseSpeed,s.age),1.26f);
            }
            nextPeel -= dt;
            if (nextPeel<=0)
            {
                nextPeel = Range(.023f,.061f);
                int count = random.Next(2,5);
                for (int i=0; i<count; i++)
                {
                    int rim = random.Next(RingSize/2);
                    var v = surface.DashLip(rim);
                    var tip = source.TransformDirection(new Vector3(
                        Mathf.Sign(v.x)*Range(.76f,3.7f),Range(.36f,3.6f),-Range(1.5f,4.3f)));
                    Fling(source.TransformPoint(v),.43f*velocity+Vector3.up*Range(.2f,2.3f),
                          .084f*velocity+tip,floorY,Range(.084f,.168f),rim:rim);
                }
            }
            dashDrops += dt*171;
            while (dashDrops>=1)
            {
                dashDrops--;
                var lip = surface.DashLip(random.Next(RingSize/2));
                var scatter = new Vector3(lip.x*Range(.74f,2.45f),Range(.35f,2.8f),-Range(.3f,2.2f));
                Drip(source.TransformPoint(lip),source.TransformDirection(scatter)+.21f*velocity,
                     floorY,Range(.024f,.061f));
            }
        }

        public void Slosh(Vector3 ground, Vector3 impulse, float strength)
        {
            if (draining || strength<=0) return;
            var side = Vector3.Cross(impulse,Vector3.up);
            int count = random.Next(2,5)+Mathf.RoundToInt(6*strength);
            for (int i=0; i<count; i++)
            {
                float angle = 2.28f*((i+Range(.08f,.92f))/count-.5f);
                var outward = impulse*Mathf.Cos(angle)+side*Mathf.Sin(angle);
                // High tongues tear away from the flank in small groups.
                float h = Range(0,1)<.37f ? Range(.58f,1.28f)*strength : 0;
                var reach = outward*Range(.89f,1.56f)+Vector3.up*Range(.33f,1.16f);
                Crest(ground+outward*.58f,reach*strength,outward*(1.32f*strength),
                      Range(.18f,.46f)*strength,Range(.31f,.47f),random.Next(8,15),-Range(0,.042f),h);
                if (strength>.56f && Range(0,1)<.52f)
                {
                    var root = ground+outward*.68f+Vector3.up*(.14f+h);
                    var tip = outward*Range(3.6f,6.4f)+Vector3.up*Range(2.1f,4.7f);
                    Fling(root,outward*.81f+Vector3.up*1.46f,tip*strength,
                          ground.y,Range(.085f,.16f),-Range(.01f,.079f));
                }
            }
        }

        // At the apex the outer skin keeps travelling while the core pours
        // down. The exposed lips curl upward and separate into falling beads.
        public void Shed(Vector3 ground, float height, Vector3 velocity)
        {
            int count = random.Next(7,13);
            float offset = Range(0,2*Mathf.PI);
            Vector3 carried = Vector3.ClampMagnitude(velocity,5);
            for (int i=0; i<count; i++)
            {
                float a = offset+(i+Range(-.27f,.27f))*2*Mathf.PI/count;
                var radial = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float bulge = Range(.72f,1.24f);
                var reach = radial*Range(.19f,.61f)+Vector3.up*Range(.37f,1.09f);
                float life = Range(.28f,.43f);
                var drift = radial*Range(.36f,.92f)+carried*(life*.76f);
                float h = Mathf.Max(.1f,height+Range(-.64f,.51f));
                var root = ground+radial*.66f;
                if (Range(0,1)<.48f)
                    Crest(root,reach,drift,Range(.09f,.23f),life,7,height:h);
                var v = carried*Range(.47f,1.05f)+radial*(3.26f*bulge)+Vector3.up*Range(.25f,3.44f);
                Fling(root+Vector3.up*h,carried+Vector3.up*Range(-2.2f,.54f),v,
                      ground.y,Range(.098f,.182f)*bulge,-Range(0,.067f));
            }
        }

        public void Takeoff(Vector3 ground, Vector3 velocity, float age)
        {
            if (draining) return;
            float offset = Range(0,2*Mathf.PI);
            // A few curling, split lips rise from the footprint. Keep most
            // of the displaced water low and send it out along the floor.
            pourSeed = Range(0,64);
            streamCount = random.Next(8,14);
            int count = random.Next(13,20);
            int spires = random.Next(3,7);
            Vector3 carried = Vector3.ClampMagnitude(velocity,5);
            for (int i=0; i<count; i++)
            {
                float angle = offset+(i+Range(-.33f,.33f))*2*Mathf.PI/count;
                var radial = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                if (random.Next(count-i)<spires)
                {
                    spires--;
                    float h = Range(1.52f,2.57f);
                    var reach = radial*Range(.38f,.68f)+Vector3.up*h;
                    var drift = carried*Range(.12f,.23f)+radial*Range(.24f,.64f);
                    Crest(ground+radial*.34f,reach,drift,Range(.16f,.24f),Range(.38f,.46f),18,
                          age,sweep:(random.Next(2)==0 ? 1 : -1)*Range(.56f,1.11f));
                    // A rising cord connects the launch pool to the drop.
                    Vector3 v = carried*Range(.53f,1.04f)+radial*Range(.74f,2.37f);
                    Fling(ground+radial*.55f+Vector3.up*.12f,v*.25f+Vector3.up*2.6f,
                          v+Vector3.up*Range(7.15f,10.1f),ground.y,Range(.10f,.19f),age);
                }
                else
                {
                    var reach = radial*Range(.52f,1.16f)+Vector3.up*Range(.16f,.85f);
                    var drift = carried*.04f+radial*Range(.52f,.97f);
                    Crest(ground+radial*.53f,reach,drift,Range(.09f,.27f),Range(.26f,.36f),10,age);
                }
            }
        }

        public void Impact(Vector3 floorPoint, Vector3 carried, Vector3 facing, float force)
        {
            if (draining) return;
            // The base runs along the floor as the edge rolls up and fragments.
            // At .18 seconds the tips reach the puddle's 1.9 m rim.
            // Spread the weight into a different set of lobes on each
            // impact. The leading lip carries more water than the lee side.
            float bias = Mathf.Clamp01(carried.magnitude/5);
            Vector3 direction = carried.normalized;
            int fans = random.Next(14,22);
            int lobes = random.Next(2,6);
            float offset = Range(0,2*Mathf.PI);
            float crest = Range(0,2*Mathf.PI);
            float scale = Mathf.Sqrt(force);
            for (int i=0; i<fans && sheetCount<MaxSheets; i++)
            {
                float yaw = offset + (i+Range(-.32f,.32f))*2*Mathf.PI/fans;
                var radial = new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw));
                var tangent = new Vector3(-radial.z,0,radial.x);
                float gust = .5f+.5f*Mathf.Cos(yaw*lobes+crest);
                float lead = Vector3.Dot(direction,radial)*bias;
                float power = scale*(.83f+.37f*gust+.23f*lead);
                // Leave a lower opening in front as the eyes rise out of the
                // landing. Carry the displaced water along the ground there.
                float front = Ease(.46f,.92f,Vector3.Dot(facing,radial));
                float lift = 1-.79f*front;
                var axis = (radial+Vector3.up*(lift*Range(.04f,.23f))).normalized;
                var root = floorPoint+radial*Range(.32f,.51f)+Vector3.up*.025f;
                float life = Range(.28f,.38f)-.055f*front;
                Vector3 drift = carried*(.046f*scale);
                var fan = new Sheet {
                    wide = true, impact = true, root = root, life = life,
                    along = axis, across = tangent, normal = Vector3.Cross(tangent,axis),
                    velocity = Launch(radial*((Range(1.22f,1.67f)+.24f*front)*power)+drift,life),
                    length = Range(.81f,1.18f)*power, width = Range(.29f,.54f)*scale,
                    bend = Range(.05f,.22f), curl = Range(-.22f,.22f),
                    roll = Range(-.2f,.2f), spin = Range(-.95f,-.36f), seed = Range(0,2*Mathf.PI)
                };
                sheets[sheetCount++] = fan;

                // Shed beads from the moving scalloped edges. Negative ages
                // defer their release without retaining a link to the player.
                for (int k=0; k<18 && dropCount<MaxDrops; k++)
                {
                    // Fine mist breaks free on contact, ahead of the rim.
                    bool mist = k>=13;
                    float release = mist ? Range(0,.012f) : Range(.035f,.16f);
                    float edge = k%2==0 ? 1 : -1;
                    var origin = Lip(fan,release,Range(.44f,.98f),edge);
                    if (mist) origin.y += Range(.055f,.14f);
                    var end = floorPoint+radial*(Range(2.02f,3.06f)*power)+tangent*(edge*Range(.08f,.71f))+drift;
                    float flight = mist ? Range(.135f,.23f) : Range(.22f,.49f)*(1-.36f*front);
                    drops[dropCount++] = new Drop {
                        origin = origin, velocity = Launch(end-origin,flight),
                        age = -release, life = flight, stretch = Range(.45f,1.35f),
                        radius = scale*(k<4 ? Range(.049f,.087f) : Range(.016f,.041f))
                    };
                }
                // A second, taller front overturns in the gaps between low fans.
                if (Range(0,1)<.12f+.46f*gust)
                {
                    var reach = radial*(Range(.85f,1.47f)+.33f*front)+Vector3.up*(lift*Range(.86f,1.68f));
                    Crest(floorPoint+radial*.36f+tangent*.17f,reach*power,radial*(Range(1.18f,1.91f)*power)+drift,
                          Range(.18f,.42f)*scale,Range(.35f,.49f)-.11f*front,14,-Range(.023f,.083f),sweep:Range(-.9f,.9f));
                }
                if (Range(0,1)<.33f+.42f*gust)
                {
                    var v = radial*Range(3.6f,6.68f)+tangent*Range(-1.37f,1.37f);
                    v.y = lift*Range(3.1f,6.04f);
                    Fling(root,radial*(2.1f*power)+Vector3.up*1.3f,
                          v*power+carried*.18f,floorPoint.y,Range(.092f,.166f)*scale,-Range(.024f,.112f));
                }
            }
        }

        // A radially spreading sheet in the actual plane of impact. The rolled
        // edge breaks away into the room, while the inner film drains down.
        static Vector3 WallPoint(WallFilm film, float age, int j, float r, float depth)
        {
            var hit = film.hit;
            var dir = edgeRing[j];
            float angle = 2*Mathf.PI*j/FilmSides;
            float spread = 1-Mathf.Pow(1-Mathf.Clamp01(age/.162f),3);
            float drain = Ease(.15f,FilmLife,age);
            float phase = film.seed+age*4.6f;
            float roll = Mathf.Sin(4*angle+phase)+.61f*Mathf.Cos(7*angle-phase);
            float fold = Mathf.Sin(11*angle+.8f*roll-phase)+.48f*Mathf.Sin(18*angle+phase);
            float curl = Ease(.57f,1,r)*spread;
            float width = (.32f+spread*(1.03f+hit.energy))*(1-drain);
            float radius = width*r*(1+.079f*roll+curl*(.067f*fold+.056f*roll));
            // The two shoulders climb and tip outwards. The thin necks
            // between them collapse first, leaving curling lips and rivulets.
            float x = dir.x*radius*(1.07f-.11f*dir.y)+hit.tangent*width*(.32f+.44f*r)*spread;
            float shoulder = dir.x*dir.x*curl;
            float y = dir.y*radius*(.83f+.13f*dir.y)+.39f*shoulder+.16f*spread-6.7f*age*age;
            float lift = .072f+.38f*(1-r*r)*(1-spread)+curl*(.18f+.095f*roll+.093f*fold);
            float thickness = .052f+.17f*(1-r*r)+.062f*curl;
            float z = .025f+Mathf.Max(0,lift+depth*thickness)*(1-drain);
            if (hit.curvature>.01f)
            {
                float arc = Mathf.Clamp(x*hit.curvature,-1.22f,1.22f);
                float bend = 1/hit.curvature;
                float loose = x-arc*bend;
                x = Mathf.Sin(arc)*(bend+z)+loose*Mathf.Cos(arc);
                z = Mathf.Cos(arc)*(bend+z)-bend-loose*Mathf.Sin(arc);
            }
            // Redirect the bottom of the sheet along the ground.
            float low = hit.floor+.035f-hit.center.y;
            if (y<low)
            {
                z += (low-y)*(.34f+.25f*r);
                y = low+.045f*curl;
            }
            return hit.center + film.across*x + Vector3.up*y + hit.normal*z;
        }

        public void Wall(WaterPlayer.Impact hit)
        {
            if (draining) return;
            var film = new WallFilm {
                hit = hit, across = Vector3.Cross(Vector3.up,hit.normal),
                seed = Range(0,2*Mathf.PI)
            };
            if (filmCount==films.Length) films[0] = films[--filmCount];
            films[filmCount++] = film;

            // Fine spray races ahead of the sheet. Larger beads peel directly
            // off its moving edge, then fly freely under drag and gravity.
            int count = Mathf.RoundToInt((34+63*hit.energy)*Range(.84f,1.18f));
            for (int i=0; i<count && dropCount<MaxDrops; i++)
            {
                int j = random.Next(FilmSides);
                Vector2 dir = edgeRing[j];
                bool mist = i%3==0;
                float release = mist ? Range(.002f,.034f) : Range(.05f,.197f);
                var origin = WallPoint(film,release,j,1,0);
                float speed = (mist ? Range(5,10) : Range(1.1f,4.8f))*(.46f+.54f*hit.energy);
                var outward = Vector3.Lerp(hit.normal,(origin-hit.center+hit.normal).normalized,
                    Mathf.Clamp01(hit.curvature)).normalized;
                outward.y = 0;
                var velocity = film.across*((dir.x+.52f*hit.tangent)*speed)
                             + outward*Range(.65f,4.7f)
                             + Vector3.up*(dir.y*speed+Range(.2f,2.25f));
                if (origin.y<hit.floor+.2f) velocity.y = Range(.7f,3.4f);
                float radius = mist ? Range(.012f,.034f) : Range(.028f,.079f);
                Drip(origin,velocity,hit.floor,radius,release);
            }
            // Open ribbons peel to either side a beat after contact. Keep
            // the broader base connected as the tips arc back into the air.
            int ribbons = random.Next(6,11);
            int sign = random.Next(2)==0 ? 1 : -1;
            float phase = Range(0,1);
            for (int i=0; i<ribbons; i++)
            {
                if (Range(0,1)<.76f) sign = -sign;
                float lift = Mathf.Repeat(phase+.618034f*i+Range(-.12f,.12f),1);
                var along = film.across*sign;
                float push = (.46f+.54f*hit.energy)*(1+.28f*sign*hit.tangent);
                var toe = hit.center+along*Range(.2f,.53f)+hit.normal*.17f;
                float height = toe.y-hit.floor;
                toe.y = hit.floor;
                var reach = along*((1.6f-.9f*lift)*push)+Vector3.up*(lift*push*1.73f)
                          + hit.normal*Range(.14f,.7f);
                var drift = along*Range(.9f,1.95f)*push+hit.normal*Range(.58f,1.1f);
                Crest(toe,reach,drift,Range(.1f,.29f)*push,Range(.32f,.53f),8,
                      -Range(.012f,.084f),height,sign*Range(.39f,.98f));
            }
            // Start at the curling rim in the local plane of the wall. Even
            // on rounded posts the detached tip travels away from the surface.
            int heavy = random.Next(3,7);
            for (int i=0; i<heavy; i++)
            {
                int j = Mathf.FloorToInt((i+Range(.09f,.91f))*FilmSides/heavy);
                float release = Range(.062f,.172f);
                var root = WallPoint(film,release,j,1,.33f);
                Vector3 normal = hit.normal;
                if (hit.curvature>.01f)
                {
                    normal += hit.curvature*(root-hit.center);
                    normal.y = 0;
                    normal.Normalize();
                }
                var across = Vector3.Cross(Vector3.up,normal);
                var travel = across*((edgeRing[j].x+.54f*hit.tangent)*Range(1.2f,3.7f));
                var v = normal*Range(2.55f,5.15f)+travel*hit.energy;
                v.y = Range(.74f,3.5f)+1.1f*edgeRing[j].y;
                Fling(root,travel*.57f+normal*.42f,v,hit.floor,Range(.084f,.159f),-release);
            }
        }

        // Walk out to the rim and back along the wall to close the sheet.
        // The label carries radial distance for rim foam in the water shader.
        void DrawWall(WallFilm film)
        {
            const int rows = 11;
            int first = points.Count;
            for (int i=0; i<=rows+1; i++)
            {
                float a = i*Mathf.PI/(rows+1);
                float r = Mathf.Sin(a), depth = Mathf.Cos(a);
                int count = i==0 || i==rows+1 ? 1 : FilmSides;
                for (int j=0; j<count; j++)
                {
                    points.Add(WallPoint(film,film.age,j,r,depth));
                    uv.Add(new Vector2(2,r));
                }
            }
            Connect(first,rows,FilmSides);
        }

        // Small, sagging films peel away from the stream and meet it again
        // farther down. Use the actual falling height, including the collapse.
        public void Pour(Vector3 foot, float height, float amount, Vector3 lag)
        {
            streamBase = foot;
            streamLag = lag;
            streamHeight = height;
            streamAmount = Ease(.65f,1,amount)*Ease(1.1f,3.2f,height);
        }

        void DrawStreams()
        {
            const int rows = 14;
            for (int i=0; i<streamCount; i++)
            {
                float seed = pourSeed+i*2.39996f+.43f*Mathf.Sin(i*pourSeed);
                float phase = Mathf.Repeat(.61f*i+.27f*seed-clock*(1.24f+.19f*Mathf.Cos(seed)),1);
                float strength = Ease(0,.13f,phase)*(1-Ease(.81f,1,phase))*streamAmount;
                if (strength<.01f) continue;
                Vector3 outward = new Vector3(Mathf.Cos(seed),0,Mathf.Sin(seed));
                Vector3 side = Vector3.Cross(outward,Vector3.up);
                float length = .25f+.12f*Mathf.Sin(seed*3);
                int first = points.Count;
                for (int k=0; k<=rows+1; k++)
                {
                    float u = k/(rows+1f);
                    float h = .02f+(.96f-length)*phase+length*u;
                    float bow = Mathf.Sin(u*Mathf.PI);
                    float fold = 8*u+seed+phase*9;
                    float r = LiquidSurface.StreamRadius(h);
                    float offset = strength*bow*(.27f+.115f*Mathf.Sin(fold))-.085f*(1-bow);
                    Vector3 p = streamBase + Vector3.up*(h*streamHeight) +
                        LiquidSurface.StreamBend(h)*streamLag + outward*(r+offset) + side*(.06f*Mathf.Cos(fold));
                    if (k==0 || k==rows+1) points.Add(p);
                    else
                    {
                        float width = strength*bow*(.087f+.051f*Mathf.Cos(fold*1.8f));
                        Ring(p,outward*width*.42f,side*width,smallRing);
                    }
                }
                Connect(first,rows,smallRing.Length);
                for (int j=first; j<points.Count; j++) uv.Add(Vector2.one);
                var bead = streamBase + Vector3.up*(phase*streamHeight) +
                    LiquidSurface.StreamBend(phase)*streamLag+outward*(LiquidSurface.StreamRadius(phase)+.21f);
                Bead(bead,Vector3.down,.054f*strength,1.7f,false);
            }
        }

        public void Emit(WaterWaves flow, Vector3[] body, Matrix4x4 world, float dt)
        {
            if (draining || previousPhase>=1) return;
            if (!flow.Active)
            {
                // Coarse steps can skip the release event on a short morph.
                CutJets();
                return;
            }
            for (int i=0; i<Jets; i++) Break(i,flow.Phase,dt,flow.Rim,body,world);
            previousPhase = flow.Phase;
        }

        void Update() => Simulate(WaterMorph.FrameDelta);

        // Flight has no dependency on a mesh, a parent transform or morph
        // progress. Negative ages are delayed emissions from airborne water.
        void Simulate(float dt)
        {
            if (dt<=0) return;
            clock += dt;
            int n = 0;
            for (int i=0; i<strandCount; i++)
            {
                var s = strands[i];
                s.age += dt;
                if (s.age<s.life) strands[n++] = s;
            }
            strandCount = n;
            n = 0;
            for (int i=0; i<ringCount; i++)
            {
                var r = rings[i];
                r.age += dt;
                if (r.age<.31f) rings[n++] = r;
            }
            ringCount = n;
            n = 0;
            for (int i=0; i<filmCount; i++)
            {
                var f = films[i];
                f.age += dt;
                if (f.age<FilmLife) films[n++] = f;
            }
            filmCount = n;
            n = 0;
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
                else if (d.settle) TouchDown(d);
            }
            dropCount = n;
        }

        void LateUpdate()
        {
            if (previousPhase>=1 && dropCount==0 && sheetCount==0 && filmCount==0 &&
                strandCount==0 && ringCount==0 && streamAmount<=0)
            {
                if (display.enabled) display.enabled = false;
                if (mesh.vertexCount!=0) mesh.Clear();
                if (draining) Destroy(gameObject);
                return;
            }

            points.Clear();
            uv.Clear();
            faces.Clear();
            if (streamAmount>0)
            {
                DrawStreams();
                streamAmount = 0;
            }
            for (int i=0; i<Jets; i++)
                if (jets[i].attached) DrawSheet(jets[i].lip);
            for (int i=0; i<sheetCount; i++) DrawSheet(sheets[i]);
            for (int i=0; i<filmCount; i++) DrawWall(films[i]);
            // Keep the 16-bit mesh safe even on a morph interrupted by a
            // landing. Reserve all live beads before optional surface detail.
            int room = MaxVertices-dropCount*SmallVerts;
            for (int i=0; i<strandCount && points.Count+2+NeckRows*Sides<=room; i++)
                DrawStrand(strands[i]);
            for (int i=0; i<ringCount && points.Count+3*RingSides+SmallVerts<=room; i++)
                DrawRing(rings[i]);
            int spare = room-points.Count;
            for (int i=0; i<dropCount; i++)
            {
                Drop d = drops[i];
                if (d.age<=0) continue;
                float r = d.radius*Ease(0,.021f,d.age)*(1-Ease(d.settle ? .90f : .67f,1,d.age/d.life));
                if (r<.0006f) continue;
                Vector3 v = Velocity(d.velocity,d.age);
                float speed = v.magnitude;
                float pull = d.stretch*Mathf.Exp(-10*d.age);
                float ratio = 1+pull+.046f*speed+.24f*Mathf.Sin(31*d.age+46*d.radius)*Mathf.Exp(-4*d.age);
                Vector3 axis = speed>.01f ? v/speed : Vector3.down;
                if (d.settle)
                {
                    // Tension stretches a heavy drop along its neck until
                    // pinch-off. Then it rounds out and follows the flight.
                    float cut = d.neck.magnitude;
                    if (d.age<cut)
                        axis = Vector3.Slerp(d.neck/cut,axis,Ease(.42f*cut,cut,d.age));
                    ratio = 1+.64f*(ratio-1);
                }
                bool round = r>.08f && spare>=BulbVerts-SmallVerts;
                bool full = r>.04f && spare>=LargeVerts-SmallVerts;
                spare -= round ? BulbVerts-SmallVerts : full ? LargeVerts-SmallVerts : 0;
                Bead(d.origin+Offset(d.velocity,d.age),axis,r,ratio,full,round);
            }

            mesh.Clear();
            display.enabled = points.Count>0;
            if (!display.enabled) return;
            mesh.SetVertices(points);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(faces,0,false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            properties.SetFloat("_Clock",clock);
            display.SetPropertyBlock(properties);
        }

        void Break(int index, float p, float dt, float[] rim, Vector3[] body, in Matrix4x4 world)
        {
            ref Jet jet = ref jets[index];
            if (p<=jet.start || previousPhase>=jet.release) return;
            float duration = jet.release-jet.start;
            float t = (p-jet.start)/duration;
            float last = (previousPhase-jet.start)/duration;
            float step = Mathf.Max(1e-6f,t-last);
            int ring = Mathf.FloorToInt(rim[jet.rim]);
            int anchor = 1+(ring-1)*RingSize+jet.rim%RingSize;
            Vector3 root = Vector3.Lerp(body[anchor],body[anchor+RingSize],rim[jet.rim]-ring);
            Vector3 position = world.MultiplyPoint3x4(root);
            Sheet lip = jet.lip;
            Vector3 old = jet.attached ? lip.root : position;
            Vector3 impulse = Vector3.ClampMagnitude((position-old)/dt,8);
            lip.root = Vector3.Lerp(old,position,(1-last)/step);
            lip.along = world.MultiplyVector(jet.axis).normalized;
            lip.across = world.MultiplyVector(jet.tangent).normalized;
            lip.normal = Vector3.Cross(lip.across,lip.along);
            lip.velocity = lip.along*jet.speed + lip.across*jet.fan + Vector3.up*jet.lift + .37f*impulse;
            lip.length = jet.length*Ease(0,1,t);
            lip.age = Mathf.Max(0,t-1)*dt/step;
            jet.lip = lip;
            jet.attached = t<1 && lip.length>.008f;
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
                lip.length = jet.length*Ease(0,1,eventTime);
                lip.age = delay;
                float edge = k%2==0 ? 1 : -1;
                Vector3 origin;
                Vector3 launch = Velocity(lip.velocity,delay)+lip.along*s.speed+
                                 lip.across*s.lateral+lip.normal*s.lift;
                if (lip.wide && k<LargeDrops)
                {
                    // Launch from the same moving filament we draw below.
                    Fork(lip,edge,out var basePoint,out var reach,out var bow);
                    origin = basePoint+reach+bow;
                    launch += reach+2*bow;
                }
                else
                {
                    float u = .76f+.2f*Mathf.Sin(lip.seed+k*3.71f);
                    Section(lip,u,out var center,out var side,out var depth);
                    origin = Edge(lip,u,edge,center,side,depth);
                }
                drops[dropCount++] = new Drop {
                    origin = origin, velocity = launch, radius = s.size, life = s.life,
                    age = age, stretch = s.stretch
                };
                // A fine satellite pinches off behind a stretched glob.
                // Schedule it once from the parent's exact ballistic path.
                if (s.split>0 && dropCount<MaxDrops)
                {
                    Vector3 v = Velocity(launch,s.split);
                    drops[dropCount++] = new Drop {
                        origin = origin+Offset(launch,s.split)-v.normalized*s.size,
                        velocity = v*.79f+lip.across*(edge*1.35f)+lip.normal*(.4f*s.lift),
                        radius = .38f*s.size, life = .68f*s.life, age = age-s.split, stretch = 1.7f
                    };
                }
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
            bool loose = s.impact || s.airborne;
            float twist = s.roll*(u+.55f*t)+(loose ? .24f : .46f)*t*Mathf.Sin(6*u+s.seed);
            Vector3 span = s.across*Mathf.Cos(twist)+up*Mathf.Sin(twist);
            Vector3 normal = Vector3.Cross(span,axis);
            float fold = s.seed+.87f*Mathf.Sin(7*u+s.seed)+s.age*11;
            float ripple = Mathf.Sin((loose ? 10 : 16)*u-fold);
            float arc = u*u*(1.43f-.68f*u);
            float scale = s.length*(1-.37f*t)*shrink;
            float chop = loose ? .012f : s.wide ? .047f : .016f;
            center = s.root + Offset(s.velocity,s.age) + scale*(
                axis*(u+.52f*t*(u-.45f)) + span*(s.curl*arc+chop*u*ripple)
                + up*(s.bend*(arc-.29f*Mathf.Sin(4.5f*u))+chop*u*Mathf.Sin(21*u+fold)));
            if (s.sweep!=0)
            {
                // Bend a rising sheet sideways, then curl its tip back over
                // the rim. Lip() samples this same curve to release droplets.
                float phase = 5.6f*u-1.6f*t;
                float hook = Ease(.68f,1,u);
                Vector3 radial = Vector3.Cross(Vector3.up,s.across);
                float sweep = .21f*Mathf.Sin(phase)*Ease(0,.35f,u)+.09f*hook;
                center += scale*(s.across*(s.sweep*sweep)
                               + radial*(.19f*Mathf.Sin(3.7f*u)-.11f*hook)
                               - Vector3.up*(.19f*hook*hook));
            }
            if (s.impact) center.y = Mathf.Lerp(s.root.y,center.y,Ease(0,.68f,u));
            float growth = Mathf.Min(1,s.length*2.2f);
            float width = growth*shrink*s.width;
            if (loose)
            {
                // Surface tension rounds both ends. A bead gathers at the
                // crest and a thin neck closes behind it as the sheet drains.
                float cap = Mathf.Sqrt(Mathf.Clamp01(10*u*(1-u)));
                float pinch = Ease(.53f,.77f,u)*(1-Ease(.77f,.92f,u));
                float lip = Ease(.76f,.92f,u);
                float bead = .42f+.10f*Mathf.Sin(s.seed);
                float spanSize = Mathf.Lerp(.31f+.61f*Mathf.Sin(3.2f*u),bead,lip);
                float thickness = s.wide ? .24f+.07f*ripple : .58f+.10f*ripple;
                float pulse = 1+.19f*ripple-.13f*Mathf.Sin(6*u+s.seed-4*t);
                width *= cap*(1-pinch*(.27f+.46f*t));
                side = span*(width*spanSize*pulse*(1-.38f*t));
                depth = normal*(width*Mathf.Lerp(thickness,bead,lip));
                return;
            }
            float flare = s.wide ? .16f+.88f*Mathf.Sin(2.84f*u) :
                                   .21f+.96f*(1-u)*(1-u)+.25f*Ease(.71f,.92f,u);
            // As the sheet stretches, uneven thinning forms narrow necks
            // between lobes. Keep the two sides deliberately asymmetric.
            float neck = .5f+.5f*Mathf.Cos(11*u+s.seed-3*t);
            flare *= 1-(.46f+.51f*t)*neck*neck;
            side = span*(width*flare*(1+.24f*ripple+.14f*Mathf.Cos(31*u+fold))*(1-.55f*t));
            depth = normal*(width*(s.wide ? .126f : .45f)*(.78f+.24f*Mathf.Sin(21*u+fold)));
        }

        // Same scalloped, cupped edge for the sheet, forks and launch sites.
        static Vector3 Edge(Sheet s, float u, float sign, Vector3 center, Vector3 side, Vector3 depth)
        {
            if (!s.wide) return center+sign*side;
            if (s.impact || s.airborne)
            {
                float roll = 1-Ease(.56f,.94f,u);
                float wave = 9*u+s.seed-8*s.age;
                return center+side*(sign+.24f*Mathf.Sin(wave)*roll)
                             +depth*((.72f*Mathf.Cos(wave)+.32f*sign)*roll);
            }
            float scallop = .42f*Mathf.Sin(21*u-14*s.age+s.seed);
            float fold = 1.46f*Mathf.Sin(10*u+s.seed+7*s.age)+.76f*sign;
            return center+side*(sign+scallop)+depth*fold;
        }

        static void Fork(Sheet s, float sign, out Vector3 start, out Vector3 reach, out Vector3 bow)
        {
            // Two staggered fingers grow out of opposite edges of a fold.
            float u = sign>0 ? .65f : .8f;
            Section(s,u,out var center,out var side,out var depth);
            start = Edge(s,u,sign,center,side,depth);
            float scale = s.length*(.31f+.11f*Mathf.Sin(s.seed+sign))*(1-Ease(.24f,.79f,s.age/s.life));
            float angle = s.spin*s.age*(.57f+.83f*u);
            Vector3 along = s.along*Mathf.Cos(angle)+s.normal*Mathf.Sin(angle);
            reach = scale*(.74f*along+sign*.94f*side.normalized);
            bow = scale*(depth.normalized*(1.12f*s.bend+.28f*sign)-sign*.5f*side.normalized);
        }

        void DrawFork(Sheet s, float sign)
        {
            Fork(s,sign,out var start,out var reach,out var bow);
            float length = reach.magnitude;
            if (length<.035f) return;
            Vector3 a = Vector3.Cross(reach,s.across).normalized;
            Vector3 b = Vector3.Cross(a,reach).normalized;
            float radius = Mathf.Min(.091f*s.width,length*.103f);
            int first = points.Count;
            points.Add(start-.025f*reach);
            for (int i=1; i<=5; i++)
            {
                float u = (i-1)*.23f;
                float r = radius*(i==5 ? 1.09f : .49f+1.5f*(1-u)*(1-u));
                Ring(start+u*(reach+u*bow),a*r,b*r,thread);
            }
            points.Add(start+reach+bow);
            Connect(first,5,thread.Length);
        }

        void DrawSheet(Sheet s)
        {
            if (s.age>.984f*s.life) return;
            bool loose = s.impact || s.airborne;
            if (loose)
            {
                s.length *= Ease(0,FanRise,s.age);
                if (s.length<.008f) return;
            }
            int first = points.Count;
            // The free sheet spends the old pair of fork meshes on a
            // smoother, rounded lip within the same 198-vertex budget.
            int rows = loose ? (s.wide ? 24 : 17) : (s.wide ? 19 : 11);
            Section(s,0,out var root,out _,out _);
            points.Add(root);
            for (int i=1; i<=rows; i++)
            {
                float u = i/(rows+1f);
                if (loose) u = .5f-.5f*Mathf.Cos(u*Mathf.PI);
                Section(s,u,out var center,out var side,out var depth);
                Vector3 right = Edge(s,u,1,center,side,depth)-center-side;
                Vector3 left = Edge(s,u,-1,center,side,depth)-center+side;
                for (int j=0; j<Sides; j++)
                {
                    Vector2 c = circle[j];
                    // Cup the thin face and scallop the edge.
                    Vector3 fold = Vector3.LerpUnclamped(left,right,.5f+.5f*c.x);
                    points.Add(center+side*c.x+depth*c.y+fold*(c.x*c.x));
                }
            }
            Section(s,1,out var tip,out _,out _);
            points.Add(tip);
            Connect(first,rows,Sides);
            if (s.wide && !loose)
            {
                DrawFork(s,1);
                DrawFork(s,-1);
            }
            for (int i=first; i<points.Count; i++) uv.Add(Vector2.one);
        }

        void Bead(Vector3 center, Vector3 direction, float r, float ratio, bool full, bool round=false)
        {
            Vector3 a = Vector3.Cross(direction,Mathf.Abs(direction.y)<.93f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(a,direction);
            Vector3 axis = direction*(r*ratio);
            r /= Mathf.Sqrt(ratio);
            int first = points.Count;
            points.Add(center-axis);
            if (round)
            {
                // Large globules have a soft neck, not the angular profile
                // used for sub-pixel spray. Preserve the volume as they taper.
                float taper = Mathf.Min(.43f,.21f*(ratio-1));
                for (int i=1; i<=BulbRows; i++)
                {
                    float angle = Mathf.PI*i/(BulbRows+1);
                    float y = -Mathf.Cos(angle);
                    float width = r*Mathf.Sin(angle)*(1+y*taper);
                    Ring(center+axis*y,a*width,b*width,bulbRing);
                }
            }
            else if (full)
            {
                // The tail narrows on ejection and rounds out under tension.
                float taper = Mathf.Min(.32f,.15f*(ratio-1));
                float rear = r*(.71f-taper), front = r*(.71f+.39f*taper);
                Ring(center-.7071f*axis,a*rear,b*rear,largeRing);
                Ring(center+axis*(.48f*taper),a*r,b*r,largeRing);
                Ring(center+.7071f*axis,a*front,b*front,largeRing);
            }
            else
            {
                Ring(center-.5f*axis,a*(.79f*r),b*(.79f*r),smallRing);
                Ring(center+.5f*axis,a*(.91f*r),b*(.91f*r),smallRing);
            }
            points.Add(center+axis);
            if (round) Connect(first,BulbRows,BulbSides);
            else Connect(first,full ? 3 : 2,full ? LargeSides : SmallSides);
            for (int i=first; i<points.Count; i++) uv.Add(Vector2.zero);
        }

        void Ring(Vector3 center, Vector3 a, Vector3 b, Vector2[] ring)
        {
            for (int i=0; i<ring.Length; i++)
                points.Add(center+ring[i].x*a+ring[i].y*b);
        }

        void Connect(int first, int rows, int count)
        {
            int last = first+1+rows*count;
            for (int i=0; i<rows; i++)
            {
                int start = first+1+i*count;
                for (int j=0; j<count; j++)
                {
                    int a = start+j, b = start+(j+1)%count;
                    faces.Add(a); faces.Add(i+1==rows ? last : a+count); faces.Add(b);
                    faces.Add(a); faces.Add(b); faces.Add(i==0 ? first : b-count);
                }
            }
        }
    }
}
