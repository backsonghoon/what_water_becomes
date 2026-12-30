// Run with Unity Pipeline: script run --file Tools/Level/BuildTideCourt.cs --entry BuildTideCourt.Main
// Rebuild the catchment in the saved scene. Coordinates here are in the initial
// camera's horizontal frame. +Z is upstream from the starting pool.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WhatWaterBecomes;
using static UnityEngine.Mathf;

public sealed class BuildTideCourt
{
    const string ScenePath = "Assets/Game/Scenes/InGameScene.unity";
    const string Library = "Assets/Game/Models/TideCourt.asset";
    const string Materials = "Assets/Game/Materials/";
    const float Step = .75f;
    const int HalfX = 256, HalfZ = 318, Width = 2*HalfX+1;
    const float Stage = WaterPlayer.BasinDepth;
    const string GridPath = "Assets/iPoly3D/Prototype Textures/Textures/Grey/g1630.png";

    readonly System.Random dice = new System.Random(301217);
    readonly Dictionary<string,Mesh> meshes = new Dictionary<string,Mesh>();
    readonly HashSet<Mesh> used = new HashSet<Mesh>();
    readonly int[] indices = new int[Width*(HalfZ*2+1)];
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Vector3> normals = new List<Vector3>();
    readonly List<Color32> colors = new List<Color32>();
    readonly List<Vector4> detail = new List<Vector4>();
    readonly List<int> faces = new List<int>();
    readonly Sample[] points = new Sample[Width*(HalfZ*2+1)];
    Transform root, land;
    Material grid, river, foam;
    int count;

    static int Id(int x,int z) => (z+HalfZ)*Width+x+HalfX;
    float Range(float a,float b) => Lerp(a,b,(float)dice.NextDouble());
    static float Ease(float a,float b,float t) => SmoothStep(0,1,InverseLerp(a,b,t));
    static float N(float x,float z,float f) => 2*PerlinNoise(x*f+448.8f,z*f+731.07f)-1;
    static float Basin(float x,float z,float w,float h) =>
        (Sqrt(x*x/(w*w)+z*z/(h*h))-1)*Min(w,h);
    static Vector3 V(float x,float z,float h=0) => new Vector3(x,h,z);
    struct Sample
    {
        public float height,stage,margin,turbulence,width;
        public Vector2 flow;
        public Vector3 normal;
        public float Depth => stage-height;
    }

    // A knot gives east, north, half-width and elevation above the starting
    // pool. Heights run downstream along each curve, even when a bend doubles
    // back towards the north. Tributaries end on a knot of the parent stream.
    readonly struct Reach
    {
        public readonly Vector2 a,delta,tangent,mid;
        public readonly float length,inverse,width,change,rise,flare;
        public Reach(Vector4 p,Vector4 q)
        {
            a=new Vector2(p.x,p.y);
            delta=new Vector2(q.x,q.y)-a;
            length=delta.magnitude;
            inverse=1/Max(.00001f,delta.sqrMagnitude);
            tangent=delta/length;
            mid=a+delta*.5f;
            width=p.z;
            change=q.z-p.z;
            rise=.5f*(p.w+q.w);
            flare=.29f*Ease(7,13,(p.z+q.z)*.5f);
        }
    }

    readonly List<Reach>[] rows=new List<Reach>[2*HalfZ+1];
    const float Influence=92;

    void Course(params Vector4[] knots)
    {
        for (int i=1;i<knots.Length;i++)
        {
            Vector4 a=knots[Max(0,i-2)],b=knots[i-1],c=knots[i],d=knots[Min(knots.Length-1,i+1)];
            int n=Max(5,CeilToInt((c-b).magnitude/1.8f));
            var p=b;
            for (int j=1;j<=n;j++)
            {
                float t=(float)j/n;
                var q=b+.5f*t*((c-a)+t*((2*a-5*b+4*c-d)+t*(3*(b-c)+d-a)));
                q.z=Max(3.15f,q.z);
                // A monotone vertical profile keeps the lips above the pools.
                q.w=Lerp(b.w,c.w,Lerp(t,SmoothStep(0,1,t),.81f));
                var reach=new Reach(p,q);
                int lo=Max(0,FloorToInt((reach.mid.y-Influence)/Step)+HalfZ);
                int hi=Min(2*HalfZ,CeilToInt((reach.mid.y+Influence)/Step)+HalfZ);
                for (int z=lo;z<=hi;z++) rows[z].Add(reach);
                p=q;
            }
        }
    }

