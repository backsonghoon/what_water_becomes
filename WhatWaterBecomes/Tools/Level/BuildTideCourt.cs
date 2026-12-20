// Run from the Unity project with the Pipeline command script run --file Tools/Level/BuildTideCourt.cs.
// Edit-time construction only. The player loads ordinary static meshes and MeshColliders.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class BuildTideCourt
{
    const string ScenePath = "Assets/Game/Scenes/InGameScene.unity";
    const string Library = "Assets/Game/Models/TideCourt.asset";
    const float Low = -2.4f;
    const float Base = Low-.06f;
    const float High = 2.4f;
    const float Crest = 4.8f;

    readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<int> triangles = new List<int>();
    readonly List<Vector3> hull = new List<Vector3>();
    readonly List<int> faces = new List<int>();
    Material material;
    Transform root, group;

    public static string Main()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath || scene.isDirty)
            throw new InvalidOperationException("Open the saved InGameScene in Edit Mode.");
        var builder = new BuildTideCourt();
        builder.Build(scene);
        return $"{builder.root.childCount} areas, {builder.meshes.Count/2} static surfaces";
    }

    void Build(Scene scene)
    {
        var ground = GameObject.Find("Prototype Ground");
        material = ground.GetComponent<MeshRenderer>().sharedMaterial;
        if (AssetDatabase.LoadMainAssetAtPath(Library))
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(Library).OfType<Mesh>())
                meshes.Add(m.name,m);
        root = scene.GetRootGameObjects().FirstOrDefault(g=>g.name=="Tide Court")?.transform;
        if (!root)
        {
            root = new GameObject("Tide Court").transform;
            root.rotation = Quaternion.Euler(0,45,0);
        }
        Hub();
        Viaduct();
        Banks();
        Summit();
        LowerCourt();
        Rim();
        ground.transform.position = new Vector3(0,Low-.5f,0);
        ground.transform.localScale = new Vector3(128,1,128);
        foreach (var mesh in meshes.Values) EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(Library));
        if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save scene");
    }

    // Update in place. Scene references, manual additions and mesh
    // identifiers survive a rebuild of the authored walks.
    static Transform Child(Transform parent, string name)
    {
        var child = parent.Find(name);
        if (child) return child;
        child = new GameObject(name).transform;
        child.SetParent(parent,false);
        return child;
    }

    void Area(string name) => group = Child(root,name);

    Mesh Save(string name, List<Vector3> positions, List<int> indices, Vector3 pivot, bool visible)
    {
        // Unity names the main mesh after the asset file on import. Use
        // that same key for the first surface on every subsequent build.
        if (name=="Wellspring") name = System.IO.Path.GetFileNameWithoutExtension(Library);
        if (!meshes.TryGetValue(name,out var result))
        {
            result = new Mesh { name = name };
            if (meshes.Count==0) AssetDatabase.CreateAsset(result,Library);
            else AssetDatabase.AddObjectToAsset(result,Library);
            meshes.Add(name,result);
        }
        result.Clear(false);
        for (int i=0;i<positions.Count;i++) positions[i] -= pivot;
        result.SetVertices(positions);
        result.SetTriangles(indices,0);
        if (visible)
        {
            result.SetUVs(2,uv);
            result.RecalculateNormals();
        }
        else
        {
            // These native mesh assets have no ModelImporter. Cook their
            // triangle collision at build time with the default collider flags.
            using var settings = new SerializedObject(result);
            settings.FindProperty("m_PreBakeTriangleCollisionMesh").boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        positions.Clear();
        indices.Clear();
        return result;
    }

    void Finish(string name)
    {
        var bounds = new Bounds(hull[0],Vector3.zero);
        foreach (var v in hull) bounds.Encapsulate(v);
        Vector3 pivot = bounds.center;
        var item = Child(group,name);
        T Get<T>() where T : Component => item.TryGetComponent<T>(out var c) ? c : item.gameObject.AddComponent<T>();
        item.localPosition = pivot;
        Get<MeshFilter>().sharedMesh = Save(name,vertices,triangles,pivot,true);
        Get<MeshRenderer>().sharedMaterial = material;
        var collision = Get<MeshCollider>();
        collision.sharedMesh = null;
        collision.sharedMesh = Save(name+" solid",hull,faces,pivot,false);
        uv.Clear();
    }

    static Vector3 P(float x, float z, float y=0) => new Vector3(x,y,z);
    static Vector3 At(Vector3 p, float y) => new Vector3(p.x,y,p.z);
    static Vector3 Flat(Vector3 p) => At(p,0);
    static Vector3 Radial(float degrees)
    {
        float a = degrees*Mathf.Deg2Rad;
        return P(Mathf.Cos(a),Mathf.Sin(a));
    }

    static void Tri(List<Vector3> p, List<int> index, int a, int b, int c)
    {
        if (Vector3.Cross(p[b]-p[a],p[c]-p[a]).sqrMagnitude<1e-11f) return;
        index.Add(a); index.Add(b); index.Add(c);
    }

    static void Face(List<Vector3> p, List<int> index, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = p.Count;
        p.Add(a); p.Add(b); p.Add(c); p.Add(d);
        Tri(p,index,i,i+1,i+2);
        Tri(p,index,i,i+2,i+3);
    }

    // Horizontal faces use the same world grid as the floor. Along walls uv.x
    // is distance around the perimeter, uv.y is the light on a moulding.
    void Draw(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
              float shade=0, float shadeEnd=0, float u=0, float v=0)
    {
        Face(vertices,triangles,a,b,c,d);
        uv.Add(new Vector2(u,2+shade)); uv.Add(new Vector2(u,2+shadeEnd));
        uv.Add(new Vector2(v,2+shadeEnd)); uv.Add(new Vector2(v,2+shade));
    }

    void Top(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Draw(a,b,c,d);
        Face(hull,faces,a,b,c,d);
    }

    // The bevel and drip edge project only a few centimetres outside the
    // load-bearing wall. Keep them out of the controller's collision shell.
    void Wall(Vector3 a, Vector3 b, float bottomA, float bottomB, Vector3 na, Vector3 nb,
              float u=0, bool trim=true, bool arch=false)
    {
        Vector3 lowA = At(a,bottomA), lowB = At(b,bottomB);
        Face(hull,faces,a,lowA,lowB,b);
        float v = u+Flat(b-a).magnitude;
        if (!trim)
        {
            Draw(a,lowA,lowB,b,.14f,-.17f,u,v);
            return;
        }
        float sa = Mathf.Clamp01((a.y-bottomA)/.56f);
        float sb = Mathf.Clamp01((b.y-bottomB)/.56f);
        Vector3 p = a, q = b;
        void Band(float drop, float width, float topLight, float bottomLight)
        {
            var l = a+sa*(na*width-Vector3.up*drop);
            var r = b+sb*(nb*width-Vector3.up*drop);
            Draw(p,l,r,q,topLight,bottomLight,u,v);
            p = l; q = r;
        }
        // A splayed, low coping catches sky light on the open edge.
        // It fades to nothing where a ramp runs into the lower paving.
        p = a-na*(sa*.23f);
        q = b-nb*(sb*.23f);
        Band(-.034f,-.177f,-.18f,.12f);
        Band(-.034f,-.108f,.34f,.34f);
        Band(-.069f,-.065f,.98f,1.35f);
        Band(-.069f,.023f,1.16f,1.16f);
        Band(.016f,.087f,1.42f,.78f);
        Band(.057f,.087f,.86f,.55f);
        Band(.164f,.087f,.48f,.16f);
        Band(.211f,0,-.24f,-.48f);
        Band(.257f,0,-.34f,-.14f);
        var footA = lowA+sa*Vector3.up*(arch ? .26f : .25f);
        var footB = lowB+sb*Vector3.up*(arch ? .26f : .25f);
        Draw(p,footA,footB,q,-.06f,arch ? -.12f : -.31f,u,v);
        var edgeA = footA+sa*(na*.064f-Vector3.up*.055f);
        var edgeB = footB+sb*(nb*.064f-Vector3.up*.055f);
        Draw(footA,edgeA,edgeB,footB,.28f,.08f,u,v);
        Draw(edgeA,lowA+na*(sa*.064f),lowB+nb*(sb*.064f),edgeB,
             arch ? .22f : -.16f,arch ? .06f : -.39f,u,v);
        if (arch) Draw(lowA+na*(sa*.064f),lowA,lowB,lowB+nb*(sb*.064f),-.18f,-.18f,u,v);
    }

    static Vector3 Out(Vector3 a, Vector3 b) => Vector3.Cross(Flat(b-a).normalized,Vector3.up);

    // Clockwise outline of a convex terrace. A zero-length corner is a
    // sharp return. Omit the projecting cornice where two walks meet.
    void Terrace(string name, float x0, float x1, float z0, float z1, float y,
                 float radius, float rearRadius, params (char side, float center, float width)[] doors)
    {
        var ring = new List<Vector3>();
        void Corner(float x, float z, float r, float start)
        {
            int count = r>0 ? Mathf.Max(3,Mathf.CeilToInt(r*3)) : 0;
            for (int i=0;i<=count;i++)
            {
                ring.Add(P(x,z,y)+Radial(start-90f*i/Mathf.Max(count,1))*r);
            }
        }
        float f = radius, b = rearRadius;
        Corner(x0+f,z0+f,f,-90);
        Corner(x0+b,z1-b,b,180);
        Corner(x1-b,z1-b,b,90);
        Corner(x1-f,z0+f,f,0);
        int n = ring.Count;
        Vector3 Normal(int i)
        {
            Vector3 a = Out(ring[(i+n-1)%n],ring[i]);
            Vector3 d = Out(ring[i],ring[(i+1)%n]);
            return (a+d)/(1+Vector3.Dot(a,d));
        }
        float u = 0;
        Vector3 center = P(.5f*(x0+x1),.5f*(z0+z1),y);
        for (int i=0;i<n;i++)
        {
            int j = (i+1)%n;
            var a = ring[i]; var d = ring[j];
            Top(center,a,d,center);
            var normal = Out(a,d);
            char side = normal.x<-.9999f ? 'W' : normal.x>.9999f ? 'E' :
                        normal.z<-.9999f ? 'S' : normal.z>.9999f ? 'N' : '-';
            var door = Array.Find(doors,v=>v.side==side);
            float length = (d-a).magnitude;
            if (door.width==0)
                Wall(a,d,Base,Base,Normal(i),Normal(j),u);
            else
            {
                float middle = Mathf.Abs(door.center-(Mathf.Abs(normal.x)>.5f ? a.z : a.x));
                float left = Mathf.Max(0,middle-door.width*.5f);
                float right = Mathf.Min(length,middle+door.width*.5f);
                var l = Vector3.Lerp(a,d,left/length);
                var r = Vector3.Lerp(a,d,right/length);
                if (left>.001f) Wall(a,l,Base,Base,Normal(i),normal,u);
                Wall(l,r,Base,Base,normal,normal,u+left,false);
                if (right<length-.001f) Wall(r,d,Base,Base,normal,Normal(j),u+right);
            }
            u += length;
        }
        if (name=="Wellspring" || name=="Crown")
        {
            Circlet(center,2.62f,0,1);
            Circlet(center,2.93f,12,4);
        }
        Finish(name);
    }

    readonly struct Section
    {
        public readonly Vector3 l, r, side;
        public readonly Vector3 miter;
        public readonly float bottom;
        public Section(Vector3 point, Vector3 half, float bottom=Base, Vector3 miter=default)
        {
            l = point-half;
            r = point+half;
            side = half.normalized;
            this.bottom = bottom;
            this.miter = miter;
        }
    }

    // Sweep the same section along straight runs, circular banks and the
    // soffit of each bridge. The upper walk and the vault are both solid.
    void Span(Section a, Section b, float distance, bool arch=false)
    {
        Top(a.l,b.l,b.r,a.r);
        Wall(a.l,b.l,a.bottom,b.bottom,a.miter-a.side,b.miter-b.side,distance,true,arch);
        float u = distance+Flat(b.r-a.r).magnitude;
        Wall(b.r,a.r,b.bottom,a.bottom,b.miter+b.side,a.miter+a.side,-u,true,arch);
        if (arch)
            Top(At(a.l,a.bottom),At(a.r,a.bottom),At(b.r,b.bottom),At(b.l,b.bottom));
    }

    void End(Section s, bool start)
    {
        Vector3 along = start ? s.side : -s.side;
        Wall(start ? s.r : s.l,start ? s.l : s.r,s.bottom,s.bottom,s.miter+along,s.miter-along);
    }

    void Run(string name, Vector3 a, Vector3 b, float width, int steps=0, float landing=0)
    {
        var axis = Flat(b-a).normalized;
        var side = Vector3.Cross(Vector3.up,axis);
        float length = Flat(b-a).magnitude;
        Section Row(float t, float y) =>
            new Section(At(Vector3.Lerp(a,b,t/length),y),side*(.5f*width));
        var last = Row(0,a.y);
        if (steps==0)
        {
            // Taper the rim only at the very foot of an incline.
            int count = Mathf.Max(1,Mathf.CeilToInt(Mathf.Abs(a.y-b.y)/.36f));
            for (int i=1;i<=count;i++)
            {
                float t = (float)i/count;
                var next = Row(t*length,Mathf.Lerp(a.y,b.y,t));
                Span(last,next,(i-1)*length/count);
                last = next;
            }
        }
        else
        {
            float at = 0;
            for (int i=0;i<steps;i++)
            {
                float next = (i+1)*(length-landing)/steps+((i+1)*2>=steps ? landing : 0);
                float y = Mathf.Lerp(a.y,b.y,(i+1f)/steps);
                var nose = Row(at,y);
                // True treads, including the deep landing at mid-flight.
                // A short bevel catches the light along each leading edge.
                Face(hull,faces,nose.r,last.r,last.l,nose.l);
                var l = nose.l+axis*.032f;
                var r = nose.r+axis*.032f;
                var sl = nose.l-Vector3.up*.032f;
                var sr = nose.r-Vector3.up*.032f;
                Draw(r,sr,sl,l,1.18f,.64f,0,width);
                Draw(sr,last.r,last.l,sl,.02f,-.23f,0,width);
                var step = Row(next,y);
                var lip = axis*.036f;
                Draw(l,l+lip,r+lip,r,.48f,.48f);
                Draw(l+lip,step.l,step.r,r+lip);
                Face(hull,faces,nose.l,step.l,step.r,nose.r);
                Wall(nose.l,step.l,Base,Base,-side,-side,at);
                Wall(step.r,nose.r,Base,Base,side,side,-next);
                last = step;
                at = next;
            }
        }
        Finish(name);
    }

    void Bend(string name, Vector3 center, float radius, float width, float from, float to,
              float start, float end, bool capStart=false, bool capEnd=false)
    {
        int count = Mathf.CeilToInt(Mathf.Abs(to-from)/4);
        Section Row(float t)
        {
            var dir = Radial(Mathf.Lerp(from,to,t));
            var side = dir*Mathf.Sign(to-from);
            var tangent = Vector3.Cross(side,Vector3.up);
            var miter = t==0 && capStart ? -tangent : t==1 && capEnd ? tangent : Vector3.zero;
            return new Section(At(center+dir*radius,Mathf.Lerp(start,end,t)),side*(.5f*width),Base,miter);
        }
        var last = Row(0);
        if (capStart) End(last,true);
        float u = 0;
        for (int i=1;i<=count;i++)
        {
            var next = Row((float)i/count);
            Span(last,next,u);
            u += Flat(next.l-last.l).magnitude;
            last = next;
        }
        if (capEnd) End(last,false);
        Finish(name);
    }

    void Bridge(string name, Vector3 a, Vector3 b, float width)
    {
        Vector3 half = Vector3.Cross(Vector3.up,b-a).normalized*(.5f*width);
        Section Row(float t)
        {
            float arc = t*Mathf.PI;
            float soffit = a.y-2.16f+1.47f*Mathf.Sin(arc);
            return new Section(Vector3.Lerp(a,b,.5f-.5f*Mathf.Cos(arc)),half,soffit);
        }
        var last = Row(0);
        float u = 0;
        for (int i=1;i<=28;i++)
        {
            var next = Row(i/28f);
            Span(last,next,u,true);
            u += Flat(next.l-last.l).magnitude;
            last = next;
        }
        Finish(name);
    }

    // Concentric joints and four openings in the floor mark the meeting point.
    void Circlet(Vector3 center, float radius, float opening, int number)
    {
        for (int k=0;k<number;k++)
        {
            var prev = Radial(360f*k/number+opening);
            for (int i=1;i<=72/number;i++)
            {
                var next = Radial(360f*k/number+opening+(360f/number-2*opening)*i/(72/number));
                void Ring(float r0, float h0, float r1, float h1, float light)
                {
                    var a = center+Vector3.up*h0; var b = center+Vector3.up*h1;
                    Draw(a+prev*r0,a+next*r0,b+next*r1,b+prev*r1,light,light);
                }
                Ring(radius-.103f,.002f,radius-.079f,.02f,-.32f);
                Ring(radius-.079f,.02f,radius+.02f,.02f,.5f);
                Ring(radius+.02f,.02f,radius+.05f,.002f,.98f);
                prev = next;
            }
        }
    }

    void Hub()
    {
        Area("01 - Spring court");
        Terrace("Wellspring",-5.2f,5.2f,-5.2f,5.2f,0,2.4f,2.4f,
                ('N',0,5.6f),('E',0,5.6f),('S',0,5.6f),('W',0,5.6f));
        Run("Grand stair",P(0,5.2f),P(0,12.4f,High),5.6f,12,1.2f);
        Run("West incline",P(-5.2f,0),P(-15.6f,0,High),5.6f);
        Run("East slipway",P(5.2f,0),P(12.4f,0,Low),5.6f);
        Run("South chute",P(0,-10,Low),P(0,-5.2f),5.6f);
        Bend("Lower fan",Vector3.zero,8.46f,2.8f,26,64,.78f,.78f,true,true);
        Bend("Upper fan",Vector3.zero,11.26f,2.8f,21,61,1.56f,1.56f,true,true);
    }

    void Viaduct()
    {
        Area("02 - Twin gates");
        Terrace("Crossing",-4.6f,4.6f,12.4f,18.4f,High,0,0,
                ('N',0,5.6f),('E',15.4f,6),('S',0,5.6f),('W',15.4f,6));
        Bridge("West gate",P(-13.8f,15.4f,High),P(-4.6f,15.4f,High),6);
        Bridge("East gate",P(4.6f,15.4f,High),P(13.8f,15.4f,High),6);
        Terrace("West turn",-22.6f,-13.8f,12.4f,18.4f,High,0,0,
                ('N',-18.4f,5.6f),('E',15.4f,6),('S',-18.4f,3.2f));
        Terrace("East turn",13.8f,24.6f,12.4f,18.4f,High,0,0,
                ('N',18.4f,5.6f),('W',15.4f,6),('S',21.8f,5.6f));
    }

    void Banks()
    {
        Area("03 - Outer bends");
        Terrace("Upper quay",-21.2f,-15.6f,-2.8f,2.8f,High,0,0,
                ('N',-18.4f,3.2f),('E',0,5.6f),('S',-18.4f,5.6f));
        Bridge("Needle bridge",P(-18.4f,2.8f,High),P(-18.4f,12.4f,High),3.2f);
        Bend("West sweep",P(-8,-2.8f),10.4f,5.6f,180,270,High,0);
        Run("Return steps",P(-2.48f,-13.2f,Low),P(-8,-13.2f),5.6f,12);
        Bend("East sweep",P(14,7.8f),7.8f,5.6f,-90,0,Low,.9f);
        Run("East approach",P(21.8f,7.8f,.9f),P(21.8f,12.4f,High),5.6f);
    }

    void Summit()
    {
        Area("04 - Crown walk");
        Run("Summit incline",P(0,18.4f,High),P(0,25.6f,Crest),5.6f);
        Terrace("Crown",-4.6f,4.6f,25.6f,33.4f,Crest,1.2f,3.2f,('S',0,5.6f),('W',28.6f,3.2f));
        Run("North stair",P(-18.4f,18.4f,High),P(-18.4f,25.6f,Crest),5.6f,12,1.2f);
        Terrace("High west landing",-22.6f,-14,25.6f,32.2f,Crest,.9f,1.9f,('S',-18.4f,5.6f),('E',28.6f,3.2f));
        Bridge("Spine",P(-14,28.6f,Crest),P(-4.6f,28.6f,Crest),3.2f);
        Run("Ridge ramp",P(18.4f,18.4f,High),P(18.4f,25.6f,Crest),5.6f);
        Terrace("Leap overlook",8.2f,22.6f,25.6f,32.2f,Crest,.9f,3.1f,('S',18.4f,5.6f));
    }

    void LowerCourt()
    {
        Area("05 - Tidal basin");
        Swell();
        // Splayed stair with a square back to meet the south gallery.
        const int sectors = 26;
        var center = P(0,-12.8f);
        for (int j=0;j<sectors;j++)
        {
            Vector3 a = Radial(231+78f*j/sectors);
            Vector3 b = Radial(231+78f*(j+1)/sectors);
            for (int i=0;i<12;i++)
            {
                float y = Low+(i+1)*.2f;
                float r = 6.8f+.5f*i;
                var p = At(center+a*r,y);
                var q = At(center+b*r,y);
                var l = TopOfStair(p,a,i);
                var m = TopOfStair(q,b,i);
                var down = Vector3.down*.2f;
                Face(hull,faces,p,p+down,q+down,q);
                Draw(p,p+down,q+down,q,.36f,-.23f,j*r*.05236f,(j+1)*r*.05236f);
                Face(hull,faces,p,q,m,l);
                Draw(p,q,q+b*.07f,p+a*.07f,.67f,.67f);
                Draw(p+a*.07f,q+b*.07f,m,l);
                if (j==0) Wall(l,p,Base,Base,Out(l,p),Out(l,p));
                if (j==sectors-1) Wall(q,m,Base,Base,Out(q,m),Out(q,m));
            }
        }
        Finish("Fan stair");

        Terrace("South quay",12.6f,22.6f,-22,-16,0,1.1f,1.1f,('N',17.6f,6));
        Run("Basin stair",P(17.6f,-10,Low),P(17.6f,-16),6,12);
        Terrace("Lower ledge",6.2f,9.4f,-20.2f,-15.2f,-1.58f,.8f,.8f,('E',-17.7f,5));
        Terrace("Middle ledge",9.4f,12.6f,-21.4f,-15.6f,-.78f,.8f,.8f,('E',-18.5f,6));
    }

    // A pair of broad swells rises from the paving. The two crests lean
    // in opposite directions, so crossing sideways also changes the grade.
    void Swell()
    {
        const int nx=56, nz=20;
        Vector3 Point(int i, int j)
        {
            float u = (float)i/nx, v = (float)j/nz;
            float t = 2*Mathf.PI*u;
            float crest = Mathf.Sin(t);
            float section = Mathf.Sin(Mathf.PI*v);
            float rise = crest*crest*(1.34f+.28f*crest);
            float bend = .22f*crest*Mathf.Sin((2*v-1)*Mathf.PI);
            return P(-24+16*u,-24+7*v,Low-.013f+rise*section*section*(1+bend));
        }
        for (int i=0;i<=nx;i++)
            for (int j=0;j<=nz;j++)
            {
                Vector3 p = Point(i,j);
                vertices.Add(p);
                hull.Add(p);
                uv.Add(new Vector2(0,2));
                if (i==nx || j==nz) continue;
                int a = i*(nz+1)+j, b = a+nz+1;
                triangles.Add(a); triangles.Add(a+1); triangles.Add(b+1);
                triangles.Add(a); triangles.Add(b+1); triangles.Add(b);
            }
        faces.AddRange(triangles);
        Finish("Rolling shallows");
    }

    static Vector3 TopOfStair(Vector3 p, Vector3 dir, int step)
    {
        float run = step==11 ? (-25.8f-p.z)/dir.z : .5f;
        return p+dir*run;
    }

    // The return circuit dips to the basin on both sides and behind
    // the crown. Its outer parapet makes the limit physical and visible.
    void Rim()
    {
        Area("06 - Breakwater");
        const float radius = 11.6f;
        const float halfWidth = 2.2f;
        Section last = default;
        float distance = 0;
        bool first = true;
        void Station(Vector3 p, Vector3 outside)
        {
            var s = new Section(p,-outside*halfWidth);
            if (!first)
            {
                float span = Flat(s.r-last.r).magnitude;
                if (s.l.y>Low+.001f || last.l.y>Low+.001f)
                {
                    Top(last.l,s.l,s.r,last.r);
                    Wall(s.r,last.r,Base,Base,s.side,last.side,-distance-span);
                }
                Parapet(last,s,distance);
                distance += span;
            }
            first = false;
            last = s;
        }
        void Turn(Vector3 center, float from, float y)
        {
            for (int i=1;i<=24;i++)
            {
                var dir = Radial(from-90f*i/24);
                Station(At(center+radius*dir,y),dir);
            }
        }
        void To(Vector3 end, Vector3 normal)
        {
            var p = (last.l+last.r)*.5f;
            int n = Mathf.Max(1,Mathf.CeilToInt(Mathf.Abs(end.y-p.y)/.45f));
            for (int i=1;i<=n;i++) Station(Vector3.Lerp(p,end,(float)i/n),normal);
        }
        Station(P(-18.4f,-28),Vector3.back);
        Turn(P(-18.4f,-16.4f),-90,0);
        To(P(-30,-9.2f,Low),Vector3.left);
        To(P(-30,-4,Low),Vector3.left);
        To(P(-30,8,High),Vector3.left);
        To(P(-30,19,High),Vector3.left);
        To(P(-30,28.4f,3.6f),Vector3.left);
        Turn(P(-18.4f,28.4f),180,3.6f);
        To(P(-3.6f,40,Low),Vector3.forward);
        To(P(3.6f,40,Low),Vector3.forward);
        To(P(18.4f,40,3.6f),Vector3.forward);
        Turn(P(18.4f,28.4f),90,3.6f);
        To(P(30,19,High),Vector3.right);
        To(P(30,12.4f,High),Vector3.right);
        To(P(30,-2,Low),Vector3.right);
        To(P(30,-9.2f,Low),Vector3.right);
        To(P(30,-16.4f),Vector3.right);
        Turn(P(18.4f,-16.4f),0,0);
        To(P(-18.4f,-28),Vector3.back);
        Finish("Encircling walk");
    }

    void Parapet(Section a, Section b, float u)
    {
        Vector3 Inside(Section row)
        {
            float seaWall = Mathf.SmoothStep(2.65f,7.1f,(row.l.z+17)/43);
            return At(row.l,Mathf.Max(row.l.y+2.84f,seaWall));
        }
        var p = Inside(a); var q = Inside(b);
        var r = p-1.38f*a.side; var s = q-1.38f*b.side;
        Top(r,s,q,p);
        Wall(q,p,b.l.y,a.l.y,b.side,a.side,-u-Flat(q-p).magnitude);
        Wall(r,s,Base,Base,-a.side,-b.side,u);
        // Diminish the light on the unplayable ground beyond the seawall.
        var o = P(0,6,Low+.024f);
        var nearA = At(r,o.y)+a.side*.08f;
        var nearB = At(s,o.y)+b.side*.08f;
        Draw(nearA,o+6*(nearA-o),o+6*(nearB-o),nearB,-.77f,-.91f);
    }
}
