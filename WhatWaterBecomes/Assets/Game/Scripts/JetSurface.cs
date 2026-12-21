using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // The open jet, its released columns and the spill down a wall use one
    // dynamic world-space mesh. No part of a released column follows a bone.
    internal sealed class JetSurface
    {
        const int Rows = 60, Sides = 24, MaxFalls = 6;
        const int Across = 56, Down = 24;
        const int Capacity = (MaxFalls+1)*((Rows+1)*Sides+2*(Sides+1))+(Across+1)*(Down+1);
        const float Gravity = 18;
        static readonly Vector2[] circle = Circle();
        readonly WaterSplash spray;
        readonly MeshRenderer display;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly List<Vector3> points = new List<Vector3>(Capacity);
        readonly List<Vector2> uv = new List<Vector2>(Capacity);
        readonly List<Vector2> flow = new List<Vector2>(Capacity);
        readonly ushort[] faces = new ushort[Capacity*6];
        int indices;

        struct Section
        {
            public Vector3 center;
            public float phase, distance, foam, floor, landing;
        }

        sealed class Column
        {
            public readonly Section[] rows = new Section[Rows+1];
            public Vector3 side;
            public float radius, age, life;
            public bool blocked;
            public RaycastHit hit;
        }

        Column live = new Column();
        readonly Column[] falls = new Column[MaxFalls];
        int count;
        WaterPlayer.Impact wall;
        float cascade, released, ripple;
        public float Length { get; private set; }
        public bool Draining => count>0 || cascade>0;

        static Vector2[] Circle()
        {
            var ring = new Vector2[Sides];
            for (int j=0; j<Sides; j++)
            {
                float a = j*(2*Mathf.PI/Sides);
                ring[j] = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
            return ring;
        }

        public JetSurface(WaterSplash owner, Material material)
        {
            spray = owner;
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
            if (mesh) Object.Destroy(mesh);
        }

        // Look down from the column itself. Water below a bridge lands in
        // the basin, while water above it hits the deck.
        public float Floor(Vector3 p)
        {
            if (Physics.Raycast(p+Vector3.up*.05f,Vector3.down,out var hit,Mathf.Infinity,
                                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && hit.collider is not CharacterController) return hit.point.y;
            return spray.Wake.Terrain.floor;
        }

        public void Flow(Vector3 origin, Vector3 axis, float length, float radius, float t, float bend,
                         bool blocked, RaycastHit hit)
        {
            Length = Mathf.Max(.001f,length);
            live.side = Vector3.Cross(Vector3.up,axis);
            live.blocked = blocked;
            live.hit = hit;
            // Only the front advances. Every section has the full bore,
            // including the one just inside the lip and the leading face.
            live.radius = radius;
            for (int i=0; i<=Rows; i++)
            {
                ref var row = ref live.rows[i];
                float u = i/(float)Rows;
                float s = Mathf.Lerp(-.33f,Length,u);
                float along = Mathf.Max(0,s)/Length;
                float sway = Mathf.SmoothStep(0,1,s/1.48f);
                float phase = 2.94f*s-24*t;
                float roll = Mathf.Sin(phase)+.53f*Mathf.Sin(1.82f*phase+.71f*s+4.6f*t);
                row.phase = phase;
                row.distance = s;
                row.foam = .28f+.12f*Mathf.Max(0,roll)+.56f*Mathf.Clamp01(1-(Length-s)/.79f);
                // Keep the nozzle and leading ring on the tested line.
                // Only the water between them trails a fast turn.
                float tail = Length-s;
                float bow = along*tail*.13f*bend;
                float lateral = sway*(bow+.042f*Mathf.Min(1,tail)*Mathf.Cos(phase*.63f));
                float lift = .035f*sway*roll+.052f*s-.009f*s*s;
                row.center = origin+axis*s+live.side*lateral+Vector3.up*lift;
            }
        }

        public Vector3 Edge(float u, Vector3 direction)
        {
            ref var row = ref live.rows[Mathf.RoundToInt(u*Rows)];
            return row.center+direction*live.radius;
        }

        public void Detach()
        {
            if (Length<=0) return;
            // Keep the exact last cross sections, including a partially
            // grown tip. Recycle the oldest only on extreme rapid taps.
            if (count==MaxFalls) Recycle(0);
            var spare = falls[count] ?? new Column();
            falls[count++] = live;
            live.age = live.life = 0;
            for (int i=0; i<=Rows; i++)
            {
                ref var row = ref live.rows[i];
                row.floor = Floor(row.center)+.018f;
                row.landing = Mathf.Sqrt(2*Mathf.Max(0,row.center.y-live.radius-row.floor)/Gravity);
                live.life = Mathf.Max(live.life,row.landing+.32f);
            }
            live = spare;
            live.age = 0;
            Length = 0;
        }

        void Recycle(int index)
        {
            var pool = falls[index];
            for (int i=index; i<count-1; i++) falls[i] = falls[i+1];
            falls[--count] = pool;
        }

        void Land(Column column, int index)
        {
            ref var row = ref column.rows[index];
            var point = row.center;
            point.y = row.floor;
            float speed = Mathf.Clamp(row.landing*Gravity,2,9);
            if (index%10==0) spray.Wake.Impulse(point,.29f+.042f*speed);
            for (int j=0; j<6; j++)
            {
                float a = spray.Range(0,2*Mathf.PI);
                var direction = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var root = point+direction*column.radius*.63f+Vector3.up*.034f;
                var v = direction*spray.Range(1.4f,4.8f)+Vector3.up*spray.Range(.84f,2.4f+.34f*speed);
                spray.Drip(root,v,row.floor-.018f,spray.Range(.024f,.098f));
            }
        }

        public void Cascade(WaterPlayer.Impact hit, float dt, bool fresh)
        {
            wall = hit;
            cascade = (fresh ? 0 : cascade)+dt;
            released = 0;
            ripple -= dt;
            if (ripple>0) return;
            ripple = .13f;
            var foot = hit.center+.32f*hit.normal;
            foot.y = hit.floor;
            spray.Wake.Impulse(foot,.79f,hit.normal);
        }

        public void Advance(float dt)
        {
            if (cascade>0)
            {
                released += dt;
                if (released>.38f) cascade = 0;
            }
            for (int k=count-1; k>=0; k--)
            {
                var column = falls[k];
                float previous = column.age;
                column.age += dt;
                if (column.age>=column.life)
                {
                    Recycle(k);
                    continue;
                }
                for (int j=2; j<Rows; j+=4)
                {
                    float at = column.rows[j].landing;
                    if ((previous==0 || previous<at) && column.age>=at) Land(column,j);
                }
            }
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

        // Give the two discs their own normals. Keeping the outer ring
        // intact avoids a pinched tip even on the first frame of travel.
        void EndFace(int ring, bool front)
        {
            int hub = points.Count;
            // Give the foam both coordinates on the disc. The stream's
            // longitudinal UV alone would collapse to stripes across it.
            var end = new Vector2(uv[ring].x,front ? -1 : -2);
            points.Add((points[ring]+points[ring+Sides/2])*.5f);
            uv.Add(Vector2.zero);
            flow.Add(end);
            for (int j=0; j<Sides; j++)
            {
                points.Add(points[ring+j]);
                uv.Add(circle[j]);
                flow.Add(end);
                int a = hub+1+j, b = hub+1+(j+1)%Sides;
                faces[indices++] = (ushort)hub;
                faces[indices++] = (ushort)(front ? a : b);
                faces[indices++] = (ushort)(front ? b : a);
            }
        }

        void Tube(Column column, bool falling)
        {
            float t = column.age;
            float fall = .5f*Gravity*t*t;
            var axis = Vector3.Cross(column.side,Vector3.up);
            var hit = column.hit;
            float approach = column.blocked ? -Vector3.Dot(axis,hit.normal) : 1;
            int first = -1, prev = -1;
            float previousHeight = 0;
            for (int i=0; i<=Rows; i++)
            {
                ref var row = ref column.rows[i];
                var center = row.center;
                float w = column.radius, h = w, foam = row.foam;
                if (falling && t>0)
                {
                    float landed = Mathf.Max(0,t-row.landing);
                    float spread = Mathf.SmoothStep(0,1,landed/.17f);
                    float remain = 1-Mathf.SmoothStep(0,1,(landed-.11f)/.21f);
                    w *= (1+.75f*spread)*remain;
                    h *= (1-.93f*spread)*remain;
                    // A section already intersecting a ramp can spread
                    // there, but must not jump upward when released.
                    center.y = Mathf.Max(Mathf.Min(row.floor+h,center.y),center.y-fall);
                    foam += .48f*spread;
                    if (remain<=0)
                    {
                        prev = -1;
                        continue;
                    }
                }

                int ring = points.Count;
                if (i==0) first = ring;
                for (int j=0; j<Sides; j++)
                {
                    Vector2 v = circle[j];
                    float theta = j*(2*Mathf.PI/Sides);
                    float wave = Mathf.Sin(3*theta+.56f*row.phase)+.72f*Mathf.Sin(6*theta-.44f*row.phase)
                               + .55f*Mathf.Cos(10*theta+.34f*row.phase);
                    var p = center+column.side*(v.x*w)+Vector3.up*(v.y*h);
                    if (column.blocked)
                    {
                        // Cut along the direction of travel. Moving points
                        // along the wall normal would squeeze the bore on
                        // glancing hits or push a short jet behind the head.
                        float depth = Vector3.Dot(p-hit.point,hit.normal);
                        float retreat = Mathf.Max(0,.022f-depth)/approach;
                        p -= axis*Mathf.Min(retreat,row.distance-column.rows[0].distance);
                    }
                    if (falling && t>0) p.y = Mathf.Max(p.y,row.floor);
                    points.Add(p);
                    float scale = Mathf.Clamp01(4*w);
                    uv.Add(new Vector2(row.distance,scale*v.x));
                    flow.Add(new Vector2(scale*v.y,Mathf.Clamp01(foam+.13f*wave)));
                    if (prev<0 || Mathf.Abs(previousHeight-center.y)>.72f) continue;
                    int next = (j+1)%Sides;
                    Quad(prev+j,prev+next,ring+j,ring+next);
                }
                previousHeight = center.y;
                prev = ring;
            }
            if (first>=0) EndFace(first,false);
            if (prev>=0) EndFace(prev,true);
        }

        // A climbing fan folds over into a broad sheet. At the foot of the
        // wall the falling sheet curves outwards and runs along the floor.
        void Curtain(float clock)
        {
            float fill = Mathf.SmoothStep(0,1,cascade/.14f);
            float strength = fill*(1-Mathf.SmoothStep(0,1,released/.38f));
            if (strength<=0) return;
            var across = Vector3.Cross(Vector3.up,wall.normal);
            float height = Mathf.Max(.1f,wall.center.y-wall.floor);
            for (int i=0; i<=Down; i++)
            {
                float v = i/(float)Down;
                for (int j=0; j<=Across; j++)
                {
                    float u = 2f*j/Across-1;
                    float a = Mathf.Abs(u);
                    float fold = Mathf.Sin(16*u-5*clock+v*3)+.52f*Mathf.Sin(31*u+clock*4.2f-v*6);
                    float ripple = Mathf.Sin(17*v-19*clock+u*5+fold);
                    float span = (2.09f+.87f*v+.085f*ripple)*strength;
                    float x = u*span+wall.tangent*.46f*strength;
                    float top = height+strength*(2.26f-1.93f*u*u+.167f*fold)-Gravity*.5f*released*released;
                    float y = Mathf.Lerp(top,-1.59f+.65f*u*u-.21f*fold,v*fill);
                    float curl = Mathf.SmoothStep(1,0,v/.24f);
                    float z = .056f+(.21f+.09f*fold+.044f*ripple+.32f*a*a+.34f*curl)*strength;
                    const float corner = .48f;
                    if (y<corner)
                    {
                        float angle = Mathf.Min((corner-y)/corner,Mathf.PI*.5f);
                        z += corner*(1-Mathf.Cos(angle))+Mathf.Max(0,corner-y-angle*corner);
                        y = corner*(1-Mathf.Sin(angle))+.036f*strength*(1.5f+ripple);
                    }
                    var p = wall.center+across*x+wall.normal*z;
                    p.y = wall.floor+.02f+y;
                    int k = points.Count;
                    points.Add(p);
                    uv.Add(new Vector2(v*3.6f,x));
                    flow.Add(new Vector2(strength,2.76f+.16f*ripple+.10f*fold+.2f*a+.2f*curl));
                    if (i>0 && j>0)
                    {
                        int above = k-(Across+1);
                        Quad(above-1,k-1,above,k);
                    }
                }
            }
        }

        public void Draw(float clock)
        {
            if (Length==0 && !Draining && !display.enabled) return;
            points.Clear();
            uv.Clear();
            flow.Clear();
            indices = 0;
            if (Length>0) Tube(live,false);
            for (int i=0; i<count; i++) Tube(falls[i],true);
            if (cascade>0) Curtain(clock);
            mesh.Clear();
            display.enabled = indices>0;
            if (!display.enabled) return;
            mesh.SetVertices(points);
            mesh.SetUVs(0,uv);
            mesh.SetUVs(1,flow);
            mesh.SetIndices(faces,0,indices,MeshTopology.Triangles,0,false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            properties.SetFloat("_Clock",clock);
            display.SetPropertyBlock(properties);
        }
    }
}