    void Channels()
    {
        for (int i=0;i<rows.Length;i++) rows[i]=new List<Reach>();
        Vector4 west=new(-61,125,12,16.2f), east=new(39,82,12.5f,7.9f);
        Vector4 notch=new(-36,-39,8,-1.8f), bend=new(41,-88,10,-3.6f);
        Vector4 fork=new(-50,-111,11,-4.85f), lake=new(56,-184,13,-6.4f);
        Course(new(83,247,4,36),new(64,219,5,32),new(69,201,11,30),new(48,182,4,29.4f),
               new(20,191,6,24.4f),new(-6,189,11,23.5f),new(-28,162,4,22.8f),
               new(-60,150,6,18.4f),west,new(-32,106,4,15.6f),new(-5,117,8,11.8f),
               new(21,109,5,11.5f),east,new(21,61,4,7),new(-9,64,5,3.8f),
               new(-29,47,10,3.5f),new(-26,29,4,3.05f),new(-8,17,4,2.52f),
               new(-3,7,5.2f,.08f),new(1.35f,0,14,0),new(-3,-9,10.5f,0),new(-19,-19,5,0),new(-24,-23,4,-.12f),new(-32,-31,4,-1.65f),
               notch,new(-15,-61,12,-1.9f),new(20,-54,5,-2.2f),new(34,-57,4,-2.27f),new(44,-68,6,-3.45f),
               bend,new(11,-103,6,-3.7f),new(-3,-97,4,-3.83f),new(-13,-92,4,-4.75f),fork,
               new(-48,-136,5,-5.12f),new(-14,-151,11,-5.23f),new(28,-139,5,-5.35f),
               new(60,-152,4,-5.47f),new(63,-163,4,-6.3f),lake,new(18,-206,6,-6.5f),new(6,-204,4,-6.56f),new(-9,-197,9,-7.35f),
               new(-39,-215,5,-7.41f),new(-34,-245,7,-7.56f));

        Course(new(-202,204,4,35),new(-165,208,9,31),new(-142,186,4,30.7f),
               new(-150,165,5,27),new(-124,143,10,25),new(-98,158,4,23.15f),
               new(-80,147,3.7f,19.85f),west);
        Course(new(203,186,4,33),new(165,166,5,27),new(141,179,10,25.8f),
               new(115,155,4,25),new(119,126,5,19.5f),new(145,105,9,18.3f),
               new(129,81,4,17.9f),new(95,94,7,12.4f),new(75,76,4,11.8f),east);
        Course(new(-205,54,3.8f,23),new(-169,38,6,19),new(-145,55,4,18),
               new(-113,51,8,13),new(-105,26,4,12.8f),new(-125,2,5,8.6f),
               new(-98,-14,10,6.4f),new(-68,1,4,5.15f),new(-53,-13,5,1.52f),notch);
        Course(new(164,29,8,18),new(136,18,4,15),new(131,-8,6,11),
               new(151,-31,10,10),new(123,-51,4,9.3f),new(101,-44,5,5.1f),
               new(81,-64,3.5f,3.9f),new(78,-93,6,-1.2f),bend);
        Course(new(-154,-247,4,16),new(-170,-207,6,11),new(-133,-182,4,10.3f),
               new(-122,-153,9,5.2f),new(-142,-124,5,4.9f),new(-122,-97,4,1.7f),
               new(-91,-115,7,-3.1f),fork);
        Course(new(202,-121,4,14),new(167,-139,5,9.1f),new(130,-122,8,8.4f),
               new(115,-150,4,4.3f),new(138,-175,4,3.9f),new(122,-201,9,-.7f),
               new(86,-206,4,-2.2f),lake);
    }

