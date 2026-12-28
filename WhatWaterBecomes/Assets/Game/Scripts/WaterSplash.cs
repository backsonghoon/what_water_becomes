using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WhatWaterBecomes
{
    // Age existing particles before WaterMorph emits this frame's particles.
    // Newly released particles already carry their fractional frame age.
    [DefaultExecutionOrder(-100), AddComponentMenu("")]
    internal sealed partial class WaterSplash : MonoBehaviour
    {
        const int Jets = 48, Drops = 26, LargeDrops = 6, Sides = 8;
        // Each large bead sheds one more drop. Reserve the small mesh for
        // every bead first, then spend spare 16-bit indices on bigger ones.
        const int MaxSheets = 88, MaxDrops = 2400, WideSheetRows = 19;
        internal const int DashDensity = 2;
        const int SprayFragments = 1024;
        const int SmallSides = 6, LargeSides = 12;
        const int SmallVerts = 2+2*SmallSides, LargeVerts = 2+3*LargeSides;
        const int BulbRows = 8, BulbSides = 16, BulbVerts = 2+BulbRows*BulbSides;
        const int MaxVertices = 65534;
        struct Sheet
        {
            public Vector3 root, velocity, along, across, normal;
            public Vector3 releaseOffset;
            public Plane barrier, support;
            public float length, width, bend, curl, roll, seed, spin, age, life, sweep;
            public bool wide, impact, airborne, outlet;
            public float departure, depth, grade;
            public float Rise => outlet ? .055f : FanRise;

            public float Spill(float time)
            {
                float t = Mathf.Max(0,time-departure);
                return Mathf.Min(depth,9*t*t);
            }
        }
        struct WallFilm
        {
            public WaterPlayer.Impact hit;
            public Vector3 across;
            public float age, seed, crossPhase, twist, echoDelay;
            public int lobes;
            public bool reachedFloor;

            // A rim can spread through an adjoining wall before it sheds
            // spray. On posts start outside the tangent to the curved lip.
            public Vector3 ReleaseOffset(Vector3 lip)
            {
                float clearance = .03f;
                if (hit.curvature>.01f)
                {
                    float facing = Mathf.Clamp(Vector3.Dot(hit.normal,WallNormal(hit,lip)),.33f,1);
                    clearance += (1-facing)/(facing*hit.curvature);
                }
                return lip-hit.center-hit.normal*clearance;
            }
        }
        const float FilmLife = .56f, TurnRadius = .54f;
        const int FilmSides = 128;
        readonly Vector2[] edgeRing = Circle(FilmSides);
        readonly WallFilm[] films = new WallFilm[12];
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
            public float air, mistScale;
            public float fall; // half the launch gravity for ballistic spray
            public bool settle, released, swept, skip;
            public Flight flight;
            public Plane barrier;
            public int spentMist;
            public bool HasMist => fall<=0 && radius>=.022f && velocity.sqrMagnitude>=8;
            public bool Fine => !settle && (mistScale>0 || radius<=.065f);
        }
        // Two material points leave the crest with different velocities.
        // The neck between them bows, pinches, then feeds the leading bead.
        struct Strand
        {
            public Vector3 root, baseSpeed, tipSpeed, bow, tailOffset;
            public float radius, age, life, floor, seed, cut;
            public Vector3 releaseOffset;
            public Plane barrier;
            public int pieces;
        }
        // These small drops never spawn satellites or take a landing,
        // spin or wall splash out of the shared drop budget.
        struct Fragment
        {
            public Vector3 origin, velocity;
            public Flight flight;
            public float age, life, radius;
        }
        readonly Fragment[] fragments = new Fragment[SprayFragments*DashDensity];
        int fragmentCount;
        struct Ringlet
        {
            public Vector3 point, normal;
            public Plane barrier;
            public float age, size, seed;
        }
        // Wall fans can still be separating when the next stroke starts.
        // Keep those trajectories alive even if the mesh runs out of detail.
        readonly Strand[] strands = new Strand[208];
        readonly Ringlet[] rings = new Ringlet[16];
        const int NeckRows = 13, RingSides = 24;
        int strandCount, ringCount;
        public WaterWake Wake { get; private set; }
        public LiquidSurface.Landing Landing { get; private set; }
        public WaterJet JetStream { get; private set; }
        // Keep space for a landing or a spin during prolonged spraying.
        internal float JetDetail => 1-.84f*Ease(910,2090,dropCount);
        // A reversing dash can break the jet and both arm trails at once.
        // Leave the dash its own share of the fine spray on those frames.
        bool CanSplitJet => fragmentCount<SprayFragments/3;
        float nextStream;

        struct DashRelease
        {
            public int jet;
            public float at, inward, across, draw;
            public bool heavy, snap;
            public Vector3 previous, previousTail, kick;
        }
        // Up to 19 strands and 37 beads per pass, before satellites.
        readonly DashRelease[] releases = new DashRelease[DashDensity*(19+37)];
        int pending;
        float lastDash, dashVolume = -1;
        readonly DashWave[] dashWaves = new DashWave[3];
        int dashWaveCount;
        Vector3 dashCenter, dashBack;
        float dashFloor, nextSpray, sprayAngle;
        int sprayIndex;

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
        int sheetCount, dropCount;
        float previousPhase = 1;

        FineSpray fineSpray;
        SprayMesh geometry;
        Mesh mesh;
        MeshRenderer display;
        Material sprayMaterial;
        MaterialPropertyBlock properties;
        float clock, fieldY;
        bool draining;
        WaterSpin spin;
        Vector2 spinSeeds;
        bool Sweeping => JetStream.Firing && spin.Amount>0;
        int sprayRun;
        float burstCarry, burstSlip, burstScale;

        public static WaterSplash Create(MeshRenderer emitter, Bounds field)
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
            // The face writes one bit only where it passes the scene depth
            // test. Passing beads still cross the rest of the silhouette.
            Material source = emitter.sharedMaterial;
            system.sprayMaterial = new Material(source) {
                name="Detached water", hideFlags=HideFlags.DontSave, renderQueue=source.renderQueue+2
            };
            system.sprayMaterial.SetFloat("_FaceRead",1);
            system.display.sharedMaterial = system.sprayMaterial;
            system.display.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            system.properties = new MaterialPropertyBlock();
            system.properties.SetFloat("_Spray",1);
            system.fieldY = field.max.y;
            system.fineSpray = new FineSpray(system,system.sprayMaterial,3*MaxDrops+system.fragments.Length+2*MaxRuns);
            system.sweeps.Create(system);
            system.geometry.Create(system);
            system.Wake = new WaterWake(system,system.sprayMaterial,field);
            system.Landing = new LiquidSurface.Landing(system,system.sprayMaterial);
            system.JetStream = new WaterJet(system,source);
            return system;
        }

        void OnDestroy()
        {
            foreach (var stain in coatings) stain.Clear();
            sweeps.Dispose();
            geometry.Dispose();
            fineSpray?.Dispose();
            Wake?.Dispose();
            Landing?.Dispose();
            JetStream?.Dispose();
            if (sprayMaterial) Destroy(sprayMaterial);
            if (mesh) Destroy(mesh);
        }

        public void Resume() => draining = false;

        public void StopEmitting()
        {
            CutJets();
            JetStream.Stop();
            spin = default;
            pending = 0;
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
            pending = 0;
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
        static Vector3 Offset(Vector3 v, float t, float fall=0) =>
            fall>0 ? t*(v-Vector3.up*(fall*t)) : terminal*t + (v-terminal)*((1-Mathf.Exp(-Drag*t))/Drag);
        static Vector3 Velocity(Vector3 v, float t, float fall=0) =>
            fall>0 ? v-Vector3.up*(2*fall*t) : terminal + (v-terminal)*Mathf.Exp(-Drag*t);

        // Invert Offset so each low arc lands at its own point on the floor.
        internal static Vector3 Launch(Vector3 displacement, float life)
        {
            float travel = (1-Mathf.Exp(-Drag*life))/Drag;
            return terminal + (displacement-terminal*life)/travel;
        }

        // A transverse split keeps both drops on the same vertical arc.
        void Satellite(Drop parent, Vector3 scatter)
        {
            // During a chain of dashes with the jet running, leave room
            // for primary drops from the body, the next wave and impacts.
            if (dropCount>=MaxDrops || (dashWaveCount>0 && dropCount>=MaxDrops*2/3)) return;
            float split = parent.life*Range(.16f,.37f);
            var offset = Offset(parent.velocity,split);
            drops[dropCount++] = new Drop {
                origin = parent.origin+offset, radius = .43f*parent.radius,
                velocity = Velocity(parent.velocity,split)+scatter,
                flight=new Flight(parent.flight.releaseOffset+offset),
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
                hit.normal.y>.7f && hit.collider is not CharacterController && hit.point.y<floor-.05f)
                life = TimeToFloor(origin.y-hit.point.y,velocity);
            return life;
        }

        // The large drop and its connecting tube follow the same curved
        // flight. Randomness belongs to the launch, never the render loop.
        internal void Fling(Vector3 origin, Vector3 baseSpeed, Vector3 tipSpeed, float floor,
                            float radius, float age=0, float draw=1,
                            bool fragment=false, Vector3 tailOffset=default, bool skip=false, Vector3 releaseOffset=default)
        {
            if (draining || dropCount>=MaxDrops || origin.y<=floor || radius<.02f) return;
            float life = ReturnTime(origin,tipSpeed,floor);
            if (life<=age) return;
            var bead = new Drop {
                flight=new Flight(releaseOffset),
                origin=origin, velocity=tipSpeed, age=age, life=life, radius=radius,
                stretch=Range(.74f,1.6f)*draw, settle=true, swept=Sweeping, skip=skip
            };
            Vector3 span = tipSpeed-baseSpeed;
            Vector3 across = Vector3.Cross(span,Vector3.up).normalized;
            if (strandCount<strands.Length && life>.12f)
            {
                float duration = Mathf.Min(.76f*life,Range(.14f,.255f)*Mathf.Sqrt(draw));
                bead.neck = span.normalized*duration;
                var strand = new Strand {
                    root=origin, releaseOffset=releaseOffset, baseSpeed=baseSpeed, tipSpeed=tipSpeed,
                    bow=across*Range(-.24f,.24f)+Vector3.up*Range(-.26f,.16f),
                    floor=floor, radius=radius, age=age, life=duration, seed=Range(0,6.28f)
                };
                if (fragment)
                {
                    strand.tailOffset = tailOffset;
                    strand.pieces = random.Next(2,4);
                    strand.cut = Range(.34f,.51f);
                    BreakStrand(strand);
                    // The large cap of the tube feeds the spray as it
                    // contracts. Only the smaller core continues to land.
                    bead.radius *= .64f;
                }
                strands[strandCount++] = strand;
            }
            drops[dropCount++] = bead;
            if (Range(0,1)<.78f) Satellite(bead,across*Range(-1.9f,1.9f));
        }

        // Use the same bowed centreline for drawing and for the birth
        // points of droplets, including cuts that fall between frames.
        readonly struct StrandPath
        {
            readonly Vector3 start, curl;
            readonly float wiggle, phase, floor;
            public readonly Vector3 span, side;
            public readonly float open;

            public StrandPath(in Strand s, float t)
            {
                float age = s.life*t;
                open = s.tailOffset.sqrMagnitude>0 ? 1 : Ease(0,.21f,t);
                Vector3 tail = s.tailOffset+Offset(s.baseSpeed,age);
                start = s.root+tail;
                span = Offset(s.tipSpeed,age)-tail;
                var axis = span.normalized;
                side = Vector3.Cross(axis,Mathf.Abs(axis.y)<.91f ? Vector3.up : Vector3.right).normalized;
                float length = span.magnitude;
                // On the shortest pieces a tight bend would fold the
                // rings back through one another as their ends round off.
                float bend = s.pieces>1 ? .21f : .36f;
                curl = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(s.bow,axis),bend*length)*open;
                wiggle = Mathf.Min(.042f*open,(s.pieces>1 ? .032f : .068f)*length);
                phase = s.seed-6*t;
                floor = s.floor+.016f;
            }

            public Vector3 Sample(float u, out Vector3 tangent, out float bead)
            {
                float bow = 4*u*(1-u);
                float wave = 12*u+phase;
                float crest = Mathf.Cos(wave);
                var sway = curl+side*(wiggle*Mathf.Sin(wave));
                var p = start+span*u+bow*sway;
                p.y = Mathf.Max(floor,p.y);
                tangent = (span+4*(1-2*u)*sway+side*(12*bow*wiggle*crest)).normalized;
                bead = .5f+.5f*crest;
                return p;
            }
        }

        void BreakStrand(in Strand s)
        {
            // First the narrow seams burst, then each short section sheds
            // a finer spray from its centre at a slightly different time.
            var path = new StrandPath(s,s.cut);
            float age = s.life*s.cut;
            for (int k=1; k<s.pieces; k++)
            {
                float u = (float)k/s.pieces;
                var carry = Velocity(Vector3.Lerp(s.baseSpeed,s.tipSpeed,u),age);
                var at = path.Sample(u,out _,out _);
                Scatter(at,carry,s.floor,s.age-age,random.Next(4,8),at-s.root+s.releaseOffset);
            }
            for (int k=0; k<s.pieces; k++)
            {
                float t = Range(.63f,.79f);
                float u = (k+.5f)/s.pieces;
                path = new StrandPath(s,t);
                age = s.life*t;
                var carry = Velocity(Vector3.Lerp(s.baseSpeed,s.tipSpeed,u),age);
                var at = path.Sample(u,out _,out _);
                Scatter(at,carry,s.floor,s.age-age,random.Next(3,6),at-s.root+s.releaseOffset);
            }
        }

        void Scatter(Vector3 origin, Vector3 carry, float floor, float age, int count, Vector3 releaseOffset=default)
        {
            float height = origin.y-floor;
            if (draining || height<=0) return;
            // Jitter equal bands on the sphere so even a small burst can
            // throw beads above, below and to both sides of the moving jet.
            float angle = Range(0,2*Mathf.PI);
            for (int i=0; i<count && fragmentCount<fragments.Length; i++)
            {
                float y = 1-2*(i+Range(.06f,.94f))/count;
                float r = Mathf.Sqrt(1-y*y);
                angle += 2.4f+Range(-.39f,.39f);
                var direction = new Vector3(r*Mathf.Cos(angle),y,r*Mathf.Sin(angle));
                float size = Range(0,1);
                var speed = carry*Range(.38f,.84f)+direction*(Range(3.6f,9.3f)*(1-.32f*size));
                float life = Mathf.Min(TimeToFloor(height,speed),Range(.32f,.64f));
                if (age>=life) continue;
                fragments[fragmentCount++] = new Fragment {
                    flight=new Flight(releaseOffset),
                    origin=origin, velocity=speed, age=age, life=life, radius=.019f+.041f*size*size
                };
            }
        }

        // A returning glob leaves a tiny capillary ring and a short rebound.
        // Check the actual floor so a drop beyond a step cannot ripple in air.
        void TouchDown(Drop d, RaycastHit hit=default)
        {
            if (d.age-d.life>.1f) return;
            // Sample the larger spin impacts before the floor query. They
            // share the jet's fine crests instead of forcing the wake grid
            // and an extra sheet of foam at every landing.
            if (d.swept)
            {
                if (draining || d.radius<.09f || Range(0,1)>d.radius) return;
            }
            else if (ringCount==rings.Length && d.radius<.075f) return;
            if (!hit.collider)
            {
                Vector3 at = d.origin+Offset(d.velocity,d.life,d.fall);
                if (!FirstSurface(at+Vector3.up*.13f,Vector3.down,.26f,out hit) || hit.normal.y<.7f) return;
            }
            if (d.swept)
            {
                float age = d.age-d.life;
                if (JetStream.TrySpinSplash(hit.point,d.radius,age) && d.radius>.215f && CanSplitJet)
                    SkipDrops(hit,d.velocity,age);
                return;
            }
            var velocity = Velocity(d.velocity,d.life,d.fall);
            Wake.Drop(hit,d.radius,-velocity.y);
            if (d.skip && !draining && velocity.y<-2)
                SkipDrops(hit,velocity,d.age-d.life,true);
            // Release waves at the actual, staggered touchdowns. A heavy
            // fragment pushes the water out in the direction it was moving.
            if (d.released && d.radius>.27f)
            {
                var direction = new Vector3(velocity.x,0,velocity.z).normalized;
                float force = Mathf.Clamp(d.radius*(.62f-.135f*velocity.y),.29f,.87f);
                Wake.Impulse(hit.point,force,direction);
                if (!draining && sheetCount<65)
                {
                    var crest = direction*Range(.38f,.91f)+Vector3.up*Range(.31f,.94f);
                    Crest(hit.point,crest,direction*Range(.55f,1.36f),Range(.13f,.35f),
                          Range(.22f,.38f),0,d.age-d.life,sweep:Range(-1,1));
                    if (CanSplitJet)
                    {
                        var kick = direction*Range(2.2f,4.8f)+Vector3.up*Range(1.2f,3.8f);
                        Scatter(hit.point+.087f*hit.normal,kick,hit.point.y,d.age-d.life,random.Next(7,15));
                    }
                }
            }
            if (ringCount==rings.Length) return;
            var ring = new Ringlet {
                point=hit.point+Vector3.up*.012f, normal=hit.normal, age=d.age-d.life,
                size=Mathf.Clamp(d.radius*Range(2.3f,3.8f),.11f,.48f), seed=Range(0,6.28f)
            };
            // Keep a floor ripple at the foot of the wall on this side.
            for (int j=0; j<FilmSides; j+=FilmSides/8)
            {
                var v = edgeRing[j];
                var along = Vector3.ProjectOnPlane(new Vector3(v.x,0,v.y),ring.normal).normalized;
                if (!FirstSurface(ring.point,along,ring.size*1.21f,out var edge) || Mathf.Abs(edge.normal.y)>=.7f) continue;
                ring.barrier = new Plane(edge.normal,edge.point+.004f*edge.normal);
                break;
            }
            rings[ringCount++] = ring;
        }

        // A few low skips at the centre of a strong ripple. These use the
        // existing fine spray buffer and cannot spawn more floor ripples.
        void SkipDrops(RaycastHit hit, Vector3 incoming, float age, bool wall=false)
        {
            // Fragments from a fast wall rebound keep some lateral momentum.
            var drift = new Vector3(incoming.x,0,incoming.z)*(wall ? Range(.036f,.082f) : .006f);
            int count = random.Next(3,6);
            float a = Range(0,2*Mathf.PI);
            for (int i=0; i<count && fragmentCount<fragments.Length; i++,a+=2.4f)
            {
                float life = Range(.17f,.36f);
                var offset = drift+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*Range(.18f,.71f);
                fragments[fragmentCount++] = new Fragment {
                    origin=hit.point+.054f*hit.normal, age=age, life=life,
                    velocity=Launch(Vector3.ProjectOnPlane(offset,hit.normal),life), radius=Range(.038f,.09f)
                };
            }
        }

        internal void Drip(Vector3 origin, Vector3 velocity, float floorY, float radius, float delay=0, float draw=1, Vector3 releaseOffset=default)
        {
            float height = origin.y-floorY;
            if (draining || dropCount>=MaxDrops || height<=0 || radius<=0) return;
            bool settle = radius>.075f;
            float life = settle ? ReturnTime(origin,velocity,floorY) : TimeToFloor(height,velocity);
            var drop = new Drop {
                flight=new Flight(releaseOffset),
                origin = origin, velocity = velocity, radius = radius, life = life, age = -delay,
                stretch = Range(.54f,1.38f)*draw, settle = settle, swept=Sweeping
            };
            drops[dropCount++] = drop;
            float angle = Range(0,2*Mathf.PI);
            Satellite(drop,new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*Range(.48f,.86f));
        }

        // Trace out from the landing on the collision profile. A tread or
        // a seam between two meshes should not release water into free fall.
        internal readonly struct Bank
        {
            readonly WaterTerrain terrain;
            public readonly Vector3 center;
            public readonly float depth;

            public Bank(Vector3 center, Collider support, WaterTerrain terrain)
            {
                this.center = center;
                this.terrain = terrain;
                depth = support && center.y>terrain.floor+WaterTerrain.LevelTolerance ? center.y-terrain.floor : 0;
            }

            public const int Samples = 36;
            public float Reach(Vector3 direction, out float grade, float[] profile=null, int index=0)
            {
                grade = 0;
                if (depth==0) return float.PositiveInfinity;
                float y = center.y;
                float end = float.PositiveInfinity;
                bool stopped = false;
                for (int i=1;i<Samples;i++)
                {
                    float r = i*WaterTerrain.Cell;
                    if (!stopped)
                    {
                        float sample = terrain.Height(center+direction*r);
                        if (Mathf.Abs(sample-y)>WaterTerrain.Riser)
                        {
                            if (sample<y) end = r-.5f*WaterTerrain.Cell;
                            stopped = true;
                        }
                        else y = sample;
                        if (i<=15) grade = Mathf.Clamp((y-center.y)/r,-.6f,.6f);
                    }
                    if (profile!=null) profile[index+i] = y-center.y;
                }
                return end;
            }
        }

        static void ReleaseEdge(ref Sheet fan, Bank bank)
        {
            if (bank.depth==0) return;
            var speed = Vector3.ProjectOnPlane(fan.velocity,Vector3.up);
            var direction = speed.normalized;
            float offset = Vector3.Dot(fan.root-bank.center,direction);
            float span = bank.Reach(direction,out fan.grade)-offset;
            fan.root.y += fan.grade*offset;
            float travel = Mathf.Max(0,span)/Mathf.Max(.01f,speed.magnitude);
            if (travel*Drag>=1) return;
            fan.departure = -Mathf.Log(1-travel*Drag)/Drag;
            fan.depth = bank.depth;
        }

        // Sample the same growing sheet we render, including its scalloped lip.
        static Vector3 Lip(Sheet fan, float age, float u, float edge)
        {
            fan.age = age;
            fan.length *= Ease(0,fan.Rise,age);
            Section(fan,u,out var center,out var side,out var depth);
            var origin = Edge(fan,u,edge,center,side,depth);
            if (fan.impact) origin.y = Mathf.Max(fan.root.y-fan.Spill(age),origin.y);
            return origin;
        }

        // The root either slides over the floor or falls from an airborne
        // starting height. Droplets leave the moving edge at different times.
        void Crest(Vector3 ground, Vector3 reach, Vector3 drift, float width, float life,
                   int beads, float age=0, float height=0, float sweep=0, Bank bank=default,
                   Vector3 releaseOffset=default, Plane support=default)
        {
            if (sheetCount>=MaxSheets) return;
            var across = Vector3.Cross(reach,Vector3.up).normalized;
            var along = reach.normalized;
            var fan = new Sheet {
                wide = width>.14f, impact = height==0, airborne = height>0,
                root = ground+Vector3.up*(height+.025f), releaseOffset = releaseOffset, support = support,
                length = reach.magnitude, width = width, age = age, life = life, sweep = sweep,
                along = along, across = across, normal = Vector3.Cross(across,along),
                velocity = Launch(drift-Vector3.up*height,life),
                bend = Range(.04f,.25f), curl = Range(-.33f,.33f),
                roll = Range(-.64f,.64f), spin = Range(.48f,1.78f), seed = Range(0,2*Mathf.PI)
            };
            ReleaseEdge(ref fan,bank);
            sheets[sheetCount++] = fan;
            reach.y = 0;
            for (int i=0; i<beads && dropCount<MaxDrops; i++)
            {
                float edge = i%2==0 ? 1 : -1;
                float release = Range(.052f,.44f*life);
                var origin = Lip(fan,release,Range(.58f,1),edge);
                var end = ground+drift+reach*Range(.81f,1.78f)+across*(edge*Range(.1f,2.2f)*width);
                if (fan.departure<life) end.y -= fan.depth;
                float flight = fan.airborne ? life-release+Range(.02f,.16f) :
                               Mathf.Sqrt(Mathf.Max(0,origin.y-end.y)/9)+Range(.07f,.22f);
                bool large = i%4==0;
                float radius = large ? Range(.044f,.078f) : Range(.014f,.038f);
                var drop = new Drop {
                    flight=new Flight(origin-fan.root+fan.releaseOffset),
                    origin = origin, velocity = Launch(end-origin,flight), radius = Mathf.Min(radius,.5f*width),
                    age = age-release, life = flight, stretch = Range(.78f,2.13f)
                };
                drops[dropCount++] = drop;
                if (large) Satellite(drop,across*(edge*Range(.64f,1.62f)));
            }
        }

        internal void WakeBead(Vector3 point, Vector3 kick, float floor, float radius, Vector3 releaseOffset)
        {
            if (dropCount>=MaxDrops || draining) return;
            // Only larger flecks have the energy to leave a visible ripple.
            bool settle = radius>.044f;
            drops[dropCount++] = new Drop {
                flight=new Flight(releaseOffset),
                origin=point, velocity=kick, radius=radius, stretch=Range(.21f,.81f), settle=settle,
                life=settle ? ReturnTime(point,kick,floor) : TimeToFloor(point.y-floor,kick)
            };
        }

        // Sample both hands between frames. The pose is needed only at
        // release, even when a slow frame spans the end of the last turn.
        public void Spin(in WaterSpin next, WaterPlayer player, float dt)
        {
            var previous = spin;
            spin = next;
            if (!player || draining || next.End==0) return;
            if (!previous.Turning || next.Age<previous.Age)
            {
                if (next.Turning) spinSeeds = new Vector2(Range(0,2*Mathf.PI),Range(0,2*Mathf.PI));
                return;
            }
            const int rate = 137;
            int first = Mathf.FloorToInt(Mathf.Max(previous.Age,WaterSpin.SpreadTime)*rate)+1;
            int last = Mathf.FloorToInt(Mathf.Min(next.Age,next.End)*rate);
            if (first>last) return;
            float floor = player.FloorY;
            float turn = Vector3.SignedAngle(previous.right,next.right,Vector3.up);
            var drift = .43f*Vector3.ClampMagnitude(player.Velocity+Vector3.up*player.VerticalSpeed,12);
            for (int i=first; i<=last; i++)
            {
                float at = i/(float)rate;
                float age = next.Age-at;
                float u = age/dt;
                var axis = Quaternion.AngleAxis(-turn*u,Vector3.up)*next.right;
                var center = Vector3.Lerp(next.center,previous.center,u);
                for (int side=-1; side<=1; side+=2)
                {
                    var tip = WaterSpin.Tip(center,axis,side,at);
                    var arm = Vector3.ProjectOnPlane(tip-center,Vector3.up);
                    float seed = side<0 ? spinSeeds.x : spinSeeds.y;
                    float surge = .5f+.5f*Mathf.Sin(WaterSpin.AngularSpeed*at+seed);
                    CastSpin(tip,arm,drift,floor,age,surge);
                }
            }
        }

        void CastSpin(Vector3 tip, Vector3 arm, Vector3 drift, float floor, float age, float surge)
        {
            if (tip.y<=floor || dropCount>=MaxDrops) return;
            // Leave headroom for a landing or a simultaneous wall impact.
            float detail = 1-Ease(640,1540,dropCount);
            float power = Range(.79f,1.12f)+.18f*surge;
            // Shed along the hand's tangent (omega x r), with a little
            // outward slip. Scale the rim speed to keep the arc in view.
            var tangent = Vector3.Cross(Vector3.up,arm);
            var launch = (tangent+arm*Range(.025f,.18f))*(.26f*WaterSpin.AngularSpeed*power);
            float lift = Range(-1.4f,4.5f)+3.6f*Ease(.78f,1,surge);
            var speed = drift+launch+Vector3.up*lift;
            if (Range(0,1)<(.18f+.22f*surge)*detail && strandCount<strands.Length-8)
            {
                // Both ends fly free. The slower tail stretches into a neck
                // which pinches off behind the leading drop.
                var stem = drift+launch*Range(.39f,.61f)+Vector3.up*(.48f*lift);
                float radius = Range(.11f,.19f)*power;
                Fling(tip,stem,speed,floor,radius,age,Range(.94f,1.56f),releaseOffset:arm);
                if (Range(0,1)<.36f)
                    Fling(tip,stem,drift+.83f*launch+arm*Range(.7f,2.1f)+Vector3.up*(lift+1.3f),
                          floor,.58f*radius,age,releaseOffset:arm);
            }
            else Drip(tip,speed,floor,Range(.036f,.098f),-age,Range(.74f,1.84f),arm);

            if (Range(0,1)<(.63f+.31f*surge)*detail)
            {
                var mist = drift+launch*Range(1.04f,1.33f)+arm*Range(-.9f,1.4f);
                mist.y += Range(-2.7f,6.8f);
                Drip(tip,mist,floor,Range(.017f,.046f),-age,1.35f,arm);
            }
            if (sheetCount>=48 || Range(0,1)>(.048f+.14f*surge)*detail) return;
            // Crest takes a displacement. Let the lip stretch ahead of a
            // slower root and shed droplets along the same flight line.
            float height = Mathf.Min(1.85f,tip.y-floor);
            float life = Range(.37f,.57f);
            var reach = launch*Range(.085f,.16f)+Vector3.up*Range(-.46f,1.65f);
            var travel = Offset(drift+launch*Range(.47f,.67f),life);
            travel.y = 0;
            Crest(tip-Vector3.up*height,reach,travel,Range(.16f,.37f)*power,
                  life,random.Next(5,10),age,height,Range(-.34f,.34f),releaseOffset:arm);
        }

        // Set the water budget and the breakup pattern once per stroke.
        // A new stroke replaces only the pending releases, never live spray.
        public void BeginDash(LiquidSurface surface, Vector3 center, Vector3 forward, float floor, float dt)
        {
            // Skip the neighbourhood of the previous volume on held Shift.
            dashVolume = dashVolume<0 ? Range(0,1) : Mathf.Repeat(dashVolume+Range(.23f,.77f),1);
            int jetCount = surface.BeginDash(random,dashVolume);
            float power = Range(.82f,1.24f), pitch = Range(0,1.48f);
            float stretch = Range(.56f,1.43f), burst = Range(.17f,.81f);
            int heavy = DashDensity*(random.Next(6,11)+Mathf.RoundToInt(9*dashVolume));
            int fine = DashDensity*(random.Next(13,24)+Mathf.RoundToInt(14*dashVolume));
            pending = heavy+fine;
            lastDash = 0;
            for (int i=0; i<pending; i++)
            {
                bool strand = i<heavy;
                float t = ((strand ? i : i-heavy)+Range(.04f,.96f))/(strand ? heavy : fine);
                // Let a cluster break away together among the steady releases.
                if (Range(0,1)<.43f) t = Mathf.Lerp(t,burst,.69f);
                // Heavier strands fan out low. The finer spray can clear
                // them even on a stroke with a shallow launch angle.
                float angle = Mathf.Lerp(Range(-.18f,1.56f),pitch,.28f);
                float speed = power*Range(4.2f,10.6f);
                if (strand)
                {
                    angle *= .86f;
                    speed *= .91f;
                }
                // Each patch sheds its last, heavier tip at the instant
                // of recoil. Earlier beads must leave while it still exists.
                bool snap = i<jetCount;
                int jet = snap ? i : random.Next(jetCount);
                float cut = surface.DashSnap(jet);
                releases[i] = new DashRelease {
                    jet = jet, heavy = strand, snap = snap,
                    at = snap ? cut : Mathf.Lerp(.20f,cut,t), draw = stretch*Range(.53f,1.46f),
                    inward = snap ? 0 : Range(-.14f,.19f+.46f*Ease(.42f,1,t)),
                    across = snap ? Range(-.14f,.14f) : Range(-.43f,.43f),
                    kick = new Vector3(speed*Mathf.Cos(angle),speed*Mathf.Sin(angle),-Range(.6f,6.3f))
                };
            }
            dashCenter = center;
            dashBack = -forward;
            dashFloor = floor;
            nextSpray = 0;
            sprayIndex = 0;
            sprayAngle = Range(0,2*Mathf.PI);
            if (dashWaveCount==dashWaves.Length)
            {
                dashWaveCount--;
                System.Array.Copy(dashWaves,1,dashWaves,0,dashWaveCount);
            }
            var wave = new DashWave(center,forward,floor,sprayAngle,dt);
            dashWaves[dashWaveCount++] = wave;
            wave.Break(this,edgeRing);
        }

        // The moving shoulders keep shedding water after the big jets
        // separate. Distribute releases through each frame, including the
        // first and last steps, then fan sideways as the water rebounds.
        public void DashSpray(Vector3 center, float floor, float dt, float recovery)
        {
            if (recovery>=0) pending = 0;
            var side = Vector3.Cross(dashBack,Vector3.up);
            float end = dt-Mathf.Max(0,recovery-WaterPlayer.DashSettleTime);
            while (nextSpray<end)
            {
                float age = dt-nextSpray;
                float t = nextSpray/dt;
                float exit = recovery-age;
                float brake = Ease(-.054f,.04f,exit);
                float burst = LiquidSurface.Pulse(-.055f,.012f,.115f,exit);
                float fade = 1-Ease(.098f,WaterPlayer.DashSettleTime,exit);
                var source = Vector3.Lerp(dashCenter,center,t);
                float ground = Mathf.Lerp(dashFloor,floor,t);
                sprayAngle += Range(2.16f,2.65f);
                var dir = new Vector2(Mathf.Cos(sprayAngle),Mathf.Sin(sprayAngle));
                var radial = side*dir.x+Vector3.up*(.76f*dir.y+.24f);
                var origin = source+radial*Range(.61f,.85f)+dashBack*Range(.19f,.56f);
                var kick = radial*(Range(4.6f,10.3f)*(.53f+.47f*fade+.22f*burst))
                         + dashBack*Range(5,13)*(1-1.22f*brake)+Vector3.up*Range(.45f,3.4f);
                // Sample the latest launch pulse until the body stops.
                if (exit<0 && sprayIndex%6==2 && dashWaveCount>0)
                    dashWaves[dashWaveCount-1].Pull(this,dir,sprayAngle,source,age);
                bool launch = sprayIndex<9*DashDensity;
                if (sprayIndex++%(launch ? 2 : 4)==0 && fade>.43f)
                {
                    var stem = kick*.21f-dashBack*(launch ? 13 : 4*(1-brake));
                    Fling(origin,stem,kick,ground,Range(.084f,.14f)*fade,age,launch ? .62f : .86f,releaseOffset:origin-source);
                    if (burst>.42f) Scatter(origin,kick,ground,age,6,origin-source);
                }
                else Drip(origin,kick,ground,Range(.044f,.089f)*fade,-age,2-.97f*brake,origin-source);
                float interval = Mathf.Lerp(.004f,.018f,1-fade)+.003f*brake-.0037f*burst;
                nextSpray += exit<0 ? interval/DashDensity : interval;
            }
            nextSpray -= end;
            dashCenter = center;
            dashFloor = floor;
        }

        // Follow the very same material point until it tears free. A slow
        // frame can cross several release times, each with its own age.
        public void Peel(LiquidSurface surface, in Matrix4x4 world, Vector3 velocity, float floorY,
                         float dt, float phase)
        {
            if (dt<=0 || pending==0) return;
            // Locate a cut at full speed, but let the strand carry only
            // half that momentum so it pulls away from the passing body.
            var carried = .5f*velocity;
            for (int i=pending-1; i>=0; i--)
            {
                ref var e = ref releases[i];
                var lip = surface.DashLip(e.jet,e.inward,e.across);
                var point = world.MultiplyPoint3x4(lip);
                var tail = e.snap ? world.MultiplyVector(surface.DashLip(e.jet,.58f,e.across)-lip) : default;
                if (phase<e.at)
                {
                    e.previous = point;
                    e.previousTail = tail;
                    continue;
                }
                float fraction = Mathf.InverseLerp(lastDash,phase,e.at);
                float age = (1-fraction)*dt;
                var origin = lastDash>0 ? Vector3.Lerp(e.previous,point,fraction) : point-velocity*age;
                var releaseOffset = origin-world.MultiplyPoint3x4(Vector3.zero)+velocity*age;
                float size = .87f+.31f*dashVolume;
                var kick = e.kick;
                kick.x *= Mathf.Sign(lip.x);
                var scatter = world.MultiplyVector(kick);
                if (e.heavy)
                {
                    float retract = Ease(.51f,.70f,e.at);
                    var tip = .084f*carried+scatter;
                    var stem = carried*(Range(.49f,.83f)+.28f*retract)+Vector3.up*Range(-.24f,2.42f);
                    // The snapped tip starts with a length of its own.
                    // Carry its two ends closer together in flight.
                    if (e.snap)
                    {
                        tail = Vector3.ClampMagnitude(Vector3.Lerp(e.previousTail,tail,fraction),.68f);
                        Scatter(origin+tail,Vector3.Lerp(tip,stem,.27f),floorY,age,DashDensity*random.Next(9,16),releaseOffset+tail);
                    }
                    Fling(origin,Vector3.Lerp(tip,stem,e.snap ? .31f : .5f),tip,
                          floorY,Range(.078f,.17f)*size*(1-.21f*retract),age,e.draw,
                          fragment:true,tailOffset:tail,releaseOffset:releaseOffset);
                }
                else Drip(origin,scatter+Range(.03f,.27f)*carried,
                          floorY,Range(.024f,.073f)*size,-age,e.draw,releaseOffset);
                releases[i] = releases[--pending];
            }
            lastDash = phase;
        }

        // A handful of beads carry the last upward impulse beyond the apex.
        // Start their necks inside the actual bulge, not at a nominal radius.
        // A piece of the rising mitten pulls into a neck, then breaks
        // into beads. The tail leaves with the hand, the cap outruns it.
        public void Flick(Vector3 tip, Vector3 outward, WaterPlayer player, float age)
        {
            float floor = player.FloorY;
            if (draining || tip.y<=floor) return;
            var across = Vector3.Cross(outward,Vector3.up);
            var drift = Vector3.ClampMagnitude(player.Velocity,7)*Range(.54f,.93f);
            float rise = Mathf.Max(0,player.VerticalSpeed);
            var stem = drift+Vector3.up*(rise+Range(.24f,1.15f));
            var flick = outward*Range(1.12f,3.42f)+across*Range(-1.85f,1.85f);
            var speed = drift+flick+Vector3.up*(.94f*rise+Range(4.9f,7.35f));
            var releaseOffset = tip-player.transform.position-Vector3.up;
            Fling(tip,stem,speed,floor,Range(.115f,.178f),age,Range(.8f,1.25f),fragment:true,releaseOffset:releaseOffset);
            int count = random.Next(3,8);
            for (int i=0; i<count; i++)
            {
                var spray = drift+flick*Range(.35f,1.48f)+across*Range(-2.38f,2.38f);
                spray += Vector3.up*(.84f*rise+Range(2.35f,7.85f));
                Drip(tip,spray,floor,Range(.026f,.087f),-age,Range(.76f,1.8f),releaseOffset);
            }
        }

        public void Shed(LiquidSurface surface, Transform source, float plant, Vector3 velocity, float floor)
        {
            int count = random.Next(5,11);
            float offset = Range(0,RingSize);
            Vector3 carried = Vector3.ClampMagnitude(velocity,5);
            for (int i=0; i<count; i++)
            {
                int side = (int)(offset+(i+Range(-.24f,.24f))*RingSize/count+RingSize)%RingSize;
                var p = surface.DropPoint(Range(.42f,.82f),side);
                var radial = source.TransformDirection(new Vector3(p.x,0,p.z).normalized);
                var root = source.TransformPoint(p)-Vector3.up*plant;
                var tangent = Vector3.Cross(radial,Vector3.up);
                var v = carried*Range(.42f,1)+radial*Range(.87f,3.14f)
                      + tangent*Range(-1.36f,1.36f)+Vector3.up*Range(1.2f,4.95f);
                Fling(root,carried+Vector3.down*Range(0,.9f),v,floor,Range(.053f,.139f),
                      draw:Range(.68f,1.37f),fragment:random.Next(4)==0,releaseOffset:root-source.position);
            }
        }

        public void Takeoff(Vector3 ground, Collider support, Vector3 velocity, Vector3 facing, float age)
        {
            if (draining) return;
            var bank = new Bank(ground,support,Wake.Terrain);
            float offset = Range(0,2*Mathf.PI);
            // A few curling, split lips rise from the footprint. Keep most
            // of the displaced water low and send it out along the floor.
            nextStream = 0;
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
                    // Leave the front open while the toes pull free. The
                    // higher cords frame the lifting arms on either side.
                    float lift = 1-.74f*Ease(.19f,.9f,Vector3.Dot(radial,facing));
                    float h = Range(1.52f,2.57f)*lift;
                    var reach = radial*Range(.38f,.68f)+Vector3.up*h;
                    var drift = carried*Range(.12f,.23f)+radial*Range(.24f,.64f);
                    Crest(ground+radial*.34f,reach,drift,Range(.16f,.24f),Range(.38f,.46f),18,
                          age,sweep:(random.Next(2)==0 ? 1 : -1)*Range(.56f,1.11f),bank:bank,releaseOffset:radial*.34f);
                    // A rising cord connects the launch pool to the drop.
                    Vector3 v = carried*Range(.53f,1.04f)+radial*Range(.74f,2.37f);
                    Fling(ground+radial*.55f+Vector3.up*.12f,v*.25f+Vector3.up*(2.6f*lift),
                          v+Vector3.up*(Range(7.15f,10.1f)*Mathf.Sqrt(lift)),ground.y,Range(.10f,.19f),age,
                          releaseOffset:radial*.55f);
                }
                else
                {
                    var reach = radial*Range(.52f,1.16f)+Vector3.up*Range(.16f,.85f);
                    var drift = carried*.04f+radial*Range(.52f,.97f);
                    Crest(ground+radial*.53f,reach,drift,Range(.09f,.27f),Range(.26f,.36f),10,age,
                          bank:bank,releaseOffset:radial*.53f);
                }
            }
        }

        public void Impact(Vector3 floorPoint, Collider support, Vector3 carried, Vector3 facing, WaterBounce bounce,
                           float elapsed, float clock)
        {
            if (draining) return;
            float scale = bounce.SprayScale;
            var bank = new Bank(floorPoint,support,Wake.Terrain);
            Landing.Begin(bank,carried,facing,bounce,Range(0,2*Mathf.PI),elapsed,clock);
            // Release beads from the rising tips, slightly before maximum
            // spread. Their launch sites and velocities are now world values.
            for (int j=0; j<RingSize; j++)
            {
                if (!Landing.Peak(j)) continue;
                float release = Range(.065f,.104f)/bounce.Tempo;
                var root = Landing.Release(j,release);
                var radial = Vector3.ProjectOnPlane(root-floorPoint,Vector3.up).normalized;
                var tangent = Vector3.Cross(radial,Vector3.up);
                float lift = Mathf.Clamp01((root.y-floorPoint.y)*1.48f);
                var push = carried*.16f + radial*(scale*Range(1.82f,3.68f));
                var v = push + Vector3.up*(lift*Range(2.3f,5.22f)*scale) + tangent*Range(-.7f,.7f);
                float floor = root.y>floorPoint.y ? floorPoint.y : fieldY;
                var releaseOffset = root-floorPoint-Vector3.up*.05f;
                Fling(root,push*.57f+Vector3.up*lift,v,floor,Range(.075f,.143f)*scale,elapsed-release,releaseOffset:releaseOffset);
                Drip(root,v*.82f+tangent*Range(-1.5f,1.5f),floor,.041f*scale,release-elapsed,releaseOffset:releaseOffset);
            }
            // Spread the weight into a different set of lobes on each
            // impact. The leading lip carries more water than the lee side.
            float bias = Mathf.Clamp01(carried.magnitude/5);
            Vector3 direction = carried.normalized;
            int fans = random.Next(14,22);
            int lobes = random.Next(2,6);
            float offset = Range(0,2*Mathf.PI);
            float crest = Range(0,2*Mathf.PI);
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
                    wide = true, impact = true, root = root, life = life, age = elapsed,
                    releaseOffset = root-floorPoint-Vector3.up*.05f,
                    along = axis, across = tangent, normal = Vector3.Cross(tangent,axis),
                    velocity = Launch(radial*((Range(1.22f,1.67f)+.24f*front)*power)+drift,life),
                    length = Range(.81f,1.18f)*power, width = Range(.29f,.54f)*scale,
                    bend = Range(.05f,.22f), curl = Range(-.22f,.22f),
                    roll = Range(-.2f,.2f), spin = Range(-.95f,-.36f), seed = Range(0,2*Mathf.PI)
                };
                ReleaseEdge(ref fan,bank);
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
                    if (fan.departure<life && fan.depth>0)
                    {
                        end.y -= fan.depth;
                        flight += .11f*Mathf.Sqrt(fan.depth);
                    }
                    drops[dropCount++] = new Drop {
                        flight=new Flight(origin-floorPoint-Vector3.up*.05f),
                        origin = origin, velocity = Launch(end-origin,flight),
                        age = elapsed-release, life = flight, stretch = Range(.45f,1.35f),
                        radius = scale*(k<4 ? Range(.049f,.087f) : Range(.016f,.041f))
                    };
                }
                // A second, taller front overturns in the gaps between low fans.
                if (Range(0,1)<.12f+.46f*gust)
                {
                    var reach = radial*(Range(.85f,1.47f)+.33f*front)+Vector3.up*(lift*Range(.86f,1.68f));
                    var shoulder = radial*.36f+tangent*.17f;
                    Crest(floorPoint+shoulder,reach*power,radial*(Range(1.18f,1.91f)*power)+drift,
                          Range(.18f,.42f)*scale,Range(.35f,.49f)-.11f*front,14,elapsed-Range(.023f,.083f),
                          sweep:Range(-.9f,.9f),bank:bank,releaseOffset:shoulder);
                }
                if (Range(0,1)<.33f+.42f*gust)
                {
                    var v = radial*Range(3.6f,6.68f)+tangent*Range(-1.37f,1.37f);
                    v.y = lift*Range(3.1f,6.04f);
                    Fling(root,radial*(2.1f*power)+Vector3.up*1.3f,
                          v*power+carried*.18f,floorPoint.y,Range(.092f,.166f)*scale,elapsed-Range(.024f,.112f),
                          releaseOffset:fan.releaseOffset);
                }
            }
        }

        // A radially spreading sheet in the actual plane of impact. The rolled
        // edge breaks away into the room, while the inner film drains down.

        static Vector2 Fold(in WallFilm film, float age, int j)
        {
            float angle = 2*Mathf.PI*j/FilmSides;
            float phase = film.seed+age*film.twist;
            float roll = Mathf.Sin(film.lobes*angle+phase)+.61f*Mathf.Cos(7*angle+film.crossPhase-phase);
            float fold = Mathf.Sin(11*angle+.8f*roll-phase)+.48f*Mathf.Sin(18*angle+film.crossPhase+phase);
            return new Vector2(roll,fold);
        }

        readonly struct WallBand
        {
            readonly float curl, reach, push, rise, fall, lift, width, fade;

            public WallBand(in WallFilm film, float age, float r, float depth)
            {
                float spread = 1-Mathf.Pow(1-Mathf.Clamp01(age/.18f),3);
                fade = 1-Ease(.15f,FilmLife,age);
                curl = Ease(.57f,1,r)*spread;
                float radius = (.32f+spread*(2.25f+1.42f*film.hit.travel))*fade;
                reach = radius*r;
                push = film.hit.tangent*radius*(.32f+.44f*r)*spread;
                rise = .21f*spread;
                fall = 7.2f*age*age;
                lift = .072f+.38f*(1-r*r)*(1-spread);
                width = depth*(.052f+.17f*(1-r*r)+.062f*curl);
            }

            public Vector3 Point(in WallFilm film, Vector2 dir, Vector2 wave)
            {
                float radius = reach*(1+.074f*wave.x+curl*(.098f*wave.y+.073f*wave.x));
                // The two shoulders climb and tip outwards. The thin necks
                // between them collapse first, leaving curling lips and rivulets.
                float x = dir.x*radius*(1.07f-.11f*dir.y)+push;
                float shoulder = dir.x*dir.x*curl;
                float y = dir.y*radius*(.92f+.10f*dir.y)+.48f*shoulder+rise-fall;
                float height = lift+curl*(.18f+.095f*wave.x+.093f*wave.y);
                return OnWall(film,x,y,.025f+Mathf.Max(0,height+width)*fade);
            }
        }

        Vector3 WallLip(in WallFilm film, float age, int j, float depth) =>
            new WallBand(film,age,1,depth).Point(film,edgeRing[j],Fold(film,age,j));

        // Unroll the bottom of the impact onto the floor around a quarter
        // turn. The film, its pressure fronts and their launch points share
        // this coordinate system, including the bend around a round post.
        static Vector3 OnWall(in WallFilm film, float x, float y, float z)
        {
            var hit = film.hit;
            const float turn = TurnRadius;
            float corner = hit.floor+.027f+turn-hit.center.y;
            if (y<corner)
            {
                float arc = Mathf.Min((corner-y)/turn,.5f*Mathf.PI);
                float spill = Mathf.Max(0,corner-y-turn*arc);
                float radius = turn-Mathf.Min(z,turn-.015f);
                y = corner-radius*Mathf.Sin(arc);
                z = turn-radius*Mathf.Cos(arc)+spill;
            }
            if (hit.curvature>.01f)
            {
                float arc = Mathf.Clamp(x*hit.curvature,-1.22f,1.22f);
                float bend = 1/hit.curvature;
                float loose = x-arc*bend;
                x = Mathf.Sin(arc)*(bend+z)+loose*Mathf.Cos(arc);
                z = Mathf.Cos(arc)*(bend+z)-bend-loose*Mathf.Sin(arc);
            }
            return hit.center + film.across*x + Vector3.up*y + hit.normal*z;
        }

        // Each struck face keeps its own world-space rivulets, even while
        // another wall is being hit. Reuse the buffers after the face dries.
        sealed class Coating
        {
            const int Slots = 6;
            static readonly int WetPoint = Shader.PropertyToID("_WetPoint");
            static readonly int WetNormal = Shader.PropertyToID("_WetNormal");
            static readonly int WetCount = Shader.PropertyToID("_WetCount");
            readonly Vector4[] points = new Vector4[Slots], normals = new Vector4[Slots];
            readonly MaterialPropertyBlock dry = new MaterialPropertyBlock();
            readonly MaterialPropertyBlock wet = new MaterialPropertyBlock();
            public Renderer Target { get; private set; }
            int count;

            public void Add(Renderer wall, WaterPlayer.Impact hit)
            {
                if (!Target)
                {
                    Target = wall;
                    wall.GetPropertyBlock(dry);
                    wall.GetPropertyBlock(wet);
                    count = 0;
                }
                if (count==Slots)
                {
                    System.Array.Copy(points,1,points,0,Slots-1);
                    System.Array.Copy(normals,1,normals,0,Slots-1);
                    count--;
                }
                var p = hit.center;
                points[count] = new Vector4(p.x,p.y,p.z,.001f);
                normals[count++] = new Vector4(hit.normal.x,hit.normal.z,hit.travel,hit.tangent);
                Advance(0);
            }

            public void Advance(float dt)
            {
                if (!Target) return;
                int live = 0;
                for (int i=0; i<count; i++)
                {
                    var p = points[i];
                    p.w += dt;
                    if (p.w>=1.65f) continue;
                    points[live] = p;
                    normals[live++] = normals[i];
                }
                count = live;
                if (count==0)
                {
                    Clear();
                    return;
                }
                wet.SetFloat(WetCount,count);
                wet.SetVectorArray(WetPoint,points);
                wet.SetVectorArray(WetNormal,normals);
                Target.SetPropertyBlock(wet);
            }

            public void Clear()
            {
                if (Target) Target.SetPropertyBlock(dry.isEmpty ? null : dry);
                Target = null;
            }
        }

        readonly List<Coating> coatings = new List<Coating>();
        bool drying;

        void Wet(Renderer wall, WaterPlayer.Impact hit)
        {
            if (!wall) return;
            Coating layer = null;
            foreach (var c in coatings)
            {
                if (c.Target==wall) { layer = c; break; }
                if (!c.Target) layer = c;
            }
            if (layer==null)
            {
                layer = new Coating();
                coatings.Add(layer);
            }
            layer.Add(wall,hit);
            drying = true;
        }

        // Short, pressure-driven sheets peel off the rim. Their frayed
        // edges seed fast spray in world space, even during a sharp turn.
        internal void OutletFan(Vector3 mouth, Vector3 axis, Vector3 radial, Vector3 tangent,
                                float surge, float elapsed)
        {
            // Keep space for the next landing, impact or dash.
            if (draining || sheetCount>=MaxSheets-24) return;
            float power = Range(.78f,1.08f)+.27f*surge;
            // The upper edge runs close to the jet, clear of the eyes.
            float spread = Range(.48f,1.15f)*(1-.59f*Ease(.2f,.69f,radial.y));
            var along = (axis+radial*spread).normalized;
            var fan = new Sheet {
                wide = true, airborne = true, outlet = true,
                root = mouth+radial*(JetFlight.Radius*Range(.81f,.95f))-axis*.06f,
                along = along, across = tangent, normal = Vector3.Cross(tangent,along),
                velocity = axis*Range(3.3f,6.4f)+radial*(spread*Range(1.6f,4.1f)),
                length = power*Range(.63f,1.37f), width = power*Range(.16f,.34f),
                bend = Range(-.25f,.08f), curl = Range(-.24f,.24f),
                roll = Range(-.45f,.45f), spin = Range(-2.2f,.64f), seed = Range(0,2*Mathf.PI),
                age = elapsed, life = Range(.123f,.183f)
            };
            // A sideways fan can meet a wall even when the main jet clears
            // it. Sweep once per fan from inside the lip and keep the plane
            // with the departing sheet. The course is static.
            var start = mouth-axis;
            fan.releaseOffset = fan.root-start;
            var ray = fan.root+along*4.8f-start;
            var direction = ray.normalized;
            const float sweep = .65f;
            if (Physics.SphereCast(start,sweep,direction,out var hit,ray.magnitude,
                                   Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && hit.collider is not CharacterController)
                fan.barrier = new Plane(hit.normal,hit.point+hit.normal*.025f);
            int beads = Mathf.RoundToInt(Range(9,15)*JetDetail);
            for (int i=0; i<beads && dropCount<MaxDrops; i++)
            {
                // Mist overtakes the opening sheet. Heavier beads leave
                // the folding lip later, as the sheet starts to contract.
                bool fast = i%3!=2;
                float edge = i%2==0 ? 1 : -1;
                float release = fast ? Range(0,.024f) : Range(.032f,fan.Rise*1.46f);
                var origin = Lip(fan,release,Range(.43f,1),edge);
                var velocity = along*(fast ? Range(19,32) : Range(6,14))
                             + tangent*(edge*Range(.43f,5.7f))+radial*Range(-2,5);
                var drop = new Drop {
                    flight=new Flight(origin-start),
                    origin = origin, velocity = velocity, age = elapsed-release,
                    radius = fast ? Range(.012f,.038f) : Range(.023f,.054f),
                    stretch = Range(.68f,2.28f), life = fast ? Range(.05f,.104f) : Range(.092f,.185f),
                    air = Range(.47f,1)
                };
                // Only the widest sprays can leave the swept volume,
                // notably when firing parallel to a wall at arm's length.
                if (fan.barrier.normal==Vector3.zero)
                {
                    var end = origin+Offset(velocity,drop.life)-start;
                    if (Vector3.Cross(end,direction).sqrMagnitude>sweep*sweep &&
                        Physics.Raycast(start,end,out hit,end.magnitude,Physics.DefaultRaycastLayers,
                                        QueryTriggerInteraction.Ignore) && hit.collider is not CharacterController)
                        fan.barrier = new Plane(hit.normal,hit.point+hit.normal*.025f);
                }
                if (Mathf.Abs(fan.barrier.normal.y)>=.7f)
                {
                    // Retain the floor clearance. Side contacts now belong
                    // to the shared sweep, including the longest streaks.
                    float room = fan.barrier.GetDistanceToPoint(origin)-3*drop.radius;
                    float closing = 4.8f-Vector3.Dot(velocity,fan.barrier.normal);
                    if (room<=0) continue;
                    if (closing>0) drop.life = Mathf.Min(drop.life,room/closing);
                    if (drop.life<=Mathf.Max(.006f,drop.age)) continue;
                }
                drops[dropCount++] = drop;
            }
            sheets[sheetCount++] = fan;
        }

        // One patch breaks away as a group. The heavier pieces stretch
        // along the current while the lighter beads fan out ahead of them.
        internal void BurstJet(Vector3 center, Vector3 velocity, Vector2 bias, float width, float elapsed)
        {
            if (draining || dropCount>=MaxDrops) return;
            var along = velocity.normalized;
            var side = Vector3.Cross(Vector3.up,along).normalized;
            float a = Mathf.Atan2(bias.y,bias.x)+Range(-.43f,.43f);
            var outward = side*Mathf.Cos(a)+Vector3.Cross(along,side)*Mathf.Sin(a);
            var across = Vector3.Cross(along,outward);
            var root = center+outward*(.88f*width);
            var carry = velocity*Range(.18f,.31f)+outward*Range(5.1f,9.2f);
            int pieces = random.Next(1,4);
            int count = pieces+Mathf.RoundToInt(Range(13,26)*JetDetail);
            for (int i=0; i<count && dropCount<MaxDrops; i++)
            {
                bool heavy = i<pieces;
                float spread = i==0 ? 0 : heavy ? .58f : 1;
                var speed = carry+spread*(across*Range(-6,6)+along*Range(-6,4)+outward*Range(-3,4));
                // The first bead pulls a short neck from the crest. Match
                // the drag on both until the neck pinches into smaller drops.
                float fall = i==0 ? 0 : Range(19,32);
                float life = FragmentTime(root,speed,fall,Range(.26f,.42f));
                float age = i==0 ? elapsed : elapsed-Range(0,.046f);
                if (life<=Mathf.Max(.012f,age)) continue;
                float size = heavy ? width*Range(.16f,.28f) : Range(.027f,.099f);
                if (i==0 && life>.2f && strandCount<strands.Length && CanSplitJet)
                {
                    var neck = new Strand {
                        root=root, releaseOffset=root-center, tailOffset=-outward*(.51f*width),
                        baseSpeed=along*(.16f*velocity.magnitude), tipSpeed=speed,
                        bow=across*Range(-.29f,.29f), floor=fieldY, radius=size,
                        age=age, life=.68f*life, seed=Range(0,2*Mathf.PI),
                        pieces=random.Next(2,4), cut=Range(.42f,.59f)
                    };
                    strands[strandCount++] = neck;
                    BreakStrand(neck);
                }
                drops[dropCount++] = new Drop {
                    flight=new Flight(root-center),
                    origin=root, velocity=speed, age=age, life=life, fall=fall, released=heavy,
                    radius=size, stretch=heavy ? Range(1.4f,3.1f) : Range(.57f,1.8f), air=Range(.54f,.94f)
                };
            }
        }

        // A stretched piece of the rim and its thinner spray leave together.
        // They inherit the arc's velocity and gravity, then slip apart. Fade
        // into the impact before the leading bead can cross the hit plane.
        internal void PeelJet(Vector3 center, Vector3 velocity, float fall, float width,
                              float remaining, float elapsed)
        {
            float life = Mathf.Min(.145f,.85f*remaining-.014f);
            if (draining || life<=elapsed || dropCount>=MaxDrops) return;
            var along = velocity.normalized;
            var side = Vector3.Cross(Vector3.up,along).normalized;
            float a = Range(0,2*Mathf.PI);
            var radial = side*Mathf.Cos(a)+Vector3.Cross(along,side)*Mathf.Sin(a);
            var tangent = Vector3.Cross(along,radial);
            var root = center+radial*(width*Range(.81f,1.01f));
            var carry = velocity*Range(.83f,.99f)+radial*Range(1.8f,4.7f);
            int count = 1+Mathf.RoundToInt(Range(1,4)*JetDetail);
            for (int i=0; i<count && dropCount<MaxDrops; i++)
            {
                bool heavy = i==0;
                var slip = heavy ? Vector3.zero :
                    tangent*Range(-2.7f,2.7f)+radial*Range(.5f,3.2f)-along*Range(1,7);
                drops[dropCount++] = new Drop {
                    flight=new Flight(root-center),
                    origin=root, velocity=carry+slip, fall=fall, released=heavy,
                    radius=heavy ? width*Range(.13f,.245f) : Range(.018f,.059f),
                    age=elapsed, life=life*Range(.74f,1), air=Range(.47f,.94f),
                    stretch=Range(1.6f,4.4f)
                };
            }
        }

        // Nearby launches share a burst, not a landing radius. Vary the
        // momentum carried out of the turn, then release each drop once in
        // world space. The spacing of the launches is independent of FPS.
        internal void TearJet(Vector3 origin, Vector3 velocity, float fall, float remaining,
                              float elapsed, float radius, bool swept)
        {
            if (draining || elapsed>=remaining) return;
            var along = velocity.normalized;
            var side = Vector3.Cross(Vector3.up,along).normalized;
            var up = Vector3.Cross(along,side);
            if (swept)
            {
                if (sprayRun==0)
                {
                    sprayRun = random.Next(2,6);
                    burstCarry = Range(-.12f,1.56f);
                    burstSlip = Range(-7,10);
                    burstScale = Range(.50f,1.26f);
                }
                sprayRun--;
                radius *= burstScale;
                float reach = burstCarry+Range(-.22f,.22f);
                velocity = new Vector3(velocity.x*reach,velocity.y+Range(-5,4)+3.8f*(reach-.5f),
                                       velocity.z*reach)+side*burstSlip;
            }
            int count = 2+Mathf.RoundToInt((swept ? Range(2,6) : Range(3,8))*JetDetail);
            float phase = Range(0,2*Mathf.PI);
            for (int j=0; j<count && dropCount<MaxDrops; j++)
            {
                float a = phase+j*2.4f;
                var radial = side*Mathf.Cos(a)+up*Mathf.Sin(a);
                float fan = j==0 ? Range(.39f,1) : 1;
                float size = radius*(j==0 ? Range(.15f,.43f) : j==1 ? Range(.08f,.27f) : Range(.026f,.128f));
                var start = origin+radial*(fan*radius*Range(.08f,.53f));
                var speed = velocity+fan*(radial*Range(3,12)+along*Range(-13,6));
                // Only the core of a spun tuft needs a collision trace.
                // Its lighter spray fades by the same time of impact.
                bool settle = j==0 || (!swept && j==1);
                float life = settle ? FragmentTime(start,speed,fall) : remaining*Range(.54f,1);
                if (swept && settle)
                {
                    if (life<=elapsed) return;
                    remaining = life;
                }
                if (elapsed>=life) continue;
                drops[dropCount++] = new Drop {
                    flight=new Flight(start-origin),
                    origin=start, velocity=speed, radius=size, stretch=Range(.39f,1.23f),
                    life=life, age=elapsed, settle=settle, released=settle, fall=fall, swept=swept
                };
            }
        }

        // Plan the fade over ramps and ledges. Keep a piece hitting a wall
        // at full size until the sweep transfers it to the surface.
        float FragmentTime(Vector3 origin, Vector3 speed, float fall=0, float lifetime=float.PositiveInfinity)
        {
            float height = Mathf.Max(0,origin.y-fieldY);
            float limit = fall>0 ? (speed.y+Mathf.Sqrt(speed.y*speed.y+4*fall*height))/(2*fall)
                                 : TimeToFloor(height,speed);
            limit = Mathf.Min(limit,lifetime);
            var p = origin;
            float step = fall>0 ? .029f : .105f;
            for (float t=0; t<limit; t+=step)
            {
                var next = origin+Offset(speed,t+step,fall);
                var segment = next-p;
                float span = segment.magnitude;
                if (Physics.Raycast(p,segment,out var hit,span,Physics.DefaultRaycastLayers,
                                    QueryTriggerInteraction.Ignore) && hit.collider is not CharacterController)
                    return Mathf.Abs(hit.normal.y)<.7f ? limit : Mathf.Min(limit,t+step*(hit.distance/span));
                p = next;
            }
            return limit;
        }

        // Break the full cross section up at once. The large masses carry
        // the volume of the stream while the thinner necks snap in flight.
        internal void BreakJet(Vector3 center, Vector3 tangent, Vector3 side, Vector3 up,
                               float radius, float floor)
        {
            if (draining || dropCount>=MaxDrops) return;
            float angle = Range(0,2*Mathf.PI);
            int count = random.Next(5,9);
            for (int j=0; j<count && dropCount<MaxDrops; j++)
            {
                float a = angle+(j+Range(-.36f,.36f))*2*Mathf.PI/count;
                var radial = side*Mathf.Cos(a)+up*Mathf.Sin(a);
                var at = center+radial*(j==0 ? 0 : radius*Range(.43f,.75f));
                if (at.y<floor+.025f) continue;
                var speed = tangent*Range(-3.1f,5.4f)+radial*Range(1.5f,5.7f)+Vector3.up*Range(-2.4f,2.1f);
                float size = radius*(j==0 ? Range(.34f,.54f) : Range(.12f,.34f));
                float life = FragmentTime(at,speed);
                if (life<=0) continue;
                drops[dropCount++] = new Drop {
                    flight=new Flight(at-center),
                    origin=at, velocity=speed, radius=size, stretch=Range(.42f,1.55f),
                    life=life, settle=true, released=true
                };
                if (j==0 && CanSplitJet)
                {
                    float tear = Range(.05f,.16f);
                    if (tear<life)
                    {
                        var point = at+Offset(speed,tear);
                        Scatter(point,Velocity(speed,tear),floor,-tear,random.Next(6,13),point-center);
                    }
                }
                if (Range(0,1)<.33f*JetDetail)
                {
                    var fling = speed+radial*Range(1.3f,3.8f);
                    Fling(at,.32f*speed,fling,floor,Range(.125f,.215f),fragment:CanSplitJet,releaseOffset:at-center);
                }
                if (Range(0,1)<JetDetail)
                    Drip(at,speed*Range(.83f,1.71f),floor,Range(.028f,.076f),releaseOffset:at-center);
            }
        }

        // Sample once at birth. Pressure favours heavier pieces, but each
        // sheet and bead has its own size, from the old size up to double.
        internal float ImpactScale(float pressure) =>
            1+Mathf.SmoothStep(0,1,Range(0,1)+.16f*pressure);

        internal void ImpactJet(in JetSurface.Plume p, bool fresh, int fans)
        {
            if (draining) return;
            // Share the old fan budget even when the rim divides more often.
            int count = Mathf.RoundToInt((fresh ? 312 : 183)*Range(.78f,1.20f)*JetDetail/fans);
            float spread = Range(.34f,.94f);
            float streaks = Range(.10f,.39f);
            float beads = Range(.13f,.28f);
            var gravity = Vector3.ProjectOnPlane(Vector3.down,p.normal);
            float bias = 2*(p.scale-1.5f);
            for (int i=0; i<count && dropCount<MaxDrops; i++)
            {
                float skew = Range(-spread,spread);
                var dir = (p.along+p.across*skew).normalized;
                float width = Range(-.43f,.43f)*p.span;
                var root = p.origin+p.normal*Range(.15f,.52f)+dir*Range(.34f,.82f)+p.across*width;
                root.y = Mathf.Max(root.y,p.floor+.07f);
                float size = ImpactScale(bias);
                float elapsed = p.age-Range(0,.142f);
                if (Range(0,1)<beads)
                {
                    // Slower tongues stretch, then round into heavy beads.
                    var v = dir*Range(2.1f,9.43f)+p.normal*Range(1.2f,6.5f)+gravity*Range(-2.2f,4.8f);
                    if (Range(0,1)<.34f)
                    {
                        float time = p.life*Range(.23f,.46f);
                        var tip = p.Lip(Range(-.83f,.83f),time);
                        Fling(tip,v*.28f,v,p.floor,size*Range(.075f,.134f),p.age-time,releaseOffset:tip-p.origin-p.normal*.03f);
                    }
                    else Drip(root,v,p.floor,size*Range(.026f,.096f),-elapsed,releaseOffset:root-p.origin-p.normal*.03f);
                    continue;
                }

                bool streak = Range(0,1)<streaks;
                var speed = dir*(p.reach*Range(3.4f,6.8f))+p.normal*(p.kick*Range(2.3f,5.48f));
                float life = Range(.14f,.255f);
                if (!streak && Range(0,1)<.46f)
                {
                    float time = p.life*Range(.17f,.52f);
                    elapsed = p.age-time;
                    root = p.Lip(skew,time);
                    speed *= .42f;
                    life *= 1.25f;
                }
                if (root.y<=p.floor) continue;
                if (root.y+Offset(speed,life).y<p.floor) life = TimeToFloor(root.y-p.floor,speed);
                if (life<=Mathf.Max(.016f,elapsed)) continue;
                drops[dropCount++] = new Drop {
                    flight=new Flight(root-p.origin-p.normal*.03f),
                    origin=root, velocity=speed, age=elapsed, life=life,
                    radius=size*(streak ? Range(.036f,.064f) : Range(.017f,.065f)),
                    stretch=streak ? Range(5,13) : Range(.10f,.92f),
                    air=Range(1.39f,2.54f)/size, mistScale=size
                };
            }
        }

        public void Wall(WaterPlayer.Impact hit, Renderer wall)
        {
            if (draining) return;
            Wet(wall,hit);
            var film = new WallFilm {
                hit = hit, across = Vector3.Cross(Vector3.up,hit.normal),
                seed = Range(0,2*Mathf.PI), crossPhase = Range(0,2*Mathf.PI),
                twist = (random.Next(2)==0 ? -1 : 1)*Range(3.2f,7.1f),
                lobes = random.Next(3,6), echoDelay = Range(.064f,.116f)
            };

            // Rapid re-impacts can overlap several generations of falling
            // spray. Thin the mist first and reserve room for the new jets.
            float detail = 1-Ease(560,1760,dropCount);
            // Up to 22 bursts from the two fronts and 24 from the film.
            float streams = Mathf.Min(.48f+.52f*detail,Mathf.Clamp01((strands.Length-strandCount-3)/46f));
            // Never evict a crest in flight. Even a saturated wall still
            // throws the central spray and fans on every new contact.
            if (filmCount<films.Length)
            {
                films[filmCount++] = film;
                BreakFront(film,streams,detail);
            }

            // Fast mist outruns the crest. Larger drops peel off a little
            // later. Sample launch positions on the animated sheet itself.
            float power = .92f+.31f*hit.travel;
            int count = Mathf.RoundToInt(Range(106,146)*power*detail);
            for (int i=0; i<count && dropCount<MaxDrops; i++)
            {
                int j = random.Next(FilmSides);
                Vector2 dir = edgeRing[j];
                bool mist = i%3==0;
                float release = mist ? Range(.002f,.052f) : Range(.042f,.248f);
                var origin = WallLip(film,release,j,0);
                float speed = (mist ? Range(7.6f,15.2f) : Range(2.1f,8.6f))*power;
                var normal = WallNormal(hit,origin);
                var across = Vector3.Cross(Vector3.up,normal);
                // A cross-current sweeps neighbouring drops in the same
                // direction. Fine spray lifts clear of the heavier beads.
                float swirl = Mathf.Sin(film.lobes*j*(2*Mathf.PI/FilmSides)+film.seed+release*film.twist);
                float drift = swirl*speed*Range(.12f,.53f);
                var velocity = across*((dir.x+.47f*hit.tangent)*speed-dir.y*drift)
                             + normal*(Range(1.1f,8.8f)*power)
                             + Vector3.up*(dir.y*speed+dir.x*drift+Range(.1f,mist ? 3.6f : 2.1f));
                if (origin.y<hit.floor+.29f) velocity.y = Range(.8f,5.6f);
                float radius = mist ? Range(.015f,.049f) : Range(.031f,.118f);
                Drip(origin,velocity,hit.floor,radius,release,releaseOffset:film.ReleaseOffset(origin));
            }

            // Fans climb both shoulders, sweep back out of the wall and
            // then roll over under gravity. Vary the broadest side each time.
            int ribbons = Mathf.RoundToInt(random.Next(13,20)*(.46f+.54f*detail)*(1-Ease(47,80,sheetCount)));
            // Keep the original face as well as any adjoining wall found
            // by the sweep. A rounded post needs its local tangent instead.
            var support = new Plane(hit.normal,hit.center+hit.normal*.01f);
            float phase = Range(0,1);
            float bias = Range(-.18f,.18f)+.24f*hit.tangent;
            for (int i=0; i<ribbons; i++)
            {
                int sign = i%2==0 ? 1 : -1;
                float lift = Mathf.Repeat(phase+.618034f*i+Range(-.14f,.14f),1);
                var along = film.across*sign;
                float push = power*(1+bias*sign);
                var toe = hit.center+along*Range(.18f,.68f)+hit.normal*.17f;
                var offset = film.ReleaseOffset(toe);
                if (hit.curvature>.01f)
                {
                    var normal = WallNormal(hit,toe);
                    var point = hit.center+(normal-hit.normal)/hit.curvature;
                    support = new Plane(normal,point+normal*.01f);
                }
                float height = toe.y-hit.floor;
                toe.y = hit.floor;
                var reach = along*((2.74f-1.98f*lift)*push)+Vector3.up*(lift*power*3.32f)
                          + hit.normal*Range(.27f,1.56f);
                var drift = along*Range(1.17f,2.71f)*push+hit.normal*Range(.8f,2.24f);
                int beads = Mathf.RoundToInt(random.Next(7,13)*detail);
                Crest(toe,reach,drift,Range(.13f,.41f)*power,Range(.39f,.63f),beads,
                      -Range(.006f,.105f),height,sign*Range(.36f,1.16f),releaseOffset:offset,support:support);
            }

            // Cover the whole perimeter, but offset the angular sectors and
            // let occasional pairs split off together at different speeds.
            int heavy = Mathf.RoundToInt(random.Next(17,25)*streams);
            int start = random.Next(FilmSides);
            for (int i=0; i<heavy; i++)
            {
                int j = (start+Mathf.FloorToInt((i+Range(.05f,.95f))*FilmSides/heavy))%FilmSides;
                float release = Range(.026f,.181f);
                var root = WallLip(film,release,j,.33f);
                var normal = WallNormal(hit,root);
                var across = Vector3.Cross(Vector3.up,normal);
                var dir = edgeRing[j];
                float speed = Range(3.52f,10.46f)*power;
                var travel = across*((dir.x+.45f*hit.tangent)*speed);
                var v = normal*(Range(2.46f,8.1f)*power)+travel;
                v.y = dir.y*speed+Range(.67f,3.81f);
                if (root.y<hit.floor+.47f)
                {
                    v += normal*Range(1.1f,3.4f);
                    v.y = Range(1.45f,5.81f);
                }
                var stem = travel*.29f+normal*.74f+Vector3.up*(v.y*.33f);
                float radius = Range(.103f,.227f)*power;
                var offset = film.ReleaseOffset(root);
                Fling(root,stem,v,hit.floor,radius,-release,skip:radius>.14f,releaseOffset:offset);
                if (strands.Length-strandCount>heavy-i+2 && Range(0,1)<.42f*detail)
                    Fling(root,stem,v*.71f+across*Range(-2.6f,2.6f)+Vector3.up*1.4f,
                          hit.floor,radius*.6f,-release-.016f,releaseOffset:offset);
            }
        }

        static Vector3 WallNormal(WaterPlayer.Impact hit, Vector3 root)
        {
            var normal = hit.normal+hit.curvature*(root-hit.center);
            normal.y = 0;
            return normal.normalized;
        }

        // Neighbouring strips of water share a bulge but not the same
        // thickness or break time. Hold the pattern fixed for this strike
        // so a droplet can leave exactly the patch that carried it.
        const float FrontLife = .66f, EchoLife = .50f;
        readonly struct WallCrest
        {
            readonly Vector2 radial;
            readonly float spreadTime, scale, thickness, lift;
            public readonly float peel, tear;

            public WallCrest(in WallFilm film, int j, Vector2 direction, bool echo)
            {
                float a = 2*Mathf.PI*j/FilmSides;
                float phase = film.seed+(echo ? 2.1f : 0);
                float swell = Mathf.Sin(film.lobes*a+phase)+.64f*Mathf.Cos(7*a+film.crossPhase-phase);
                float fold = Mathf.Sin(10*a+phase+.93f*swell)+.57f*Mathf.Sin(17*a+film.crossPhase-phase);
                float tip = Mathf.Cos(23*a+fold+phase);
                float shape = 1+.094f*swell+.047f*fold+.024f*tip;
                radial = Vector2.Scale(direction,new Vector2(1,.93f))*shape;
                scale = echo ? .75f : 1;
                spreadTime = echo ? .34f : .43f;

                float hold = Mathf.Clamp01(.48f+.34f*fold+.22f*tip+.09f*swell);
                float roll = Mathf.Sin(5*a+film.crossPhase+.64f*fold+phase);
                float life = echo ? EchoLife : FrontLife;
                tear = life*(.26f+.74f*hold);
                peel = Mathf.Min(tear-.062f,life*(.265f+.068f*roll+.036f*swell));
                thickness = (echo ? .14f : .21f)*(1+.34f*film.hit.travel)*(.31f+.79f*hold);
                lift = (5.86f+2.23f*roll+.88f*tip)*(.86f+.32f*film.hit.travel);
            }

            public Vector2 Spread(in WallFilm film, float age)
            {
                float t = Mathf.Clamp01(age/spreadTime);
                float travel = 1-(1-t)*(1-t)*(1-t);
                // The extra reach and speed both grow with distance dashed.
                float surge = travel+t*(1-travel);
                float reach = (.38f+4.16f*travel+2.76f*film.hit.travel*surge)*scale;
                return new Vector2(radial.x+.43f*film.hit.tangent*travel,radial.y)*reach;
            }

            public Vector3 Sample(in WallFilm film, float age, out Vector3 normal, out Vector3 outward,
                                  out float width, out float foam)
            {
                float press = Mathf.Min(age,peel);
                var p = Spread(film,press);
                float y = p.y-5.9f*press*press;
                const float clearance = .018f, step = .25f;
                var at = OnWall(film,p.x,y,clearance);
                // This normal turns from the wall to the floor, including
                // the curved corner at the foot of a cylindrical post.
                normal = (OnWall(film,p.x,y,clearance+step)-at)/step;
                var across = film.hit.curvature>.01f ?
                    Vector3.Cross(Vector3.up,WallNormal(film.hit,at)) : film.across;
                var up = Vector3.Cross(normal,across);
                outward = (across*radial.x+up*radial.y).normalized;
                float growth = Ease(0,.057f,press);
                // Accelerate away from the wall up to the release velocity.
                float speed = lift*(1-.38f*normal.y);
                float curl = Mathf.Max(0,press-.5f*peel);
                at += normal*(1.07f*thickness*growth+speed*curl*curl/peel);
                if (age>peel)
                {
                    // The spread continues along the tangent at release.
                    // Gravity is world down, even for water leaving the floor.
                    var drift = Spread(film,age)-p;
                    at += across*drift.x+up*drift.y+Offset(normal*speed-up*(11.8f*peel),age-peel);
                    at.y = Mathf.Max(at.y,film.hit.floor+.024f);
                }
                float neck = 1-Ease(tear*.5f,tear,age);
                width = thickness*growth*neck;
                foam = growth*neck*(1-.46f*Ease(0,tear,age));
                return at;
            }

            public Vector3 Tip(in WallFilm film, float age)
            {
                var at = Sample(film,age,out var normal,out _,out var width,out _);
                return at+normal*(.83f*width);
            }
        }

        void BreakFront(WallFilm film, float streams, float detail)
        {
            var hit = film.hit;
            int bursts = Mathf.RoundToInt(random.Next(15,23)*streams);
            int beads = Mathf.RoundToInt(Range(56,86)*(.92f+.31f*hit.travel)*detail);
            int start = random.Next(FilmSides);
            for (int i=0; i<bursts+beads; i++)
            {
                // Scatter the heavy jets and individual beads over the whole
                // rim. Leave some jets fast and low at the first contact.
                bool jet = i<bursts;
                float sector = jet ? (i+Range(.04f,.96f))/bursts : (i-bursts+Range(0,1))/beads;
                int j = (start+(int)(sector*FilmSides))%FilmSides;
                bool echo = i%3==2;
                var crest = new WallCrest(film,j,edgeRing[j],echo);
                bool early = jet && i%3==0;
                float age = early ? Range(.04f,.13f) : Mathf.Lerp(crest.peel,crest.tear,Range(.24f,.64f));
                float delay = age+(echo ? film.echoDelay : 0);
                Vector3 at = crest.Tip(film,age);
                Vector3 flow = (crest.Tip(film,age+.006f)-at)/.006f;
                Vector3 normal = WallNormal(hit,at);
                var across = Vector3.Cross(Vector3.up,normal);
                var launch = Vector3.ClampMagnitude(flow,15+3*hit.travel);
                launch *= early ? Range(.54f,.96f) : Range(.83f,1.12f);
                float kick = early ? Range(1.6f,7.1f) : Range(.32f,2.1f);
                launch += normal*(Mathf.Max(0,-Vector3.Dot(launch,normal))+kick);
                launch.y += early ? Range(.28f,2.73f) : Range(-.93f,1.37f);
                if (at.y<hit.floor+.37f) launch.y = Range(1.1f,4.6f);
                if (!jet)
                {
                    float size = i%4==0 ? Range(.038f,.068f) : Range(.083f,.159f);
                    Drip(at,launch+across*Range(-1.24f,1.24f),hit.floor,size,delay,releaseOffset:film.ReleaseOffset(at));
                    continue;
                }

                float radius = echo ? Range(.065f,.124f) : Range(.093f,.183f);
                Fling(at,launch*.37f,launch,hit.floor,radius,-delay,skip:!echo,releaseOffset:film.ReleaseOffset(at));
                int count = Mathf.RoundToInt(random.Next(4,10)*detail);
                float fan = Range(1.72f,5.14f);
                for (int k=0; k<count; k++)
                {
                    var v = launch*Range(.58f,1.23f)+across*Range(-fan,fan)
                          + Vector3.up*Range(-1.72f,3.31f);
                    float lag = Range(0,.023f);
                    var tip = crest.Tip(film,age+lag);
                    Drip(tip,v,hit.floor,radius*Range(.18f,.49f),delay+lag,releaseOffset:film.ReleaseOffset(tip));
                }
            }
        }

        // Viscous threads pinch off the trailing cap on descent. A bead is
        // released in world space and cannot be steered after separation.
        public void Trail(LiquidSurface surface, Transform source, float plant, float fall,
                          Vector3 carried, float floor, float dt)
        {
            if (dt<=0) return;
            nextStream -= dt;
            while (nextStream<=0)
            {
                float age = -nextStream;
                nextStream += Range(.025f,.051f);
                var p = surface.DropPoint(Range(.65f,.91f),random.Next(RingSize));
                var radial = source.TransformDirection(new Vector3(p.x,0,p.z).normalized);
                var drift = Vector3.ClampMagnitude(carried,5)*Range(.53f,.91f);
                var root = source.TransformPoint(p)-Vector3.up*plant+(Vector3.up*(9.26f*fall)-drift)*age;
                var tip = drift + radial*Range(1.26f,2.17f) + Vector3.up*Range(-1.36f,.33f);
                Fling(root,drift+Vector3.down*(fall*8.14f),tip,floor,Range(.055f,.11f),age,releaseOffset:root-source.position);
            }
        }

        public void Emit(WaterWaves flow, NativeArray<Vector3> body, Matrix4x4 world, float dt)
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
            Landing.Advance(dt);
            AdvanceRuns(dt);
            if (drying)
            {
                drying = false;
                foreach (var layer in coatings)
                {
                    layer.Advance(dt);
                    if (layer.Target) drying = true;
                }
            }
            int n = 0;
            for (int i=0; i<strandCount; i++)
            {
                var s = strands[i];
                s.age += dt;
                if (s.age<s.life) strands[n++] = s;
            }
            strandCount = n;
            for (int i=0; i<fragmentCount; i++) fragments[i].age += dt;
            n = 0;
            for (int i=0; i<ringCount; i++)
            {
                var r = rings[i];
                r.age += dt;
                if (r.age<.31f) rings[n++] = r;
            }
            ringCount = n;
            n = 0;
            for (int i=0; i<dashWaveCount; i++)
            {
                var wave = dashWaves[i];
                wave.age += dt;
                if (wave.age<DashWave.Life) dashWaves[n++] = wave;
            }
            dashWaveCount = n;
            n = 0;
            for (int i=0; i<filmCount; i++)
            {
                var f = films[i];
                f.age += dt;
                if (!f.reachedFloor && f.age<FrontLife)
                {
                    // Trigger the returning wave when the lower edge of
                    // the pressure front has actually rounded the corner.
                    var front = new WallCrest(f,3*FilmSides/4,edgeRing[3*FilmSides/4],false).Spread(f,f.age);
                    float floor = f.hit.floor+.027f-TurnRadius*(.5f*Mathf.PI-1)-f.hit.center.y;
                    if (front.y-5.9f*f.age*f.age<=floor)
                    {
                        var at = OnWall(f,front.x,floor,0);
                        at.y = f.hit.floor;
                        Wake.Impulse(at,.92f+.56f*f.hit.travel,WallNormal(f.hit,at));
                        f.reachedFloor = true;
                    }
                }
                if (f.age<FrontLife) films[n++] = f;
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
            JetStream.Advance(dt);
            for (int i=0; i<dropCount; i++) drops[i].age += dt;
        }

        void LateUpdate()
        {
            // Sweep new releases too, before the first draw or a floor event.
            ResolveContacts();
            // The wake can still release droplets. Snapshot the spray only after
            // this step, then build it while the other two meshes are drawn.
            Wake.Advance(WaterMorph.FrameDelta);
            bool active = runCount>0 || previousPhase<1 || dropCount>0 || sheetCount>0 || filmCount>0 ||
                          dashWaveCount>0 || strandCount>0 || ringCount>0 || fragmentCount>0;
            JobHandle pending = default;
            if (active)
            {
                geometry.Prepare(this);
                if (Wake.Active || JetStream.Firing || JetStream.Draining)
                {
                    pending = geometry.Schedule();
                    JobHandle.ScheduleBatchedJobs();
                }
                else geometry.Run();
            }
            try
            {
                JetStream.Draw(clock);
                Wake.Draw(clock);
            }
            finally
            {
                // Release the buffers before uploading or draining the spray,
                // even if another mesh could not be drawn.
                pending.Complete();
            }

            var batch = active ? geometry.Result : default;
            fineSpray.Draw(batch.mistCount,batch.mistBounds);
            if (batch.pointCount==0)
            {
                if (display.enabled) display.enabled = false;
                if (mesh.vertexCount!=0) mesh.Clear();
                if (!active && draining && !drying && !Wake.Active && !Landing.Active && !JetStream.Draining)
                    Destroy(gameObject);
                return;
            }

            mesh.Clear();
            display.enabled = true;
            mesh.SetVertices(geometry.points,0,batch.pointCount);
            mesh.SetUVs(0,geometry.uv,0,batch.pointCount);
            mesh.SetIndices(geometry.faces,0,batch.indexCount,MeshTopology.Triangles,0,false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            properties.SetFloat("_Clock",clock);
            display.SetPropertyBlock(properties);
        }

        void Break(int index, float p, float dt, float[] rim, NativeArray<Vector3> body, in Matrix4x4 world)
        {
            ref Jet jet = ref jets[index];
            if (p<=jet.start || previousPhase>=jet.release) return;
            float duration = jet.release-jet.start;
            float t = (p-jet.start)/duration;
            float last = (previousPhase-jet.start)/duration;
            float step = Mathf.Max(1e-6f,t-last);
            Sheet lip = jet.lip;
            if (!jet.attached)
            {
                // A morph feeds an expanding lobe from a single world-space
                // outlet. Turning the body cannot swing a half-grown sheet.
                int ring = Mathf.FloorToInt(rim[jet.rim]);
                int anchor = 1+(ring-1)*RingSize+jet.rim%RingSize;
                Vector3 root = Vector3.Lerp(body[anchor],body[anchor+RingSize],rim[jet.rim]-ring);
                lip.root = world.MultiplyPoint3x4(root);
                lip.releaseOffset = world.MultiplyVector(root);
                lip.along = world.MultiplyVector(jet.axis).normalized;
                lip.across = world.MultiplyVector(jet.tangent).normalized;
                lip.normal = Vector3.Cross(lip.across,lip.along);
                lip.velocity = lip.along*jet.speed+lip.across*jet.fan+Vector3.up*jet.lift;
            }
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
                    flight=new Flight(origin-lip.root+lip.releaseOffset),
                    origin = origin, velocity = launch, radius = s.size, life = s.life,
                    age = age, stretch = s.stretch
                };
                // A fine satellite pinches off behind a stretched glob.
                // Schedule it once from the parent's exact ballistic path.
                if (s.split>0 && dropCount<MaxDrops)
                {
                    Vector3 v = Velocity(launch,s.split);
                    var split = origin+Offset(launch,s.split)-v.normalized*s.size;
                    drops[dropCount++] = new Drop {
                        flight=new Flight(split-lip.root+lip.releaseOffset),
                        origin = split,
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
            if (s.impact)
            {
                float travel = Vector3.ProjectOnPlane(center-s.root,Vector3.up).magnitude;
                center.y = Mathf.Lerp(s.root.y,center.y,Ease(0,.68f,u))+s.grade*travel-s.Spill(s.age);
            }
            float growth = Mathf.Min(1,s.length*2.2f);
            float width = growth*shrink*s.width;
            if (loose)
            {
                // Surface tension rounds both ends. A bead gathers at the
                // crest and a thin neck closes behind it as the sheet drains.
                float cap = Mathf.Sqrt(Mathf.Clamp01(10*u*(1-u)));
                float pinch = Ease(.53f,.77f,u)*(1-Ease(.77f,.92f,u));
                float lip = Ease(.76f,.92f,u);
                float bead = (s.outlet ? .29f : .42f)+.10f*Mathf.Sin(s.seed);
                float spanSize = Mathf.Lerp(.31f+.61f*Mathf.Sin(3.2f*u),bead,lip);
                float thickness = s.outlet ? .13f+.04f*ripple : s.wide ? .24f+.07f*ripple : .58f+.10f*ripple;
                float pulse = 1+.19f*ripple-.13f*Mathf.Sin(6*u+s.seed-4*t);
                if (s.outlet) pulse *= .88f+.22f*Mathf.Sin(21*u+2*s.seed-4*t);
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

        // Snapshot only the active ranges after the last release. Burst builds
        // the entire mesh in one pass, without touching the simulation, its
        // random stream or Unity objects. All buffers live with the emitter.
        [BurstCompile]
        partial struct SprayMesh : IJob
        {
            public struct Batch
            {
                public int pointCount, indexCount, mistCount;
                public Bounds mistBounds;
            }

            NativeArray<Batch> result;
            [WriteOnly] NativeArray<FineSpray.Corner> corners;
            public Batch Result => result[0];
            public NativeArray<Vector3> points;
            public NativeArray<Vector2> uv;
            public NativeArray<ushort> faces;
            int pointCount, indexCount, uvCount;
            NativeArray<Vector2> edgeRing, folds, circle, thread, bulbRing, smallRing, largeRing, rippleCircle;
            NativeArray<Sheet> sheets;
            NativeArray<WallFilm> films;
            NativeArray<DashWave> dashWaves;
            NativeArray<Strand> strands;
            NativeArray<Ringlet> rings;
            NativeArray<Drop> drops;
            NativeArray<Fragment> fragments;
            int sheetCount, filmCount, dashWaveCount, strandCount, ringCount, dropCount, fragmentCount;

            static NativeArray<T> Allocate<T>(int count) where T : struct =>
                new NativeArray<T>(count,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);

            static NativeArray<Vector2> RingTable(int count) =>
                new NativeArray<Vector2>(Circle(count),Allocator.Persistent);

            public void Create(WaterSplash source)
            {
                result = Allocate<Batch>(1);
                corners = source.fineSpray.corners;
                points = Allocate<Vector3>(MaxVertices);
                uv = Allocate<Vector2>(MaxVertices);
                faces = Allocate<ushort>(MaxVertices*6);
                edgeRing = new NativeArray<Vector2>(source.edgeRing,Allocator.Persistent);
                folds = Allocate<Vector2>(FilmSides);
                circle = RingTable(Sides);
                thread = RingTable(4);
                bulbRing = RingTable(BulbSides);
                smallRing = RingTable(SmallSides);
                largeRing = RingTable(LargeSides);
                rippleCircle = RingTable(RingSides);
                sheets = Allocate<Sheet>(source.sheets.Length+Jets);
                films = Allocate<WallFilm>(source.films.Length);
                dashWaves = Allocate<DashWave>(source.dashWaves.Length);
                strands = Allocate<Strand>(source.strands.Length);
                runs = Allocate<Run>(MaxRuns);
                rings = Allocate<Ringlet>(source.rings.Length);
                drops = Allocate<Drop>(source.drops.Length);
                fragments = Allocate<Fragment>(source.fragments.Length);
            }

            public void Dispose()
            {
                if (!points.IsCreated) return;
                result.Dispose();
                points.Dispose();
                uv.Dispose();
                faces.Dispose();
                edgeRing.Dispose();
                folds.Dispose();
                circle.Dispose();
                thread.Dispose();
                bulbRing.Dispose();
                smallRing.Dispose();
                largeRing.Dispose();
                rippleCircle.Dispose();
                sheets.Dispose();
                films.Dispose();
                dashWaves.Dispose();
                strands.Dispose();
                runs.Dispose();
                rings.Dispose();
                drops.Dispose();
                fragments.Dispose();
            }

            int attached;
            public void PrepareFlight(WaterSplash source, ref Sweeps sweeps)
            {
                sheetCount = 0;
                foreach (var jet in source.jets)
                    if (jet.attached) sheets[sheetCount++] = jet.lip;
                attached = sheetCount;
                NativeArray<Sheet>.Copy(source.sheets,0,sheets,attached,source.sheetCount);
                sheetCount += source.sheetCount;
                strandCount = source.strandCount;
                NativeArray<Strand>.Copy(source.strands,strands,strandCount);
                NativeArray<Drop>.Copy(source.drops,drops,source.dropCount);
                NativeArray<Fragment>.Copy(source.fragments,fragments,source.fragmentCount);
                sweeps.drops = drops;
                sweeps.fragments = fragments;
                sweeps.sheets = sheets;
                sweeps.strands = strands;
                sweeps.dropCount = source.dropCount;
                sweeps.fragmentCount = source.fragmentCount;
                sweeps.sheetCount = sheetCount;
                sweeps.strandCount = strandCount;
            }

            public void Prepare(WaterSplash source)
            {
                // Preserve the clipped sheets and add any new floor crests.
                int extra = attached+source.sheetCount-sheetCount;
                if (extra>0)
                {
                    NativeArray<Sheet>.Copy(source.sheets,source.sheetCount-extra,sheets,sheetCount,extra);
                    sheetCount += extra;
                }
                runCount = source.runCount;
                NativeArray<Run>.Copy(source.runs,runs,runCount);
                filmCount = source.filmCount;
                NativeArray<WallFilm>.Copy(source.films,films,filmCount);
                dashWaveCount = source.dashWaveCount;
                NativeArray<DashWave>.Copy(source.dashWaves,dashWaves,dashWaveCount);
                ringCount = source.ringCount;
                NativeArray<Ringlet>.Copy(source.rings,rings,ringCount);
                dropCount = source.dropCount;
                NativeArray<Drop>.Copy(source.drops,drops,dropCount);
                fragmentCount = source.fragmentCount;
                NativeArray<Fragment>.Copy(source.fragments,fragments,fragmentCount);
            }

            public void Execute()
            {
                var mist = new FineSpray.Buffer { corners=corners };
                Generate(ref mist);
                // Each projected ellipsoid fits inside its longest radius.
                mist.bounds.Expand(2*mist.extent);
                result[0] = new Batch {
                    pointCount=pointCount, indexCount=indexCount, mistCount=mist.count, mistBounds=mist.bounds
                };
            }

            void Generate(ref FineSpray.Buffer fineSpray)
            {
                pointCount = uvCount = indexCount = 0;
                for (int i=0; i<sheetCount; i++) DrawSheet(sheets[i]);
                // Keep full resolution on the peeling crests. Two full films
                // plus ten draining ones use at most 4,760 inner vertices.
                for (int i=0; i<filmCount; i++)
                    if (films[i].age<FilmLife) DrawWall(films[i],i<filmCount-2);
                // Keep the 16-bit mesh safe even on a morph interrupted by a
                // landing. Reserve all live beads before optional surface detail.
                int room = MaxVertices-dropCount*SmallVerts;
                for (int i=dashWaveCount-1; i>=0; i--)
                {
                    if (pointCount+FilmSides*Sides<=room) DrawDashWave(dashWaves[i],false);
                    if (pointCount+FilmSides*Sides<=room) DrawDashWave(dashWaves[i],true);
                }
                // Only under pressure, reclaim bead reservations until the
                // crests fit. Delayed drops are invisible and fine spray uses
                // a separate mesh. Neither needs indices in this frame.
                int crestEnd = pointCount+2*filmCount*FilmSides*Sides;
                for (int i=0; room<crestEnd && i<dropCount; i++)
                    if (drops[i].age<0 || drops[i].Fine) room += SmallVerts;
                for (int i=filmCount-1; i>=0; i--)
                {
                    if (pointCount+FilmSides*Sides<=room) DrawShock(films[i],false);
                    if (pointCount+FilmSides*Sides<=room) DrawShock(films[i],true);
                }
                for (int i=0; i<strandCount && pointCount+2+NeckRows*Sides<=room; i++)
                    DrawStrand(strands[i]);
                for (int i=0; i<ringCount && pointCount+3*RingSides+SmallVerts<=room; i++)
                    DrawRing(rings[i]);
                for (int i=0; i<runCount; i++) DrawRun(runs[i],room,ref fineSpray);
                int spare = room-pointCount;
                for (int i=0; i<dropCount; i++)
                {
                    Drop d = drops[i];
                    if (d.age<0 || (d.age==0 && !d.released)) continue;
                    float growth = d.released ? 1-.46f*Ease(.025f,.23f,d.age) : Ease(0,.021f,d.age);
                    float r = d.radius*growth*(1-Ease(d.settle ? .90f : .67f,1,d.age/d.life));
                    if (r<.0006f) continue;
                    Vector3 v, center;
                    if (d.fall>0)
                    {
                        v = Velocity(d.velocity,d.age,d.fall);
                        center = d.origin+Offset(d.velocity,d.age,d.fall);
                    }
                    else
                    {
                        Mist(d,ref fineSpray);
                        float drag = Mathf.Exp(-Drag*d.age);
                        Vector3 relative = d.velocity-terminal;
                        v = terminal+relative*drag;
                        center = d.origin+(terminal*d.age+relative*((1-drag)/Drag));
                    }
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
                    // Keep the aerated glint on enlarged impact flecks. The
                    // heavier beads use the same solid geometry for their whole flight.
                    if (d.Fine)
                    {
                        fineSpray.Add(center,axis,r,ratio,d.air*(1-d.age/d.life));
                        continue;
                    }
                    bool round = r>.08f && spare>=BulbVerts-SmallVerts;
                    bool full = r>.04f && spare>=LargeVerts-SmallVerts;
                    spare -= round ? BulbVerts-SmallVerts : full ? LargeVerts-SmallVerts : 0;
                    if (d.fall>0) ratio = 1+pull+.021f*speed;
                    else if (d.released) ratio *= 1+.74f*Ease(0,.053f,d.age)*(1-Ease(.11f,.37f,d.age));
                    int first = pointCount;
                    Bead(center,axis,r,ratio,full,round,d.released);
                    Confine(first,d.barrier);
                }

                for (int i=0; i<fragmentCount; i++)
                {
                    var f = fragments[i];
                    if (f.age<=0) continue;
                    float r = f.radius*Ease(0,.012f,f.age)*(1-Ease(.54f,1,f.age/f.life));
                    if (r<.0006f) continue;
                    var v = Velocity(f.velocity,f.age);
                    float speed = v.magnitude;
                    fineSpray.Add(f.origin+Offset(f.velocity,f.age),speed>.01f ? v/speed : Vector3.down,
                                  r,1+.13f*speed*Mathf.Exp(-7*f.age));
                }
            }

            static void Mist(in Drop d, ref FineSpray.Buffer fineSpray)
            {
                if (d.age>.25f || !d.HasMist) return;
                for (int m=0; m<2; m++)
                {
                    if ((d.spentMist & (1<<m))!=0) continue;
                    var mist = new MistPath(d,m);
                    float r = mist.Radius(d.age);
                    if (r<.001f) continue;
                    var point = mist.Point(d.age,out var v);
                    float speed = v.magnitude;
                    fineSpray.Add(point,speed>.01f ? v/speed : Vector3.down,r,1+.128f*speed,d.air);
                }
            }

            void DrawStrand(Strand s)
            {
                if (s.age<=0) return;
                float t = s.age/s.life;
                var path = new StrandPath(s,t);
                if (path.span.sqrMagnitude<.0025f) return;
                bool breaking = s.pieces>1;
                bool split = breaking && t>=s.cut;
                int parts = split ? s.pieces : 1;
                // Align rings with both cut points on a three-way split. After
                // the cut, divide the original ring budget among closed pieces.
                int rows = !split && s.pieces==3 ? 11 : NeckRows/parts;
                float close = breaking ? Ease(s.cut-.19f,s.cut,t) : 0;
                float gap = split ? .47f*Ease(s.cut,.91f,t) : 0;
                float pinch = breaking ? Ease(s.cut,.93f,t) : Ease(.43f,1,t);
                float radius = 1.18f*s.radius*path.open*(1-pinch);
                float limit = breaking ? .56f*path.span.magnitude*(1-2*gap)/s.pieces : 0;
                int start = pointCount;
                for (int k=0; k<parts; k++)
                {
                    int first = pointCount;
                    for (int i=0; i<=rows+1; i++)
                    {
                        float q = i/(rows+1f);
                        if (split) q = .5f-.5f*Mathf.Cos(Mathf.PI*q);
                        float u = (k+Mathf.Lerp(gap,1-gap,q))/parts;
                        var p = path.Sample(u,out var tangent,out float bead);
                        if (i==0 || i==rows+1) points[pointCount++] = p;
                        else
                        {
                            var up = Vector3.Cross(path.side,tangent).normalized;
                            float bow = 4*u*(1-u);
                            float cap = Mathf.Sqrt(Mathf.Clamp01(3.3f*bow));
                            float r = radius*cap*(.91f-.56f*bow+.24f*bead*bead)*(1-.76f*pinch*bow);
                            if (close>0)
                            {
                                // Before the cut each seam narrows to a point.
                                // Its two new caps then pull apart along the arc.
                                float local = split ? q : Mathf.Repeat(u*s.pieces,1);
                                float rounded = Mathf.Sqrt(4*local*(1-local));
                                r = Mathf.Lerp(r,rounded*Mathf.Min(limit,radius*(.68f+.16f*bead)),close);
                            }
                            Ring(p,Vector3.Cross(tangent,up)*r,up*(.89f*r),circle);
                        }
                    }
                    Connect(first,rows,Sides);
                }
                Confine(start,s.barrier);
                for (int j=start; j<pointCount; j++) uv[uvCount++] = Vector2.right;
            }

            void DrawRing(Ringlet ring)
            {
                float t = ring.age/.31f;
                float radius = ring.size*(.15f+t*(1.62f-.77f*t));
                float thickness = Mathf.Min(.032f*(1-t),.64f*radius);
                int first = pointCount;
                for (int j=0; j<RingSides; j++)
                {
                    var v = rippleCircle[j];
                    var along = Vector3.ProjectOnPlane(new Vector3(v.x,0,v.y),ring.normal).normalized;
                    float crest = Mathf.Sin(6*Mathf.PI*j/RingSides+ring.seed+4*t);
                    float r = radius*(1+.086f*crest);
                    points[pointCount++] = ring.point+along*(r-thickness);
                    points[pointCount++] = ring.point+along*r+Vector3.up*(thickness*(1+.6f*crest));
                    points[pointCount++] = ring.point+along*(r+thickness);
                    int a = first+3*j, b = first+3*((j+1)%RingSides);
                    for (int k=0; k<2; k++,a++,b++)
                    {
                        Triangle(a,b,a+1);
                        Triangle(a+1,b,b+1);
                    }
                }
                for (int j=first; j<pointCount; j++)
                    uv[uvCount++] = new Vector2(3,(j-first)%3==1 ? 1-t : 0);
                if (t>.001f && t<.59f)
                {
                    float hop = Mathf.Sin(t*Mathf.PI/.59f);
                    Bead(ring.point+Vector3.up*(.63f*ring.size*hop),Vector3.up,.17f*ring.size*hop,1.7f,false);
                }
                Confine(first,ring.barrier);
            }

            // Walk out to the rim and back along the wall to close the sheet.
            // The label carries radial distance for rim foam in the water shader.
            void DrawWall(WallFilm film, bool receding)
            {
                int rows = receding ? 3 : 11;
                int stride = receding ? 2 : 1;
                float pulse = 2+.36f*(1-Ease(.012f,.152f,film.age));
                for (int j=0; j<FilmSides; j+=stride) folds[j] = Fold(film,film.age,j);
                int first = pointCount;
                for (int i=0; i<=rows+1; i++)
                {
                    float a = i*Mathf.PI/(rows+1);
                    float r = Mathf.Sin(a), depth = Mathf.Cos(a);
                    int count = i==0 || i==rows+1 ? 1 : FilmSides;
                    var band = new WallBand(film,film.age,r,depth);
                    for (int j=0; j<count; j+=stride)
                    {
                        points[pointCount++] = band.Point(film,edgeRing[j],folds[j]);
                        uv[uvCount++] = new Vector2(pulse,r);
                    }
                }
                Connect(first,rows,FilmSides/stride);
            }

            void DrawDashWave(in DashWave wave, bool echo)
            {
                if (echo && wave.age<DashWave.EchoDelay) return;
                int first = pointCount;
                for (int j=0; j<FilmSides; j++)
                {
                    var band = wave.Front(edgeRing[j],j*(2*Mathf.PI/FilmSides),wave.age,echo);
                    for (int k=0; k<Sides; k++)
                    {
                        var section = circle[k];
                        // Roll a round leading lip over a thin skirt trailing
                        // towards the launch point so it reads even edge-on.
                        float skirt = Mathf.Max(0,-section.x);
                        float r = section.x-3.35f*skirt*skirt;
                        float z = .87f*section.y-.47f*section.x+4.85f*skirt*skirt;
                        points[pointCount++] = wave.Confine(band.point+band.width*(band.outward*r+band.forward*z));
                        uv[uvCount++] = new Vector2(4+.41f*section.x,band.foam*(.79f+.21f*section.y));
                    }
                }
                JoinFront(first);
            }

            void DrawShock(WallFilm film, bool echo)
            {
                float age = film.age-(echo ? film.echoDelay : 0);
                if (age<0 || age>=(echo ? EchoLife : FrontLife)) return;
                int first = pointCount;
                for (int j=0; j<FilmSides; j++)
                {
                    var crest = new WallCrest(film,j,edgeRing[j],echo);
                    var at = crest.Sample(film,age,out var normal,out var outward,out float width,out float foam);
                    float roll = Ease(.58f*crest.peel,crest.tear,age);
                    // The skirt can span the entire turn at the foot of the
                    // wall. Fold its excess back up the local tangent plane.
                    var wall = film.hit.normal;
                    var contact = film.hit.center;
                    if (film.hit.curvature>.01f)
                    {
                        wall = WallNormal(film.hit,at);
                        contact += (wall-film.hit.normal)/film.hit.curvature;
                    }
                    for (int k=0; k<Sides; k++)
                    {
                        // The lip curls out first. Its trailing skirt stretches
                        // towards the wall, then rounds up as the strip pinches.
                        var section = circle[k];
                        float back = Mathf.Max(0,-section.x);
                        float r = section.x-(2.82f-2.53f*roll)*back*back;
                        float z = .83f*section.y+(.17f+.48f*roll)*section.x-(.51f+1.18f*roll)*back;
                        var point = at+width*(outward*r+normal*z);
                        float gap = Vector3.Dot(wall,point-contact);
                        if (gap<.016f) point += (wall+Vector3.up)*(.016f-gap);
                        point.y = Mathf.Max(point.y,film.hit.floor+.008f);
                        points[pointCount++] = point;
                        uv[uvCount++] = new Vector2(4+.41f*section.x,foam*(.77f+.23f*section.y));
                    }
                }
                JoinFront(first);
            }

            void JoinFront(int first)
            {
                for (int j=0; j<FilmSides; j++)
                {
                    int a = first+j*Sides, b = first+(j+1)%FilmSides*Sides;
                    for (int k=0; k<Sides; k++)
                    {
                        int next = (k+1)%Sides;
                        Triangle(a+k,b+k,a+next);
                        Triangle(a+next,b+k,b+next);
                    }
                }
            }

            void DrawFork(Sheet s, float sign)
            {
                Fork(s,sign,out var start,out var reach,out var bow);
                float length = reach.magnitude;
                if (length<.035f) return;
                Vector3 a = Vector3.Cross(reach,s.across).normalized;
                Vector3 b = Vector3.Cross(a,reach).normalized;
                float radius = Mathf.Min(.091f*s.width,length*.103f);
                int first = pointCount;
                points[pointCount++] = start-.025f*reach;
                for (int i=1; i<=5; i++)
                {
                    float u = (i-1)*.23f;
                    float r = radius*(i==5 ? 1.09f : .49f+1.5f*(1-u)*(1-u));
                    Ring(start+u*(reach+u*bow),a*r,b*r,thread);
                }
                points[pointCount++] = start+reach+bow;
                Connect(first,5,thread.Length);
            }

            void Confine(int first, Plane barrier)
            {
                if (barrier.normal==Vector3.zero) return;
                for (int j=first; j<pointCount; j++)
                {
                    float gap = barrier.GetDistanceToPoint(points[j]);
                    if (gap<0) points[j] -= gap*barrier.normal;
                }
            }

            void DrawSheet(Sheet s)
            {
                if (s.age>.984f*s.life) return;
                bool loose = s.impact || s.airborne;
                if (loose)
                {
                    s.length *= Ease(0,s.Rise,s.age);
                    if (s.length<.008f) return;
                }
                int first = pointCount;
                // The free sheet spends the old pair of fork meshes on a
                // smoother, rounded lip within the same 198-vertex budget.
                int rows = loose ? (s.wide && !s.outlet ? 24 : 17) : (s.wide ? WideSheetRows : 11);
                Section(s,0,out var root,out _,out _);
                points[pointCount++] = root;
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
                        points[pointCount++] = center+side*c.x+depth*c.y+fold*(c.x*c.x);
                    }
                }
                Section(s,1,out var tip,out _,out _);
                points[pointCount++] = tip;
                Connect(first,rows,Sides);
                if (s.wide && !loose)
                {
                    DrawFork(s,1);
                    DrawFork(s,-1);
                }
                Confine(first,s.support);
                Confine(first,s.barrier);
                // Pack the distance along the sheet with its material label.
                // Foam gathers at the lip and follows both tips of a fork.
                uv[uvCount++] = Vector2.right;
                for (int i=1; i<=rows; i++)
                {
                    float u = i/(rows+1f);
                    var label = new Vector2(1,s.outlet ? 1.03f+.42f*u : u*u);
                    for (int j=0; j<Sides; j++) uv[uvCount++] = label;
                }
                while (uvCount<pointCount) uv[uvCount++] = Vector2.one;
            }

            void Bead(Vector3 center, Vector3 direction, float r, float ratio, bool full, bool round=false, bool torn=false)
            {
                float vertical = torn ? .99999f : .93f;
                Vector3 a = Vector3.Cross(direction,Mathf.Abs(direction.y)<vertical ? Vector3.up : Vector3.right).normalized;
                Vector3 b = Vector3.Cross(a,direction);
                Vector3 axis = direction*(r*ratio);
                r /= Mathf.Sqrt(ratio);
                int first = pointCount;
                points[pointCount++] = center-axis;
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
                        if (torn)
                        {
                            // Broad, twisting films pinch off as the jet breaks.
                            // Use the same lighting as the other breaking sheets.
                            float sway = Mathf.Sin(3.5f*angle+17*r);
                            var offset = b*(width*(.36f*sway+.32f*y));
                            Ring(center+axis*y+offset,a*(width*(1.29f+.32f*sway)),b*(.69f*width),bulbRing);
                        }
                        else Ring(center+axis*y,a*width,b*width,bulbRing);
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
                points[pointCount++] = center+axis;
                if (round) Connect(first,BulbRows,BulbSides);
                else Connect(first,full ? 3 : 2,full ? LargeSides : SmallSides);
                // Match the optical width of the smaller, projected droplets.
                var label = torn ? new Vector2(1,.75f) : new Vector2(0,r);
                for (int i=first; i<pointCount; i++) uv[uvCount++] = label;
            }

            void Ring(Vector3 center, Vector3 a, Vector3 b, NativeArray<Vector2> ring)
            {
                for (int i=0; i<ring.Length; i++)
                    points[pointCount++] = center+ring[i].x*a+ring[i].y*b;
            }

            // A closed strip needs fewer than two triangles per vertex. Fill
            // the reusable 16-bit buffer directly, including the cap triangles.
            void Triangle(int a, int b, int c)
            {
                faces[indexCount++] = (ushort)a;
                faces[indexCount++] = (ushort)b;
                faces[indexCount++] = (ushort)c;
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
                        Triangle(a,i+1==rows ? last : a+count,b);
                        Triangle(a,b,i==0 ? first : b-count);
                    }
                }
            }
        }
    }
}
