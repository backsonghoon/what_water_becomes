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
    const int HalfX = 192, HalfZ = 212, Width = 2*HalfX+1;
    const float Stage = WaterPlayer.BasinDepth;
    const string GridPath = "Assets/iPoly3D/Prototype Textures/Textures/Grey/g1630.png";

    System.Random dice = new System.Random(290317);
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
        public float height,stage,margin,turbulence,shade,width;
        public Vector2 flow;
        public Vector3 normal;
        public float Depth => stage-height;
    }

    // A chain of connected coves with three long side channels. Knots are in
    // downstream order (east, north, half width). A fixed seed makes the
    // bends irregular while keeping the course reproducible in the editor.
    readonly struct Reach
    {
        public readonly Vector2 a, delta, tangent;
        public readonly float inverse, width, change;
        public Reach(Vector3 p,Vector3 q)
        {
            a=new Vector2(p.x,p.y);
            delta=new Vector2(q.x,q.y)-a;
            inverse=1/Max(.00001f,delta.sqrMagnitude);
            tangent=delta.normalized;
            width=p.z;
            change=q.z-p.z;
        }
    }

    readonly List<Reach>[] rows=new List<Reach>[2*HalfZ+1];

    void Course(params Vector3[] knots)
    {
        for (int i=1;i<knots.Length-1;i++)
        {
            var p=knots[i];
            if (p.x*p.x+p.y*p.y<22*22) continue;
            knots[i]+=new Vector3(Range(-2.4f,2.4f),Range(-2,2),Range(-.55f,.55f));
        }
        for (int i=1;i<knots.Length;i++)
        {
            Vector3 a=knots[Max(0,i-2)],b=knots[i-1],c=knots[i],d=knots[Min(knots.Length-1,i+1)];
            int n=Max(4,CeilToInt((c-b).magnitude/3));
            var p=b;
            for (int j=1;j<=n;j++)
            {
                float t=(float)j/n;
                var q=b+.5f*t*((c-a)+t*((2*a-5*b+4*c-d)+t*(3*(b-c)+d-a)));
                q.z=Max(3.35f,q.z);
                var reach=new Reach(p,q);
                int lo=Max(0,FloorToInt((Min(p.y,q.y)-60)/Step)+HalfZ);
                int hi=Min(2*HalfZ,CeilToInt((Max(p.y,q.y)+60)/Step)+HalfZ);
                for (int z=lo;z<=hi;z++) rows[z].Add(reach);
                p=q;
            }
        }
    }

    void Channels()
    {
        for (int i=0;i<rows.Length;i++) rows[i]=new List<Reach>();
        Course(new(73,169,5),new(58,146,7),new(66,126,14),new(39,112,5),
               new(10,125,7),new(-21,113,14),new(-49,94,5),new(-70,101,9),
               new(-94,89,15),new(-95,65,6),new(-66,51,5),new(-40,66,12),
               new(-12,65,6),new(10,45,11),new(1,27,5),new(-6,16,6),
               new(1,2,14),new(-3,-9,10),new(-21,-18,5),new(-18,-35,6),
               new(13,-45,12),new(44,-33,5),new(64,-21,10),new(88,-32,6),
               new(96,-57,15),new(68,-76,7),new(36,-71,5),new(8,-88,13),
               new(-31,-79,6),new(-59,-94,11),new(-73,-118,5),
               new(-49,-133,13),new(-17,-140,5),new(-2,-168,6));
        Course(new(55,145,5),new(89,143,4),new(111,110,9),new(87,81,5),
               new(101,57,12),new(79,30,6),new(58,39,9),new(35,53,4),new(11,45,5));
        Course(new(-74,55,4),new(-54,30,6),new(-60,10,13),new(-94,-7,5),
               new(-111,-35,10),new(-87,-56,6),new(-55,-51,9),new(-42,-68,4),new(-59,-94,6));
        Course(new(88,-66,5),new(112,-92,6),new(91,-123,13),new(56,-124,5),
               new(34,-103,7),new(7,-88,5));
    }

    // Flat shelves give the lakes time to settle. A continuous potential
    // across all arms avoids a height seam where two channels meet.
    static float StageAt(float z) => Stage+1.24f*Ease(19,34,z)+1.64f*Ease(72,87,z)
        +2.14f*Ease(97,116,z)+2.82f*Ease(132,158,z)
        -1.13f*Ease(-18,-33,z)-1.32f*Ease(-52,-73,z)-1.53f*Ease(-99,-118,z)
        -1.18f*Ease(-136,-157,z);

    // Round a confluence over a few metres while leaving the full depth
    // of either pool intact when the other shore is farther away.
    static float Join(float a,float b)
    {
        float near=Max(0,3-Abs(a-b));
        return Min(a,b)-near*near/12;
    }

    Sample Shape(float x,float z)
    {
        float a=N(x,z,.028f), b=N(x,z,.079f), c=N(x,z,.17f);
        float outer=Ease(23,52,Sqrt(x*x+z*z));
        var point=new Vector2(x+2.8f*a+.52f*b,z+2.3f*N(x+37,z,.032f));
        point+=outer*new Vector2(3.2f*N(x+53,z+15,.044f),2.7f*N(x-64,z,.056f));
        float margin=36, width=4;
        var direction=Vector2.down;
        foreach (var r in rows[RoundToInt(z/Step)+HalfZ])
        {
            var d=point-r.a;
            float t=Clamp01(Vector2.Dot(d,r.delta)*r.inverse);
            float w=r.width+r.change*t;
            w=Lerp(w,Max(3.08f,w*Lerp(.67f,1.14f,Ease(4,14,w))),outer);
            float sq=(d-t*r.delta).sqrMagnitude;
            if (margin+w<=0 || sq>=(margin+w)*(margin+w)) continue;
            margin=Sqrt(sq)-w;
            width=w;
            direction=r.tangent;
        }
        // These bays extend to one side of a bend. Keep their current
        // low, connected through a neck and directed toward the channel.
        float u=point.x,v=point.y;
        float bays=Basin(u+9,v-105,17,13);
        bays=Join(bays,Basin(u-94,v-121,15,14));
        bays=Join(bays,Basin(u-109,v-108,9.5f,16));
        bays=Join(bays,Basin(u-14,v-51,14.8f,10.6f));
        bays=Join(bays,Basin(u+95,v+32,16.6f,11.5f));
        bays=Join(bays,Basin(u-75,v+55,15.4f,10.5f));
        bays=Join(bays,Basin(u+20,v+37,9.4f,7.7f));
        bays=Join(bays,Basin(u+33,v+129,15.3f,11.3f));
        bays=Join(bays,Basin(u-82,v+114,13.3f,12.8f));
        float still=Ease(-2,5,margin-bays);
        width=Lerp(width,15,still);
        float shore=Join(margin,bays)+1.1f*b+.31f*c;
        shore+=outer*(1.68f*N(x+19,z,.067f)+.78f*b+.37f*c);
        // Several broad, low peninsulas and dry shoals split the flow.
        shore=Max(shore,-Basin(x-8.9f,z-5.6f,2.75f,2.3f)+.49f*b);
        shore=Max(shore,-Basin(x+92,z-88,4.5f,7.1f)+.64f*b);
        shore=Max(shore,-Basin(x-94,z+57,6.6f,3.8f)+.76f*b);
        shore=Max(shore,-Basin(x+58,z-9,4.5f,3.5f)+.58f*b);
        shore=Max(shore,-Basin(x+47,z+134,5.3f,3.5f)+.47f*b);

        shore=Max(shore,-Basin(u-99,v-120,2.7f,4.2f)+.46f*b);
        shore=Max(shore,-Basin(u+11,v-110,5.4f,3.7f)+.84f*a);
        shore=Max(shore,-Basin(u-77,v+60,4.6f,2.7f)+.39f*c);
        shore=Max(shore,-Basin(u+81,v+42,10.3f,4.1f)+.68f*b);
        shore=Max(shore,-Basin(u-102,v+47,5.7f,4.8f)+.53f*c);
        return new Sample { margin=shore,flow=direction,width=width };
    }

    Sample Profile(float x,float z,Sample channelShape)
    {
        float a=N(x,z,.028f), b=N(x,z,.079f), c=N(x,z,.17f);
        float shore=channelShape.margin;
        float width=channelShape.width;
        var direction=channelShape.flow;
        float level=StageAt(z);
        float channel=Ease(0,4.1f,-shore);
        float rapid=Ease(.02f,.15f,StageAt(z+.5f)-StageAt(z-.5f));
        float speed=Lerp(1.13f,.21f,Ease(4,13,width))*(.56f+.44f*channel);
        float churn=rapid*(.18f+.28f*channel)*(.8f+.2f*Sin(.72f*z+1.84f*a));
        var flow=direction*speed+new Vector2(b,c)*.083f;
        float depth=(Stage+.034f*a+.019f*b+.009f*c)*Ease(0,1.82f,-shore);
        depth=Lerp(Stage,depth,Ease(2.8f,5,Sqrt(x*x+z*z)));
        float y=level-depth;

        if (shore>0)
        {
            // A low continuous strand, then wide rounded shoulders. Vary
            // the width of the apron instead of embossing every slope.
            float d=shore;
            float broad=N(x+46,z-11,.012f);
            float fold=N(x-12,z+18,.022f);
            float high=Ease(3.8f+2.3f*fold,34+7*broad,d);
            float shelf=.114f*Min(d,6)+.067f*Min(d,18)+.46f*Ease(1,8,d)*a;
            float hills=high*(9.7f+6.8f*broad+3.73f*fold+2.3f*a);
            float outer=Max(Abs(x)-99,Abs(z)-119);
            float rim=Ease(-3,49,outer)*Ease(1,37,d)*(14+3.2f*a+4.1f*broad);
            hills*=1-.23f*Ease(-6,31,outer);
            y=level+Max(.105f*Min(d,6),shelf+hills+rim);
        }
        return new Sample { height=y,stage=level,margin=shore,flow=flow,turbulence=churn };
    }

    public static string Main()
    {
        var scene=SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=ScenePath || scene.isDirty ||
            SceneManager.sceneCount!=1) throw new InvalidOperationException("Open only the saved InGameScene in Edit Mode.");
        var b=new BuildTideCourt();
        b.Build(scene);
        return $"{b.count} lake and stream samples, {b.used.Count} meshes.";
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

    static Material FinishMaterial(string name,string shader,Texture detail=null)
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
        if (detail && material.HasProperty("_WaterDetail")) material.SetTexture("_WaterDetail",detail);
        if (name=="PrototypeFloor")
        {
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(GridPath);
            if (!texture) throw new Exception("Missing prototype grid "+GridPath);
            material.SetTexture("_BaseMap",texture);
        }
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    void Build(Scene scene)
    {
        var ground=GameObject.Find("Prototype Ground");
        root=GameObject.Find("Tide Court").transform;
        foreach (var m in AssetDatabase.LoadAllAssetsAtPath(Library).OfType<Mesh>()) meshes.Add(m.name,m);
        var noise=AssetDatabase.LoadAssetAtPath<Material>(Materials+"SuspendedWater.mat").GetTexture("_WaterDetail");
        grid=FinishMaterial("PrototypeFloor","Prototype Floor");
        river=FinishMaterial("ShallowBasin","Shallow Basin",noise);
        foam=FinishMaterial("RiverFoam","River Foam");
        var actor=GameObject.Find("JJudy").GetComponent<WaterPlayer>();
        if (!actor) throw new Exception("Player required");

        Channels();
        SampleLand();
        land=Child(root,"01 - Watershed");
        Meadows();
        BuildLand();
        // Migrate only the old generated block batches. Leave other scene
        // objects and the subasset IDs of all reused meshes untouched.
        if (ground) UnityEngine.Object.DestroyImmediate(ground);
        foreach (var group in new[] {"02 - Rock boxes","03 - Tree boxes"})
        {
            var blocks=root.Find(group);
            if (!blocks) continue;
            foreach (var filter in blocks.GetComponentsInChildren<MeshFilter>(true))
            {
                var old=filter.sharedMesh;
                if (old && !used.Contains(old) && AssetDatabase.GetAssetPath(old)==Library)
                    AssetDatabase.RemoveObjectFromAsset(old);
            }
            UnityEngine.Object.DestroyImmediate(blocks.gameObject);
        }
        Fill(actor);
        var cam=Camera.main;
        cam.fieldOfView=32;
        cam.transform.rotation=Quaternion.Euler(37.5f,45,0);
        cam.transform.position=Vector3.up*.42f-cam.transform.forward*40.5f;
        RenderSettings.skybox=AssetDatabase.LoadAssetAtPath<Material>(Materials+"OpenSky.mat");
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
        for (int x=-HalfX;x<=HalfX;x++) points[Id(x,z)]=Profile(x*Step,z*Step,points[Id(x,z)]);
        RoundSpurs();
        // Cut the hollows after ridge smoothing. Otherwise wide filters
        // can fill the basins or erase their spill saddles altogether.
        Hollow(39,9,4.27f,3.65f,.19f);
        Hollow(-62,-22,1.41f,4.2f,-.23f);
        Hollow(52,82,8.18f,3.45f,.18f);
        Hollow(-8,-114,-1.82f,4.15f,.25f);
        float Y(int x,int z)=>points[Id(Clamp(x,-HalfX,HalfX),Clamp(z,-HalfZ,HalfZ))].height;
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++)
            points[Id(x,z)].normal=new Vector3(Y(x-1,z)-Y(x+1,z),2*Step,Y(x,z-1)-Y(x,z+1)).normalized;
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
                float weight=.77f*Ease(20,39,Step*Sqrt(x*x+z*z));
                float mean=.25f*(margin[k+1]+margin[k-1]+margin[k+Width]+margin[k-Width]);
                points[k].margin=Lerp(margin[k],mean,weight);
            }
        }
    }

    // Smooth the distance-field ridges and tributary joins without
    // lowering a bank below stage or closing a shallow inlet.
    void RoundSpurs()
    {
        var height=new float[points.Length];
        var weights=new float[points.Length];
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++)
        {
            int k=Id(x,z);
            weights[k]=.85f*Ease(.48f,7,points[k].margin);
        }
        for (int pass=0;pass<39;pass++)
        {
            for (int k=0;k<points.Length;k++) height[k]=points[k].height;
            for (int k=0;k<points.Length;k++)
            {
                if (weights[k]==0) continue;
                float l=height[k%Width==0?k:k-1],r=height[k%Width==Width-1?k:k+1];
                float b=height[k<Width?k:k-Width],t=height[k>=height.Length-Width?k:k+Width];
                float mean=.25f*(l+r+b+t);
                // Relax steep outer shoulders on the same pass. The limit
                // on each edge also keeps the last row from forming a lip.
                float target=Min(mean,Min(Min(l,r),Min(b,t))+1.02f*Step);
                points[k].height=Max(points[k].stage+.043f,Lerp(height[k],target,weights[k]));
            }
        }
    }

    // Small non-blocking bank plants are baked by terrain patch. The roots
    // follow the exact terrain diagonal. Only the tips bend with the breeze.
    void Meadows()
    {
        var grass=FinishMaterial("ShoreGrass","Shore Grass");
        var fringe=Child(root,"02 - Shore grass");
        const int nx=64,nz=53;
        for (int j=-HalfZ;j<HalfZ;j+=nz)
        for (int i=-HalfX;i<HalfX;i+=nx)
        {
            for (int z=j+1;z<j+nz;z+=2)
            for (int x=i+1;x<i+nx;x+=2)
            {
                if (Abs(x)>=HalfX-1 || Abs(z)>=HalfZ-1) continue;
                var patch=points[Id(x,z)];
                if (patch.margin<.03f || patch.normal.y<.79f || patch.height-patch.stage>16) continue;
                bool reed=patch.margin<2.38f;
                float grove=.5f+.5f*N(x*Step+16,z*Step,.116f);
                float cover=Ease(.24f,.69f,grove)*(reed ? .89f:.37f);
                if (Range(0,1)>cover || (!reed && patch.margin<2.87f)) continue;
                float px=x*Step+Range(-.54f,.54f),pz=z*Step+Range(-.52f,.52f);
                float scale=Range(.65f,1.42f)*(reed ? 1.01f:.68f);
                float hue=Range(0,1);
                Color tip=Color.Lerp(new Color(.25f,.50f,.138f),new Color(.68f,.70f,.173f),hue);
                Color foot=new Color(.022f,.073f,.041f,0);
                int blades=reed ? 12:6;
                bool bloom=!reed && hue>.68f;
                if (reed) tip=Color.Lerp(tip,new Color(.123f,.381f,.148f),.36f);
                for (int b=0;b<blades;b++)
                {
                    float angle=b*2.4f+px*5.6f+pz;
                    var dir=V(Cos(angle),Sin(angle));
                    var along=V(px,pz)+dir*Range(.035f,.39f)*scale;
                    float u=along.x/Step,v=along.z/Step;
                    int a=FloorToInt(u),c=FloorToInt(v);
                    u-=a; v-=c;
                    int id=Id(a,c), step=1;
                    if (u+v>1) { id+=Width+1; step=-1; u=1-u; v=1-v; }
                    float y=points[id].height*(1-u-v)+points[id+step].height*u+points[id+step*Width].height*v;
                    along.y=y-.058f;
                    var across=V(dir.z,-dir.x)*Range(.032f,.081f)*scale;
                    float lean=Range(.13f,.61f)*scale;
                    float length=Range(.39f,1.02f)*scale;
                    bool seedHead=(reed && b<2 && hue>.49f) || (bloom && b<3);
                    if (seedHead)
                    {
                        length=scale*(.95f+.12f*b);
                        lean*=.57f;
                        across*=.54f;
                    }
                    var bend=along+Vector3.up*(.64f*length)+dir*(.32f*lean);
                    var end=along+Vector3.up*length+dir*lean;
                    int m=vertices.Count;
                    vertices.Add(along-across); vertices.Add(along+across);
                    vertices.Add(bend-.68f*across); vertices.Add(bend+.68f*across);
                    vertices.Add(end);
                    var normal=(Vector3.up*.67f-dir).normalized;
                    for (int t=0;t<5;t++) normals.Add(normal);
                    var middle=Color.Lerp(foot,tip,.41f);
                    colors.Add(foot); colors.Add(foot); colors.Add(middle); colors.Add(middle); colors.Add(tip);
                    Quad(m,m+2,m+3,m+1);
                    faces.Add(m+2); faces.Add(m+4); faces.Add(m+3);
                    if (!seedHead) continue;
                    // Cross the two tapered faces at the stem so that
                    // the seed remains readable while orbiting the bank.
                    var seed=reed ? new Color(.80f,.51f,.19f) : new Color(1,.96f,.74f);
                    var axis=Vector3.up*((reed?.116f:.047f)*scale)+dir*.026f;
                    for (int side=0;side<2;side++)
                    {
                        m=vertices.Count;
                        var edge=(side==0?across:Vector3.Cross(Vector3.up,across))*(reed?1.68f:2.77f);
                        vertices.Add(end-.58f*axis);
                        vertices.Add(end-edge+.5f*axis);
                        vertices.Add(end+axis*1.88f);
                        vertices.Add(end+edge+.5f*axis);
                        for (int t=0;t<4;t++) { normals.Add(Vector3.up); colors.Add(seed); }
                        Quad(m,m+1,m+2,m+3);
                    }
                }
                // Preintegrate the contact shade of each clump into the
                // ground to avoid shadow shimmer on the thinnest leaves.
                for (int dz=-1;dz<=1;dz++)
                for (int dx=-1;dx<=1;dx++)
                {
                    float du=(x+dx)*Step-px,dv=(z+dz)*Step-pz;
                    ref var sample=ref points[Id(x+dx,z+dz)];
                    sample.shade=Max(sample.shade,.43f*Exp(-(du*du+dv*dv)/(.51f*scale*scale)));
                }
            }
            string key=$"Sedges {i} {j}";
            if (vertices.Count>0) Render(Child(fringe,key),Save(key),grass,false);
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
                float shade=Clamp(.96f-.15f*dip-.053f*hollow-s.shade,.37f,1);
                // Red is terrain occlusion. The other two channels measure
                // distance to shore and elevation relative to local water.
                colors.Add(new Color(shade,Clamp01(.25f+s.margin/32),Clamp01((s.height-s.stage)/20),1));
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
        reference.ApplyModifiedPropertiesWithoutUndo();
    }

}