    Sample Shape(float x,float z)
    {
        float a=N(x,z,.028f),b=N(x,z,.079f),c=N(x,z,.17f);
        float outer=Ease(14,36,Sqrt(x*x+z*z));
        var site=new Vector2(x,z);
        var point=site+outer*new Vector2(4.6f*a+1.1f*b,3.9f*N(x+37,z,.032f));
        float margin=64,width=4;
        float neck=.69f+.13f*N(x+73,z,.038f);
        float sum=0,level=0;
        var direction=Vector2.zero;
        foreach (var r in rows[RoundToInt(z/Step)+HalfZ])
        {
            float east=x-r.mid.x,north=z-r.mid.y;
            float sq=east*east+north*north;
            if (sq>=Influence*Influence) continue;
            // Integrate over short arcs, not the nearest vertex. This blends
            // both elevation and current continuously across a confluence.
            float k=(1-sq/(Influence*Influence))/(28+sq);
            float weight=k*k*k*r.length;
            sum+=weight;
            level+=r.rise*weight;
            direction.x+=r.tangent.x*weight;
            direction.y+=r.tangent.y*weight;

            if (sq>(margin+22)*(margin+22)) continue;
            float dx=point.x-r.a.x,dz=point.y-r.a.y;
            float t=Clamp01((dx*r.delta.x+dz*r.delta.y)*r.inverse);
            float w=r.width+r.change*t;
            w+=outer*(Max(2.83f,w*(neck+r.flare))-w);
            dx-=t*r.delta.x; dz-=t*r.delta.y;
            float distance=dx*dx+dz*dz;
            if (margin+w<=0 || distance>=(margin+w)*(margin+w)) continue;
            margin=Sqrt(distance)-w;
            width=w;
        }
        if (sum<=0) throw new Exception($"No catchment at {site}");
        level/=sum;
        direction=(direction/sum).normalized;
        // Keep a quiet strand and a level bed at the starting pool.
        float beach=Ease(-9,-1,x)*(1-Ease(15,36,x))*(1-Ease(4,13,Abs(z)));
        level*=1-beach;
        float shore=margin+(.64f*b+.27f*c)*(1-beach)+outer*(1.73f*N(x+19,z,.064f)+.78f*b);
        // A spur on the left frames the first chute from the starting pool.
        shore=Max(shore,-Basin(x+15,z-1.8f,8.3f,6.7f)+.77f*a+.59f*b);
        // Shoals part the current at the widest bends.
        shore=Max(shore,-Basin(x-8.9f,z-5.6f,2.75f,2.3f)+.45f*b);
        shore=Max(shore,-Basin(x+60,z-125,3.4f,6.3f)+.62f*b);
        shore=Max(shore,-Basin(x-39,z-85,5.1f,3.4f)+.59f*a);
        shore=Max(shore,-Basin(x+14,z+62,4.6f,2.9f)+.58f*c);
        shore=Max(shore,-Basin(x-52,z+185,3.8f,6.3f)+.48f*b);
        return new Sample { stage=Stage+level,margin=shore,flow=direction,width=width };
    }

    float Level(int x,int z) => points[Id(Clamp(x,-HalfX,HalfX),Clamp(z,-HalfZ,HalfZ))].stage;

    Sample Profile(int i,int j,Sample s)
    {
        float x=i*Step,z=j*Step,d=s.margin;
        float a=N(x,z,.028f),b=N(x,z,.079f),c=N(x,z,.17f);
        if (d<=1.6f)
        {
            var downhill=new Vector2(Level(i-1,j)-Level(i+1,j),Level(i,j-1)-Level(i,j+1))/(2*Step);
            float rapid=Ease(.027f,.188f,downhill.magnitude);
            float channel=Ease(0,3.8f,-d);
            float speed=(Lerp(1.04f,.19f,Ease(4,13,s.width))+.72f*rapid)*(.53f+.47f*channel);
            var current=Vector2.Lerp(s.flow,downhill.normalized,.67f*rapid);
            s.flow=(current+new Vector2(b,c)*.064f).normalized*speed;
            s.turbulence=rapid*(.31f+.34f*channel)*(.81f+.19f*Sin(.72f*z+1.84f*a));
        }
        if (d<=0)
        {
            float depth=(Stage+.032f*a+.018f*b+.008f*c-.027f*s.turbulence)*Ease(0,1.82f,-d);
            s.height=s.stage-Lerp(Stage,depth,Ease(2.8f,5,Sqrt(x*x+z*z)));
            return s;
        }

        // Warped ridges cross the channel at different angles. Throat width,
        // exposed slopes and crest height vary independently on either bank.
        float u=x+13*N(x+54,z,.013f),v=z+16*N(x,z+23,.011f);
        float mass=N(u+52,v-21,.011f);
        float fold=N(u-12,v+18,.021f);
        float crest=1-Abs(N(u+z*.35f,v-x*.3f,.024f));
        float spur=Ease(.25f,1,crest)*(.65f+.35f*N(u,v,.045f));
        float apron=2+7*Ease(-.51f,.61f,fold);
        float side=Ease(apron,30+10*mass,d);
        float heights=10+9*mass+4*fold+7*spur+2*a;
        float spine=Ease(14,68,d)*(14+9*N(u,v,.008f)+7*spur);
        float edge=Max(Abs(x)-HalfX*Step,Abs(z)-HalfZ*Step);
        float rim=Ease(-49,1,edge)*Ease(2,32,d)*(12+5.6f*a+4*fold);
        float bank=Min(d,8)*(.21f+.13f*a)+.58f*b*Ease(1,10,d);
        float headland=1-Ease(-6,6,Basin(x+18,z-4,9,10));
        float overlook=1-Ease(-5,10,Basin(x-10,z-25,11,7));
        float ground=bank+heights*side+spine+rim+
            (8*headland+7*overlook)*Ease(0,10,d)*(.97f+.23f*a);
        // A continuous ramp from the first pool to the small catch basin.
        float ramp=Ease(4,21,x)*(1-Ease(49,73,x))*(1-Ease(20,39,Abs(z)));
        float shelf=.181f*d+.005f*d*d+.36f*a*Ease(1,9,d);
        shelf=Lerp(shelf,7.6f+.15f*(x-39)+.125f*(z-9)-s.stage,Ease(28,39,x)*Ease(0,9,z));
        s.height=s.stage+Max(.105f*Min(d,6),Lerp(ground,shelf,ramp));
        return s;
    }

