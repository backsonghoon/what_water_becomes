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
            public Vector3 origin, velocity;
            public float age, life, radius, stretch;
        }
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

        float Range(float a, float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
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

        public void Drip(Vector3 origin, Vector3 velocity, float floorY, float radius, float delay=0)
        {
            float height = origin.y-floorY;
            if (draining || dropCount>=MaxDrops || height<=0 || radius<=0) return;
            // Bound the exponential term in Offset by its asymptote, then
            // bisect the descending crossing, even when the drop starts upward.
            float low = 0, high = (height+Mathf.Max(0,velocity.y-terminal.y)/Drag)/(-terminal.y);
            for (int i=0; i<12; i++)
            {
                float t = .5f*(low+high);
                if (height+Offset(velocity,t).y>0) low = t;
                else high = t;
            }
            var drop = new Drop {
                origin = origin, velocity = velocity, radius = radius, life = high, age = -delay, stretch = .74f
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

        // Emit at fixed distances along the actual path. Backdate each crest
        // within this frame so the two sides stay staggered even at low FPS.
        public void Wake(Vector3 ground, Vector3 velocity, float strength, float runoff, float dt, bool dashing)
        {
            const float spacing = .23f;
            float speed = velocity.magnitude;
            if (draining || strength<=0 || speed<.01f || dt<=0) return;
            var forward = velocity/speed;
            wakeDistance += speed*dt;
            while (wakeDistance>=spacing)
            {
                wakeDistance -= spacing;
                float age = wakeDistance/speed;
                var at = ground-velocity*age;
                wakeSide = -wakeSide;
                var side = Vector3.Cross(forward,Vector3.up)*wakeSide;
                var back = (side*Range(.66f,1.28f)-forward).normalized;
                var foot = at+side*.5f-forward*.13f;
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
                    var reach = back*Range(.83f,1.32f)+Vector3.up*Range(.18f,.72f);
                    Crest(foot,reach*strength,back*(.94f*strength),Range(.15f,.31f)*strength,
                          Range(.29f,.37f),8,age);
                }

                // A heavier drop rolls off the flank with some forward momentum.
                if (dropCount>=MaxDrops) continue;
                var origin = at+side*Range(1.02f,1.27f)+Vector3.up*Range(.72f,1.18f);
                var end = at+side*Range(1.39f,1.92f)+forward*(Mathf.Min(speed,5.5f)*Range(.04f,.17f));
                float flight = Range(.36f,.52f);
                drops[dropCount++] = new Drop {
                    origin = origin, velocity = Launch(end-origin,flight), radius = Range(.038f,.072f)*strength,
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
                    origin = start, velocity = Launch(travel,life), radius = Range(.035f,.083f)*runoff,
                    age = age, life = life, stretch = Range(.34f,.78f)
                };
                drops[dropCount++] = bead;
                if (bead.radius>.056f) Satellite(bead,side*Range(.6f,1.36f));
            }
        }

        // Let beads break free of the moving upper lip. They carry some
        // forward momentum but stay in world space as the body reforms.
        public void Peel(LiquidSurface surface, Transform source, Vector3 velocity, float floorY, float dt)
        {
            dashDrops += dt*240;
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
            int count = 3+Mathf.RoundToInt(6*strength);
            for (int i=0; i<count; i++)
            {
                float angle = 2.28f*((i+Range(.08f,.92f))/count-.5f);
                var outward = impulse*Mathf.Cos(angle)+side*Mathf.Sin(angle);
                // Every third tongue tears away higher up the flank.
                float h = i%3==1 ? Range(.72f,1.17f)*strength : 0;
                var reach = outward*Range(.89f,1.56f)+Vector3.up*Range(.33f,1.16f);
                Crest(ground+outward*.58f,reach*strength,outward*(1.32f*strength),
                      Range(.14f,.39f)*strength,Range(.31f,.44f),12,-Range(0,.042f),h);
            }
        }

        // At the apex the outer skin keeps travelling while the core pours
        // down. The exposed lips curl upward and separate into falling beads.
        public void Shed(Vector3 ground, float height, Vector3 velocity)
        {
            const int count = 9;
            float offset = Range(0,2*Mathf.PI);
            for (int i=0; i<count; i++)
            {
                float a = offset+(i+Range(-.27f,.27f))*2*Mathf.PI/count;
                var radial = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var reach = radial*Range(.14f,.53f)+Vector3.up*Range(.49f,1.17f);
                float life = Range(.26f,.39f);
                var drift = radial*Range(.21f,.68f)+velocity*(life*.68f);
                Crest(ground+radial*.69f,reach,drift,Range(.075f,.235f),life,8,
                      height:Mathf.Max(.1f,height+Range(-.46f,.13f)));
            }
        }

        public void Takeoff(Vector3 ground, Vector3 velocity, float age)
        {
            if (draining) return;
            float offset = Range(0,2*Mathf.PI);
            // A few curling, split lips rise from the footprint. Keep most
            // of the displaced water low and send it out along the floor.
            const int count = 17;
            for (int i=0; i<count; i++)
            {
                float angle = offset+(i+Range(-.33f,.33f))*2*Mathf.PI/count;
                var radial = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                if (i%5==0)
                {
                    float h = i==0 ? 2.18f : Range(1.26f,1.95f);
                    var reach = radial*Range(.38f,.68f)+Vector3.up*h;
                    var drift = velocity*.16f+radial*.34f;
                    Crest(ground+radial*.34f,reach,drift,Range(.16f,.24f),Range(.38f,.46f),18,
                          age,sweep:(i%2==0 ? 1 : -1)*Range(.82f,1.16f));
                }
                else
                {
                    var reach = radial*Range(.52f,1.16f)+Vector3.up*Range(.16f,.85f);
                    var drift = velocity*.04f+radial*Range(.52f,.97f);
                    Crest(ground+radial*.53f,reach,drift,Range(.09f,.27f),Range(.26f,.36f),10,age);
                }
            }
        }

        public void Impact(Vector3 floorPoint)
        {
            if (draining) return;
            // The base runs along the floor as the edge rolls up and fragments.
            // At .18 seconds the tips reach the puddle's 1.9 m rim.
            const int fans = 20;
            float offset = Range(0,2*Mathf.PI);
            for (int i=0; i<fans && sheetCount<MaxSheets; i++)
            {
                float yaw = offset + (i+Range(-.32f,.32f))*2*Mathf.PI/fans;
                var radial = new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw));
                var tangent = new Vector3(-radial.z,0,radial.x);
                var axis = (radial+Vector3.up*Range(.04f,.18f)).normalized;
                var root = floorPoint+radial*Range(.32f,.4f)+Vector3.up*.025f;
                float life = Range(.27f,.35f);
                var fan = new Sheet {
                    wide = true, impact = true, root = root, life = life,
                    along = axis, across = tangent, normal = Vector3.Cross(tangent,axis),
                    velocity = Launch(radial*Range(1.18f,1.48f),life),
                    length = Range(.70f,.97f), width = Range(.24f,.46f),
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
                    var end = floorPoint+radial*Range(1.93f,2.98f)+tangent*(edge*Range(.08f,.65f));
                    float flight = mist ? Range(.125f,.19f) : Range(.22f,.425f);
                    drops[dropCount++] = new Drop {
                        origin = origin, velocity = Launch(end-origin,flight),
                        age = -release, life = flight, stretch = Range(.45f,1.35f),
                        radius = k<4 ? Range(.034f,.057f) : Range(.014f,.032f)
                    };
                }
                // A second, taller front overturns in the gaps between low fans.
                if (i%3==1)
                {
                    var reach = radial*Range(1.05f,1.71f)+Vector3.up*Range(.79f,1.72f);
                    Crest(floorPoint+radial*.36f+tangent*.17f,reach,radial*Range(1.65f,2.26f),
                          Range(.24f,.4f),Range(.37f,.47f),19,-Range(.024f,.068f));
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
            int count = Mathf.RoundToInt(34+63*hit.energy);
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
            for (int i=0; i<8; i++)
            {
                int sign = i%2==0 ? 1 : -1;
                float lift = (i/2+Range(.12f,.86f))*.25f;
                var along = film.across*sign;
                float push = (.46f+.54f*hit.energy)*(1+.28f*sign*hit.tangent);
                var toe = hit.center+along*Range(.2f,.53f)+hit.normal*.17f;
                float height = toe.y-hit.floor;
                toe.y = hit.floor;
                var reach = along*((1.6f-.9f*lift)*push)+Vector3.up*(lift*push*1.73f)
                          + hit.normal*Range(.14f,.7f);
                var drift = along*Range(.9f,1.95f)*push+hit.normal*Range(.58f,1.1f);
                Crest(toe,reach,drift,Range(.1f,.29f)*push,Range(.32f,.53f),8,
                      -Range(.012f,.066f),height,sign*.82f);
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
            for (int i=0; i<13; i++)
            {
                float seed = i*2.39996f;
                float phase = Mathf.Repeat(.61f*i-clock*(1.24f+.12f*Mathf.Cos(seed)),1);
                float strength = Ease(0,.13f,phase)*(1-Ease(.81f,1,phase))*streamAmount;
                if (strength<.01f) continue;
                Vector3 outward = new Vector3(Mathf.Cos(seed),0,Mathf.Sin(seed));
                Vector3 side = Vector3.Cross(outward,Vector3.up);
                float length = .16f+.06f*Mathf.Sin(seed*3);
                int first = points.Count;
                for (int k=0; k<=rows+1; k++)
                {
                    float u = k/(rows+1f);
                    float h = .02f+(.96f-length)*phase+length*u;
                    float bow = Mathf.Sin(u*Mathf.PI);
                    float fold = 8*u+seed+phase*9;
                    float r = LiquidSurface.StreamRadius(h);
                    float offset = strength*bow*(.185f+.069f*Mathf.Sin(fold))-.085f*(1-bow);
                    Vector3 p = streamBase + Vector3.up*(h*streamHeight) +
                        LiquidSurface.StreamBend(h)*streamLag + outward*(r+offset) + side*(.06f*Mathf.Cos(fold));
                    if (k==0 || k==rows+1) points.Add(p);
                    else
                    {
                        float width = strength*bow*(.052f+.029f*Mathf.Cos(fold*1.8f));
                        Ring(p,outward*width*.42f,side*width,smallRing);
                    }
                }
                Connect(first,rows,smallRing.Length);
                for (int j=first; j<points.Count; j++) uv.Add(Vector2.one);
                var bead = streamBase + Vector3.up*(phase*streamHeight) +
                    LiquidSurface.StreamBend(phase)*streamLag+outward*(LiquidSurface.StreamRadius(phase)+.21f);
                Bead(bead,Vector3.down,.021f*strength,1.7f,false);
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

        void Update() => Simulate(Time.deltaTime);

        // Flight has no dependency on a mesh, a parent transform or morph
        // progress. Negative ages are delayed emissions from airborne water.
        void Simulate(float dt)
        {
            clock += dt;
            int n = 0;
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
            }
            dropCount = n;
        }

        void LateUpdate()
        {
            if (previousPhase>=1 && dropCount==0 && sheetCount==0 && filmCount==0 && streamAmount<=0)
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
            // 136 full sheets, 13 streams, two films and 2,400 small drops
            // fit in 64,648 vertices. Use remaining space on larger beads.
            int detail = (MaxVertices-points.Count-dropCount*SmallVerts)/(LargeVerts-SmallVerts);
            for (int i=0; i<dropCount; i++)
            {
                Drop d = drops[i];
                if (d.age<=0) continue;
                float r = d.radius*Ease(0,.021f,d.age)*(1-Ease(.63f,1,d.age/d.life));
                if (r<.0006f) continue;
                Vector3 v = Velocity(d.velocity,d.age);
                float speed = v.magnitude;
                float pull = d.stretch*Mathf.Exp(-10*d.age);
                float ratio = 1+pull+.045f*speed+.14f*Mathf.Sin(34*d.age+50*d.radius)*Mathf.Exp(-4*d.age);
                bool full = d.radius>.04f && detail>0;
                if (full) detail--;
                Bead(d.origin+Offset(d.velocity,d.age),speed>.01f ? v/speed : Vector3.down,r,ratio,full);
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
            float twist = s.roll*(u+.55f*t)+.46f*t*Mathf.Sin(6*u+s.seed);
            Vector3 span = s.across*Mathf.Cos(twist)+up*Mathf.Sin(twist);
            Vector3 normal = Vector3.Cross(span,axis);
            float fold = s.seed+.87f*Mathf.Sin(7*u+s.seed)+s.age*11;
            float ripple = Mathf.Sin(16*u-fold);
            float arc = u*u*(1.43f-.68f*u);
            float scale = s.length*(1-.37f*t)*shrink;
            float chop = s.wide ? .047f : .016f;
            center = s.root + Offset(s.velocity,s.age) + scale*(
                axis*(u+.52f*t*(u-.45f)) + span*(s.curl*arc+chop*u*ripple)
                + up*(s.bend*(arc-.29f*Mathf.Sin(4.5f*u))+chop*u*Mathf.Sin(21*u+fold)));
            if (s.sweep!=0)
            {
                // Bend a rising sheet sideways, then curl its tip back over
                // the rim. Lip() samples this same curve to release droplets.
                float phase = 6.8f*u-1.6f*t;
                float hook = Ease(.68f,1,u);
                Vector3 radial = Vector3.Cross(Vector3.up,s.across);
                float sweep = .26f*Mathf.Sin(phase)*Ease(0,.35f,u)+.14f*hook;
                center += scale*(s.across*(s.sweep*sweep)
                               + radial*(.19f*Mathf.Sin(3.7f*u)-.11f*hook)
                               - Vector3.up*(.19f*hook*hook));
            }
            if (s.impact) center.y = Mathf.Lerp(s.root.y,center.y,Ease(0,.68f,u));
            float growth = Mathf.Min(1,s.length*2.2f);
            float width = growth*shrink*s.width;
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
            if (s.impact || s.airborne)
            {
                s.length *= Ease(0,FanRise,s.age);
                if (s.length<.008f) return;
            }
            int first = points.Count;
            int rows = s.wide ? 19 : 11;
            Section(s,0,out var root,out _,out _);
            points.Add(root);
            for (int i=1; i<=rows; i++)
            {
                float u = i/(rows+1f);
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
            if (s.wide)
            {
                DrawFork(s,1);
                DrawFork(s,-1);
            }
            for (int i=first; i<points.Count; i++) uv.Add(Vector2.one);
        }

        void Bead(Vector3 center, Vector3 direction, float r, float ratio, bool full)
        {
            Vector3 a = Vector3.Cross(direction,Mathf.Abs(direction.y)<.93f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(a,direction);
            Vector3 axis = direction*(r*ratio);
            r /= Mathf.Sqrt(ratio);
            int first = points.Count;
            points.Add(center-axis);
            if (full)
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
            Connect(first,full ? 3 : 2,full ? LargeSides : SmallSides);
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
