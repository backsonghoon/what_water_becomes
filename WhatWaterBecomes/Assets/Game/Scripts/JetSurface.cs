using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // One world-space mesh for the moving stream, the wall waterfall
    // and the foaming water at the point of contact with the ground.
    internal sealed class JetSurface
    {
        const int Rows = 60, Sides = 24, Cap = 8;
        const int Across = 56, Down = 24, Rings = 10;
        const int Capacity = (Rows+Cap)*Sides+1+(Across+1)*(Down+1)+Across*(Rings+1);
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
            public Vector3 center, up;
            public float phase, distance, foam;
        }

        readonly Section[] rows = new Section[Rows+1];
        readonly float radius;
        Vector3 axis, side;
        float retreatScale;
        RaycastHit obstacle, ground;
        WaterPlayer.Impact wall;
        float cascade, released, ripple, pool, draining;
        public float Length { get; private set; }
        public bool Draining => cascade>0 || pool>0;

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

        public JetSurface(WaterSplash owner, Material material, float radius)
        {
            spray = owner;
            this.radius = radius;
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

        // The leading hemisphere occupies the last radius of travel. Evaluate
        // a prefix of the final arc while it grows so the nose bends gradually.
        public bool Flow(Vector3 origin, Vector3 forward, float length, float range,
                         float t, float bend, bool wallAhead, RaycastHit hit, out RaycastHit floor)
        {
            Length = Mathf.Max(.001f,length);
            axis = forward;
            side = Vector3.Cross(Vector3.up,axis);
            obstacle = hit;
            retreatScale = hit.collider ? -1/Vector3.Dot(axis,hit.normal) : 0;
            float run = Mathf.Max(.01f,range-radius);
            float end = Length-radius;
            float drop = wallAhead ? 0 : origin.y-Floor(origin+axis*run)-.32f;
            float bow = wallAhead ? 1.1f : 3.3f;
            for (int i=0; i<=Rows; i++)
            {
                ref var row = ref rows[i];
                float u = i/(float)Rows;
                float s = Mathf.Lerp(-radius,end,u);
                float x = Mathf.Clamp01(s/run);
                float wave = Mathf.SmoothStep(0,1,s/1.48f)*Mathf.Clamp01(end-s);
                float phase = 2.94f*s-48*t;
                float roll = Mathf.Sin(phase)+.53f*Mathf.Sin(1.82f*phase+.71f*s+9.2f*t);
                row.phase = phase;
                row.distance = s;
                row.foam = .28f+.12f*Mathf.Max(0,roll)+.36f*Mathf.Clamp01(1-(end-s)/.84f);
                // Measure the bore perpendicular to the descending path.
                // Lateral sway trails a turn but vanishes at both endpoints.
                float lift = x*x*(bow*(1-x)-drop*x*x*x);
                float slope = x*(bow*(2-3*x)-5*drop*x*x*x)/run;
                float lateral = wave*(u*(end-s)*.13f*bend+.042f*Mathf.Cos(phase*.63f));
                row.up = (Vector3.up-axis*slope).normalized;
                row.center = origin+axis*s+side*lateral+Vector3.up*(lift+.028f*wave*roll);
            }

            floor = default;
            if (hit.collider && hit.normal.y>.64f)
            {
                floor = hit;
                return true;
            }
            if (wallAhead || end<=0) return false;
            var tip = rows[Rows].center;
            if (!Physics.Raycast(tip+Vector3.up*radius,Vector3.down,out floor,2.5f*radius,
                                 Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                floor.normal.y<=.64f || floor.collider is CharacterController) return false;
            float gap = Vector3.Dot(tip-floor.point,floor.normal);
            if (gap>radius) return false;
            floor.point = tip-floor.normal*gap;
            return true;
        }

        public Vector3 Edge(float u, float angle, out Vector3 outward, out Vector3 tangent)
        {
            ref var row = ref rows[Mathf.RoundToInt(u*Rows)];
            outward = side*Mathf.Cos(angle)+row.up*Mathf.Sin(angle);
            tangent = Vector3.Cross(side,row.up);
            return row.center+outward*radius;
        }

        public void Detach()
        {
            if (Length<=0) return;
            // Release the water that actually cleared the mouth. Each piece
            // inherits its own position and momentum in the existing spray
            // simulation, so a re-fire cannot steer any of the falling water.
            int groups = Mathf.CeilToInt(Length/.44f);
            for (int i=0; i<groups; i++)
            {
                float s = Length*(i+spray.Range(.14f,.86f))/groups;
                float u = Mathf.Min(1,(s+radius)/Length);
                ref var row = ref rows[Mathf.RoundToInt(u*Rows)];
                var tangent = Vector3.Cross(side,row.up);
                float nose = Mathf.Max(0,s-row.distance);
                var center = row.center+tangent*nose;
                float section = Mathf.Sqrt(Mathf.Max(.04f,radius*radius-nose*nose));
                spray.BreakJet(center,tangent,side,row.up,section,Floor(center));
            }
            Length = 0;
        }

        public void SplashDown(RaycastHit hit, float dt)
        {
            if (!ground.collider || (ground.point-hit.point).sqrMagnitude>2) pool = 0;
            ground = hit;
            pool += dt;
            draining = 0;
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
            if (pool>0)
            {
                draining += dt;
                if (draining>.23f) pool = 0;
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

        Vector3 Clip(Vector3 p)
        {
            if (retreatScale==0) return p;
            // Project the wet side along the flow on oblique impacts.
            // Pulling in along the wall normal would pinch the bore.
            float depth = Vector3.Dot(p-obstacle.point,obstacle.normal);
            float retreat = Mathf.Max(0,.022f-depth)*retreatScale;
            return p-axis*Mathf.Min(retreat,Mathf.Max(0,Vector3.Dot(p-rows[0].center,axis)));
        }

        void Tube()
        {
            // The back lies inside the hollow. The front shares vertices
            // and rolling foam with the shaft all the way to its pole.
            for (int i=0; i<Rows+Cap; i++)
            {
                ref var row = ref rows[Mathf.Min(i,Rows)];
                float angle = Mathf.Max(0,i-Rows)*(.5f*Mathf.PI/Cap);
                float scale = Mathf.Cos(angle);
                var tangent = Vector3.Cross(side,row.up);
                var center = row.center+tangent*(radius*Mathf.Sin(angle));
                int ring = points.Count;
                for (int j=0; j<Sides; j++)
                {
                    Vector2 v = circle[j]*scale;
                    float theta = j*(2*Mathf.PI/Sides);
                    float wave = Mathf.Sin(3*theta+.56f*row.phase)+.72f*Mathf.Sin(6*theta-.44f*row.phase)
                               + .55f*Mathf.Cos(10*theta+.34f*row.phase);
                    points.Add(Clip(center+radius*(side*v.x+row.up*v.y)));
                    uv.Add(new Vector2(row.distance+angle*radius,v.x));
                    flow.Add(new Vector2(v.y,Mathf.Clamp01(row.foam+.13f*wave+.18f*(1-scale))));
                    if (i==0) continue;
                    int next = (j+1)%Sides;
                    Quad(ring-Sides+j,ring-Sides+next,ring+j,ring+next);
                }
            }
            int pole = points.Count;
            ref var tip = ref rows[Rows];
            points.Add(Clip(tip.center+Vector3.Cross(side,tip.up)*radius));
            uv.Add(new Vector2(tip.distance+.5f*Mathf.PI*radius,0));
            flow.Add(new Vector2(0,.86f));
            for (int j=0; j<Sides; j++)
            {
                faces[indices++] = (ushort)(pole-Sides+j);
                faces[indices++] = (ushort)(pole-Sides+(j+1)%Sides);
                faces[indices++] = (ushort)pole;
            }
        }

        // The descending head turns into a low, boiling fan tangent to
        // the floor, including on ramps. Its scalloped edge drains in place.
        void Foam(float clock)
        {
            float fill = Mathf.SmoothStep(0,1,pool/.11f);
            float strength = 1-Mathf.SmoothStep(0,1,draining/.23f);
            var normal = ground.normal;
            var across = Vector3.Cross(normal,Vector3.forward).normalized;
            var along = Vector3.Cross(across,normal);
            for (int i=0; i<=Rings; i++)
            {
                float v = i/(float)Rings;
                float ridge = Mathf.Sin(Mathf.PI*v);
                int ring = points.Count;
                for (int j=0; j<Across; j++)
                {
                    float a = 2*Mathf.PI*j/Across;
                    float fold = Mathf.Sin(7*a-7*clock)+.57f*Mathf.Sin(11*a+12*clock);
                    float roll = Mathf.Sin(14*v-23*clock+2*fold+4*a);
                    var direction = across*Mathf.Cos(a)+along*Mathf.Sin(a);
                    float width = (.54f+fill*(1.22f+.25f*fold+.13f*roll)+draining*2)*v;
                    float rise = strength*(.08f+.055f*roll+fill*ridge*(.34f+.12f*fold+.11f*roll));
                    points.Add(ground.point+direction*width+normal*(rise-.048f*v));
                    uv.Add(new Vector2(2.7f*v,1.6f*Mathf.Cos(a)+.6f*fold));
                    flow.Add(new Vector2(strength*(1-v*v),2.85f+.16f*roll+.12f*fold));
                    if (i==0) continue;
                    int next = (j+1)%Across;
                    Quad(ring-Across+j,ring-Across+next,ring+j,ring+next);
                }
            }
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
            if (Length>0) Tube();
            if (pool>0) Foam(clock);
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