    public static string Main()
    {
        var scene=SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=ScenePath || scene.isDirty ||
            SceneManager.sceneCount!=1) throw new InvalidOperationException("Open only the saved InGameScene in Edit Mode.");
        var b=new BuildTideCourt();
        b.Build(scene);
        return $"{b.count} river samples, {b.used.Count} meshes.";
    }

    static Transform Child(Transform parent,string name)
    {
        var item=parent.Find(name);
        if (item) return item;
        item=new GameObject(name).transform;
        item.SetParent(parent,false);
        return item;
    }

    static T Get<T>(Transform item) where T : Component =>
        item.TryGetComponent<T>(out var c) ? c : item.gameObject.AddComponent<T>();

    static Material FinishMaterial(string name,string shader)
    {
        string path=Materials+name+".mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        var program=Shader.Find("What Water Becomes/"+shader);
        if (!program || ShaderUtil.ShaderHasError(program))
            throw new Exception($"Check shader {shader} before building the scene");
        if (!material)
        {
            material=new Material(program);
            AssetDatabase.CreateAsset(material,path);
        }
        material.shader=program;
        if (name=="PrototypeFloor" || name=="ShallowBasin")
        {
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(GridPath);
            if (!texture) throw new Exception("Missing prototype grid "+GridPath);
            string map=name=="PrototypeFloor" ? "_BaseMap":"_WaterDetail";
            material.SetTexture(map,texture);
            material.SetTextureScale(map,Vector2.one/(2*2.6f));
        }
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    void Build(Scene scene)
    {
        root=GameObject.Find("Tide Court").transform;
        foreach (var m in AssetDatabase.LoadAllAssetsAtPath(Library).OfType<Mesh>()) meshes.Add(m.name,m);
        grid=FinishMaterial("PrototypeFloor","Prototype Floor");
        river=FinishMaterial("ShallowBasin","Shallow Basin");
        foam=FinishMaterial("RiverFoam","River Foam");
        var actor=GameObject.Find("JJudy").GetComponent<WaterPlayer>();
        if (!actor) throw new Exception("Player required");

        Channels();
        SampleLand();
        land=Child(root,"01 - Watershed");
        BuildLand();
        Fill(actor);
        // Remove only the previous generator's foliage, including its
        // embedded meshes. Keep the prototype pack and source materials.
        var fringe=root.Find("02 - Shore grass");
        if (fringe)
        {
            UnityEngine.Object.DestroyImmediate(fringe.gameObject);
            foreach (var old in meshes.Values)
                if (old.name.StartsWith("Sedges ",StringComparison.Ordinal) && !used.Contains(old))
                    AssetDatabase.RemoveObjectFromAsset(old);
        }
        Physics.SyncTransforms();
        foreach (var m in used) EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(Library));
        if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save InGameScene");
    }

    Mesh Save(string name,bool solid=false)
    {
        if (!meshes.TryGetValue(name,out var mesh))
        {
            mesh=new Mesh { name=name };
            AssetDatabase.AddObjectToAsset(mesh,Library);
            meshes.Add(name,mesh);
        }
        used.Add(mesh);
        mesh.Clear(false);
        mesh.indexFormat=vertices.Count>65534 ? IndexFormat.UInt32:IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetTriangles(faces,0);
        if (colors.Count>0) mesh.SetColors(colors);
        if (detail.Count>0) mesh.SetUVs(0,detail);
        if (normals.Count>0) mesh.SetNormals(normals);
        else mesh.RecalculateNormals();
        vertices.Clear(); faces.Clear(); colors.Clear(); normals.Clear(); detail.Clear();
        using var settings=new SerializedObject(mesh);
        settings.FindProperty("m_PreBakeTriangleCollisionMesh").boolValue=solid;
        settings.ApplyModifiedPropertiesWithoutUndo();
        return mesh;
    }

    static MeshRenderer Render(Transform parent,Mesh mesh,Material material,bool shadows=true)
    {
        Get<MeshFilter>(parent).sharedMesh=mesh;
        var renderer=Get<MeshRenderer>(parent);
        renderer.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;
        renderer.sharedMaterial=material;
        return renderer;
    }

    static void Collider(Transform item,Mesh mesh)
    {
        var col=Get<MeshCollider>(item);
        col.sharedMesh=null;
        col.sharedMesh=mesh;
    }

    void Quad(int a,int b,int c,int d)
    {
        faces.Add(a); faces.Add(b); faces.Add(d);
        faces.Add(d); faces.Add(b); faces.Add(c);
    }

    void SampleLand()
    {
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++) points[Id(x,z)]=Shape(x*Step,z*Step);
        SmoothShore();
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++) points[Id(x,z)]=Profile(x,z,points[Id(x,z)]);
        LimitGrade();
        RoundSpurs(16);
        SculptHighlands();
        LimitGrade();
        RoundSpurs(7);
        // A smaller catch basin beside the starting pool retains poured water.
        Hollow(39,9,6.65f,3.65f,.19f);
        LimitGrade();
        float Y(int x,int z)=>points[Id(Clamp(x,-HalfX,HalfX),Clamp(z,-HalfZ,HalfZ))].height;
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++)
            points[Id(x,z)].normal=new Vector3(Y(x-1,z)-Y(x+1,z),2*Step,Y(x,z-1)-Y(x,z+1)).normalized;
    }

    // Pick high points and sheltered saddles from the actual watershed.
    // The seed only affects the bake. Reopening the scene never rerolls it.
    void SculptHighlands()
    {
        var sites=new List<Vector2>();
        for (int index=0;index<44;index++)
        {
            bool hollow=index%2==1;
            int x=0,z=0;
            float best=float.NegativeInfinity;
            for (int trial=0;trial<320;trial++)
            {
                int i=dice.Next(32,2*HalfX-32)-HalfX;
                int j=dice.Next(32,2*HalfZ-32)-HalfZ;
                var p=points[Id(i,j)];
                var site=new Vector2(i*Step,j*Step);
                if (p.margin<19 || site.sqrMagnitude<48*48 || p.height-p.stage<9 ||
                    sites.Any(other=>(site-other).sqrMagnitude<43*43)) continue;
                float ridge=p.height-.25f*(points[Id(i-12,j)].height+points[Id(i+12,j)].height+
                                            points[Id(i,j-12)].height+points[Id(i,j+12)].height);
                float score=(hollow ? -ridge:ridge)+.11f*(p.height-p.stage)+Range(-.62f,.62f);
                if (score<=best) continue;
                best=score;
                x=i; z=j;
            }
            if (float.IsNegativeInfinity(best)) continue;
            sites.Add(new Vector2(x*Step,z*Step));
            var center=points[Id(x,z)];
            float rx=Range(6.8f,10.8f),rz=Range(6.2f,10.2f);
            float angle=Range(0,PI),co=Cos(angle),si=Sin(angle);
            float cut=hollow ? Range(2.2f,3.9f):0;
            float y=center.height-(hollow ? .55f*cut:2.65f);
            int span=CeilToInt(2.2f*Max(rx,rz)/Step);
            for (int j=-span;j<=span;j++)
            for (int i=-span;i<=span;i++)
            {
                ref var p=ref points[Id(x+i,z+j)];
                if (p.margin<5) continue;
                float u=(co*i-si*j)*Step/rx,v=(si*i+co*j)*Step/rz;
                float r=Sqrt(u*u+v*v);
                r*=1+.17f*N((x+i)*Step,(z+j)*Step,.071f);
                float target=y+cut*Ease(.05f,1.1f,r)+.11f*u+.065f*v;
                float weight=(1-Ease(.9f,1.93f,r))*Ease(5,12,p.margin);
                p.height=Lerp(p.height,Max(p.stage+.3f,target),weight);
            }
        }
    }

    void Hollow(float cx,float cz,float baseY,float scale,float tilt)
    {
        int span=CeilToInt(2.3f*scale/Step);
        int i=RoundToInt(cx/Step),j=RoundToInt(cz/Step);
        for (int z=j-span;z<=j+span;z++)
        for (int x=i-span;x<=i+span;x++)
        {
            float u=(x*Step-cx)/scale,v=(z*Step-cz)/scale;
            float r=Sqrt(u*u+v*v);
            r+=(.12f*u*v+.08f*v*Sin(u*3.8f))*(1-Ease(1.2f,2.17f,r));
            if (r>=2.3f) continue;
            ref var sample=ref points[Id(x,z)];
            if (sample.margin<1) continue;
            float bowl=baseY+Lerp(.25f*r*r,.52f,Ease(1.1f,1.63f,r))
                +(.66f+tilt*v)*Ease(.33f,1.24f,r);
            bowl=Max(sample.stage+.15f,bowl);
            sample.height=Lerp(bowl,sample.height,Ease(1.19f,2.3f,r));
        }
    }

    // Round the pointed seams where the nearest centreline changes.
    // Filter the shore *before* fitting both sides of the same profile.
    void SmoothShore()
    {
        var margin=new float[points.Length];
        for (int pass=0;pass<8;pass++)
        {
            for (int k=0;k<points.Length;k++) margin[k]=points[k].margin;
            for (int z=-HalfZ+1;z<HalfZ;z++)
            for (int x=-HalfX+1;x<HalfX;x++)
            {
                int k=Id(x,z);
                float weight=Lerp(.25f,.78f,Ease(15,39,Step*Sqrt(x*x+z*z)));
                float mean=.25f*(margin[k+1]+margin[k-1]+margin[k+Width]+margin[k-Width]);
                points[k].margin=Lerp(margin[k],mean,weight);
            }
        }
    }

    // Sweep from both ends so a low saddle can limit an entire steep face
    // in one pass. Stop at the strand to keep the submerged bed untouched.
    void LimitGrade()
    {
        for (int sign=-1;sign<=1;sign+=2)
        for (int row=-HalfZ+1;row<HalfZ;row++)
        for (int col=-HalfX+1;col<HalfX;col++)
        {
            int k=Id(col*sign,row*sign);
            ref var p=ref points[k];
            if (p.margin<.5f) continue;
            int previous=k-sign*Width;
            float edge=Min(points[k-sign].height,points[previous].height)+.96f*Step;
            float corner=Min(points[previous-1].height,points[previous+1].height)+1.36f*Step;
            p.height=Max(p.stage+.043f,Min(p.height,Min(edge,corner)));
        }
    }

    // Smooth the distance-field ridges and tributary joins without
    // lowering a bank below stage or closing a shallow inlet.
    void RoundSpurs(int iterations)
    {
        var height=new float[points.Length];
        var weights=new float[points.Length];
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++)
        {
            int k=Id(x,z);
            weights[k]=.85f*Ease(.48f,7,points[k].margin);
        }
        for (int pass=0;pass<iterations;pass++)
        {
            for (int k=0;k<points.Length;k++) height[k]=points[k].height;
            for (int k=0;k<points.Length;k++)
            {
                if (weights[k]==0) continue;
                float l=height[k%Width==0?k:k-1],r=height[k%Width==Width-1?k:k+1];
                float b=height[k<Width?k:k-Width],t=height[k>=height.Length-Width?k:k+Width];
                float mean=.25f*(l+r+b+t);
                points[k].height=Max(points[k].stage+.043f,Lerp(height[k],mean,weights[k]));
            }
        }
    }

    void BuildLand()
    {
        float Y(int x,int z)=>points[Id(Clamp(x,-HalfX,HalfX),Clamp(z,-HalfZ,HalfZ))].height;
        // Shared samples at patch borders keep both normals and collision continuous.
        const int nx=64,nz=53;
        for (int j=-HalfZ;j<HalfZ;j+=nz)
        for (int i=-HalfX;i<HalfX;i+=nx)
        {
            string key=i==-HalfX && j==-HalfZ ? "TideCourt" : $"Ridge {i} {j}";
            var item=Child(land,key);
            for (int z=j;z<=j+nz;z++)
            for (int x=i;x<=i+nx;x++)
            {
                var s=points[Id(x,z)];
                int k=vertices.Count;
                vertices.Add(V(x*Step,z*Step,s.height));
                normals.Add(s.normal);
                float dip=.25f*(Y(x-3,z)+Y(x+3,z)+Y(x,z-3)+Y(x,z+3))-s.height;
                float hollow=.25f*(Y(x-11,z)+Y(x+11,z)+Y(x,z-11)+Y(x,z+11))-s.height;
                float shade=Clamp(.96f-.15f*dip-.053f*hollow,.37f,1);
                // Terrain occlusion and signed distance to the waterline.
                colors.Add(new Color(shade,Clamp01(.25f+s.margin/32),0,1));
                if (x<i+nx && z<j+nz) Quad(k,k+nx+1,k+nx+2,k+1);
            }
            var mesh=Save(key,true);
            Render(item,mesh,grid);
            Collider(item,mesh);
        }
    }

    void Fill(WaterPlayer player)
    {
        // One graph with the same diagonals as the land. Include a fringe
        // of dry vertices so the zero-depth contour meets the bed exactly.
        int Row(int id)
        {
            if (indices[id]>0) return indices[id]-1;
            int x=id%Width-HalfX,z=id/Width-HalfZ;
            var s=points[id];
            vertices.Add(V(x*Step,z*Step,s.stage));
            detail.Add(new Vector4(s.flow.x,s.flow.y,s.Depth,s.turbulence));
            indices[id]=vertices.Count;
            return vertices.Count-1;
        }
        void Tri(int a,int b,int c)
        {
            var p=points[a]; var q=points[b]; var r=points[c];
            if (p.Depth<=0 && q.Depth<=0 && r.Depth<=0) return;
            // A missing face would also cut the fine interaction mask.
            if (Abs(p.stage-q.stage)>.30f || Abs(p.stage-r.stage)>.30f || Abs(q.stage-r.stage)>.30f)
                throw new Exception($"Discontinuous stream at {(a%Width-HalfX)*Step}, {(a/Width-HalfZ)*Step}");
            faces.Add(Row(a)); faces.Add(Row(b)); faces.Add(Row(c));
        }
        for (int z=-HalfZ;z<HalfZ;z++)
        for (int x=-HalfX;x<HalfX;x++)
        {
            int i=Id(x,z);
            Tri(i,i+Width,i+1);
            Tri(i+1,i+Width,i+Width+1);
        }
        count=vertices.Count;
        if (count>ushort.MaxValue) throw new InvalidOperationException("Too many water nodes for WaterTerrain.");
        var surface=Child(root,"Shallows");
        surface.localPosition=Vector3.zero;
        surface.localRotation=Quaternion.identity;
        surface.localScale=Vector3.one;
        var mesh=Save("River reaches");
        var bounds=mesh.bounds;
        bounds.Expand(new Vector3(0,1,0));
        mesh.bounds=bounds;
        var sheet=Render(surface,mesh,river,false);
        var water=Get<ValleyRiver>(surface);
        water.spacing=Step;
        water.foamMaterial=foam;
        water.creek=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Audio/ValleyCreek.wav");
        water.terrain=land.GetComponentsInChildren<MeshCollider>();
        using var reference=new SerializedObject(player);
        reference.FindProperty("basin").objectReferenceValue=sheet;
        // LimitToField reserves this margin on both edges. Scale the
        // walkable rectangle, just like the mesh, by 4/3 × 3/2 = 2.
        float inset=2*(player.GetComponent<CharacterController>().radius+.4f);
        reference.FindProperty("fieldSize").vector2Value=new Vector2(
            (265.6f-inset)*4/3+inset,(297.6f-inset)*1.5f+inset);
        reference.ApplyModifiedPropertiesWithoutUndo();
    }

}
