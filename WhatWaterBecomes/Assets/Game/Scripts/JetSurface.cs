using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // One world-space mesh for the moving stream, the wall waterfall
    // and the foaming water at the point of contact with the ground.
    internal sealed class JetSurface
    {
        const int Sides = 24, Cap = 8;
        const int Across = 56, Down = 24, Rings = 10;
        // A single detached slice needs two short caps. Longer spans
        // share that budget and the main stream gets a full rounded nose.
        const int Capacity = JetFlight.Capacity*(5*Sides+2)+2*Cap*Sides
                           +(Across+1)*(Down+1)+Across*(Rings+1);
        const float Gravity = 18;
        static readonly Vector2[] circle = Circle();
        readonly WaterSplash spray;
        readonly JetFlight jet;
        readonly MeshRenderer display;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        readonly List<Vector3> points = new List<Vector3>(Capacity);
        readonly List<Vector2> uv = new List<Vector2>(Capacity);
        readonly List<Vector2> flow = new List<Vector2>(Capacity);
        readonly ushort[] faces = new ushort[Capacity*6];
        int indices;

        RaycastHit ground;
        WaterPlayer.Impact wall;
        float cascade, released, ripple, pool, draining;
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

        public JetSurface(WaterSplash owner, Material material, JetFlight flight)
        {
            spray = owner;
            jet = flight;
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

        static Vector3 Clip(Vector3 point, Vector4 wall)
        {
            Vector3 n = wall;
            return point+n*Mathf.Max(0,wall.w-Vector3.Dot(point,n));
        }

        // Integrate the inverse flow speed. Half the texture distance per
        // metre gives twice the speed up to mid-flight. Ease back to 1:1
        // without scaling time by position (which would shear with uptime).
        float FlowDistance(float distance)
        {
            if (distance<=0) return distance;
            float tail = distance-.5f*jet.Reach;
            float ramp = .16f*jet.Reach;
            float u = Mathf.Clamp01(tail/ramp);
            return .5f*distance+.25f*ramp*u*u+.5f*Mathf.Max(0,tail-ramp);
        }

        void Ring(in JetFlight.Slice row, float angle, float clock, float froth, bool join)
        {
            float scale = Mathf.Cos(angle);
            var along = Vector3.Cross(row.side,row.up);
            var center = row.spine+along*(row.radius*Mathf.Sin(angle));
            float travel = FlowDistance(row.distance);
            float phase = 2.94f*travel-48*clock;
            if (angle!=0) travel = FlowDistance(row.distance+angle*row.radius);
            float foam = .32f+froth+.17f*row.crest+.13f*Mathf.Sin(phase);
            float billow = Mathf.SmoothStep(0,1,row.distance/.86f)*scale*(.033f+.031f*Mathf.Abs(row.crest));
            int ring = points.Count;
            for (int j=0; j<Sides; j++)
            {
                float theta = j*(2*Mathf.PI/Sides);
                float wave = Mathf.Sin(3*theta+.56f*phase)+.72f*Mathf.Sin(6*theta-.44f*phase)
                           + .55f*Mathf.Cos(10*theta+.34f*phase);
                var v = circle[j]*scale;
                var normal = row.side*v.x+row.up*v.y;
                points.Add(Clip(center+normal*(row.radius*(1+billow*wave)),row.wall));
                uv.Add(new Vector2(travel,v.x));
                flow.Add(new Vector2(v.y,Mathf.Clamp01(foam+.13f*wave+.18f*(1-scale))));
                if (!join) continue;
                int next = (j+1)%Sides;
                Quad(ring-Sides+j,ring-Sides+next,ring+j,ring+next);
            }
        }

        void Pole(in JetFlight.Slice row, int ring, int direction)
        {
            int pole = points.Count;
            var along = Vector3.Cross(row.side,row.up);
            points.Add(Clip(row.spine+along*(direction*row.radius),row.wall));
            uv.Add(new Vector2(FlowDistance(row.distance+direction*.5f*Mathf.PI*row.radius),0));
            flow.Add(new Vector2(0,.86f));
            for (int j=0; j<Sides; j++)
            {
                faces[indices++] = (ushort)(ring+j);
                faces[indices++] = (ushort)(ring+(j+Sides+direction)%Sides);
                faces[indices++] = (ushort)pole;
            }
        }

        void Tube(float clock)
        {
            for (int start=0; start<jet.Count;)
            {
                int end = start;
                while (end+1<jet.Count && !jet.rows[end+1].split) end++;
                int caps = start==0 ? Cap : Mathf.Min(Cap,3+(end-start)/3);
                float step = .5f*Mathf.PI/caps;
                // The only open end is buried behind the cheek. Loose
                // spans keep moving after a sharp pivot and close at both ends.
                int ring = points.Count;
                if (start>0)
                    for (int k=1; k<caps; k++)
                        Ring(jet.rows[start],step*(k-caps),clock,.36f,k>1);
                for (int k=start; k<=end; k++)
                {
                    int edge = start==0 ? end-k : Mathf.Min(end-k,k-start);
                    Ring(jet.rows[k],0,clock,.36f*Mathf.Clamp01(1-edge*.1f),k>0);
                }
                for (int k=1; k<caps; k++) Ring(jet.rows[end],step*k,clock,.36f,true);
                Pole(jet.rows[end],points.Count-Sides,1);
                if (start>0) Pole(jet.rows[start],ring,-1);
                start = end+1;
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
            if (jet.Count==0 && !Draining && !display.enabled) return;
            points.Clear();
            uv.Clear();
            flow.Clear();
            indices = 0;
            if (jet.Count>0) Tube(clock);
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
            properties.SetFloat("_JetMidpoint",FlowDistance(.5f*jet.Reach));
            display.SetPropertyBlock(properties);
        }
    }
}
