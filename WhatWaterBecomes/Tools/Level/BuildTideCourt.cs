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
    Transform root, land, banks, stands;
    Material grid, river, foam;
    int count, trees, rocks;

    static int Id(int x,int z) => (z+HalfZ)*Width+x+HalfX;
    float Range(float a,float b) => Lerp(a,b,(float)dice.NextDouble());
    static float Ease(float a,float b,float t) => SmoothStep(0,1,InverseLerp(a,b,t));
    static float N(float x,float z,float f) => 2*PerlinNoise(x*f+448.8f,z*f+731.07f)-1;
    static float Bell(float t) => Exp(-t*t);
    static float Basin(float x,float z,float w,float h) =>
        (Sqrt(x*x/(w*w)+z*z/(h*h))-1)*Min(w,h);
    static float Join(float a,float b,float r)
    {
        float h=Max(r-Abs(a-b),0);
        return Min(a,b)-.25f*h*h/r;
    }
    static Vector3 V(float x,float z,float h=0) => new Vector3(x,h,z);
    struct Sample
    {
        public float height,stage,margin,turbulence,trail,shade;
        public Vector2 flow;
        public Vector3 normal;
        public float Depth => margin>0 ? Min(-margin*.11f,stage-height) : stage-height;
    }

    // Each branch is measured upstream in metres. Tangents and bed grade
    // come from the same centreline as the shore, including the tributaries.
    static float Centre(int branch,float u)
    {
        if (branch==0)
            return -2.8f + 19*Bell((u-49)/16)-21*Bell((u-84)/22)+12*Bell((u-126)/18)
                   +22*Bell((u+41)/14)-14*Bell((u+86)/17)+17*Bell((u+120)/21)
                   +1.26f*Sin(u*.19f+.3f);
        if (branch<0)
            return 3.4f+13*Bell((u-37)/11)-9*Bell((u-65)/14)+20*Bell((u-99)/21)
                   -7*Bell((u-121)/12)+1.55f*Sin(.22f*u);
        return -2.9f-11*Bell((u-41)/15)+8*Bell((u-67)/12)-23*Bell((u-101)/18)
               +8*Bell((u-128)/16)-1.3f*Cos(.31f*u);
    }

    static float Channel(int branch,float u)
    {
        float width=(branch==0 ? 5.1f : 3.85f)+.65f*Sin(.207f*u)+.53f*Cos(.13f*u+branch*2);
        if (branch==0)
            return width+2.9f*Bell((u+35)/9)+6*Bell((u+84)/12)+5.7f*Bell((u-70)/10)
                          +5*Bell((u-112)/15)+2.05f*Bell((u-34)/7);
        if (branch<0) return width+4.1f*Bell((u-35)/8)+6.7f*Bell((u-93)/15)
                            +2.15f*Bell((u-47)/8);
        return width+5.2f*Bell((u-60)/11)+6.4f*Bell((u-115)/12);
    }

    // Monotone pool/riffle profiles. Spread the head loss over the entire
    // wetted bed. Closely spaced rises give small, faster ripples between
    // shallow runs. Every branch meets the same level around the confluence.
    static float StageAt(int branch,float u)
    {
        if (branch==0)
            return Stage+.013f*Max(0,u-17)+.012f*Min(0,u+18)
                   +1.24f*Ease(17,25,u)+2.38f*Ease(24,38,u)+2.08f*Ease(41,57,u)
                   +2.56f*Ease(67,84,u)+1.59f*Ease(84,93,u)+3.5f*Ease(96,119,u)
                   -1.33f*Ease(-27,-42,u)-2.05f*Ease(-53,-68,u)-.97f*Ease(-72,-87,u);
        float gentle=Stage+.014f*Max(0,u-24);
        if (branch<0)
            return gentle+1.24f*Ease(27,39,u)+2.06f*Ease(41,54,u)+1.5f*Ease(58,74,u);
        return gentle+1.64f*Ease(26,43,u)+2.46f*Ease(46,61,u)
                     +1.32f*Ease(65,74,u)+2.68f*Ease(79,98,u);
    }

    // Wind a narrow traversable path up the rougher dry slopes.
    static float Trail(float x,float z,out float target)
    {
        float best=100,grade=0;
        void Bench(int side,float u,float across,float edge,float outer,float start,float end,float run)
        {
            float v=u-edge;
            if (Abs(v)>run+9 || Abs(across-outer)>44) return;
            float lateral=outer+1.7f*Sin(v*.17f+.42f);
            float delta=across-lateral;
            float d=Sqrt(delta*delta+Pow(Max(0,Abs(v)-run),2));
            float offset=v>=0?end:start;
            float along=InverseLerp(lateral,offset,across);
            float join=Lerp(lateral,offset,along);
            float away=Abs(v)-run+1.28f*Sin(PI*along);
            d=Join(d,Sqrt((across-join)*(across-join)+away*away),2);
            if (d>=best) return;
            best=d;
            grade=StageAt(side,u);
        }
        Bench(0,z,x,20,23.2f,13.2f,12,12.6f);
        Bench(0,z,x,83,-47,-14,-16,16.3f);
        Bench(-1,-x,z,49,24.7f,17,4.2f,15.8f);
        Bench(1,x,z,72,-22.6f,-6,-15,16.3f);
        target=grade;
        return best;
    }

    static Sample Shape(float x,float z)
    {
        float a=N(x,z,.039f), b=N(x,z,.116f), c=N(x,z,.32f);
        float bar=1.72f*a+.65f*b+.22f*c;
        float main=Abs(x-Centre(0,z))-Channel(0,z);
        float lake=Basin(x-.5f,z,18.9f,15.8f)+bar+.8f*Sin(.34f*x+.23f*z);
        main=Join(main,lake,4);
        int side=x<0 ? -1:1;
        float across=Abs(z-Centre(side,Abs(x)))-Channel(side,Abs(x));
        float shore=Join(main,across,3.5f)+.7f*bar;
        // Keep a shallow bypass around the third jump boulder.
        shore-=1.84f*Bell((x-18.3f)/3.9f)*Bell((z-1.07f)/3.3f);
        int reach=main<=across ? 0:side;
        float u=reach==0 ? z:Abs(x);
        float half=Channel(reach,u);
        float bend=(Centre(reach,u+.6f)-Centre(reach,u-.6f))/1.2f;
        float middle=Abs((reach==0 ? x:z)-Centre(reach,u));
        float channel=1-Ease(.33f,1.1f,middle/half);
        Vector2 tangent=reach==0 ? new Vector2(-bend,-1) : new Vector2(-reach,-bend);
        float level=StageAt(reach,u);
        // Project the free-surface slope along the curved channel. The
        // velocity guide and the aeration term share this local grade.
        float gradient=(StageAt(reach,u+.5f)-StageAt(reach,u-.5f))/tangent.magnitude;
        float run=Ease(.024f,.242f,gradient);
        float churn=run*(.24f+.28f*channel)*(.8f+.2f*Sin(.72f*u+1.84f*a));
        float speed=(1.51f*Clamp(4.3f/half,.48f,1.4f)+.39f*run)*(.56f+.44f*channel);
        Vector2 flow=tangent.normalized*speed;
        // A broad slack pool where three streams meet and turn south.
        float lakeWeight=1-Ease(-3,2.7f,lake);
        var current=new Vector2(-.39f*Clamp(x/11,-1,1)+.17f*Sin(.3f*z),-.33f-.17f*Sin(.26f*x));
        flow=Vector2.Lerp(flow,current,lakeWeight);
        flow+=new Vector2(b,c)*.088f;

        // Exposed islands divide the current.
        shore=Max(shore,-Basin(x-14,z-46,1.87f,4.7f)+.38f*b);
        shore=Max(shore,-Basin(x+92,z-17,4.3f,2.8f)+.51f*b);
        shore=Max(shore,-Basin(x+16,z+83,3.3f,4.4f)+.62f*b);
        float shoal=Clamp01(-shore/1.38f);
        float depth=(Stage+.021f*a+.014f*b+.012f*c)*SmoothStep(0,1,shoal);
        depth=Lerp(Stage,depth,Ease(2.8f,7,Sqrt(x*x+z*z)));
        float y=level-depth;
        float trail=100;
        if (shore>0)
        {
            float d=shore;
            float up=StageAt(0,z);
            float cross=StageAt(side,Abs(x));
            float mix=Ease(-Max(1,1.6f*d),Max(1,1.6f*d),main-across);
            y=Lerp(level,Lerp(up,cross,mix),Ease(1,11,d));

            // Alternating convex hummocks and saddles, including low banks
            // immediately outside the pool. Reduce the short wavelengths in
            // the traversable strip so feet do not chatter on the slopes.
            float folds=Sin(.44f*x+2.3f*a+.19f*z)*Cos(.52f*z-.11f*x+1.48f*b);
            float roll=N(x+19,z-14,.068f);
            float hummocks=1.13f*roll+.96f*b+.78f*folds+.21f*c;
            float path=Bell((d-4.4f-1.25f*a)/2.34f);
            float crags=1-Abs(N(x+8,z-31,.031f)+.32f*b);
            float highland=Ease(1.8f,27,d);
            float relief=8.54f+8.9f*N(x,z,.013f)+7.42f*crags+4.67f*a+1.8f*roll;
            float low=.24f*Min(d,9)+Ease(0,3.75f,d)*(.7f*a+hummocks)*(1-.69f*path);
            float ridges=highland*(1-.89f*path)*Max(2.1f,relief)+Max(0,d-28)*.091f;
            float rough=Ease(5,16,d)*(1.18f*folds+1.72f*b+.77f*N(x+6,z,.072f));
            float cut=.17f*Ease(3,18,d)*(1-.5f*Ease(26,39,d));
            y+=(1-cut)*Max(.114f*Min(d,7),low+ridges+rough);
            float outer=Max(Abs(x)-105,Abs(z)-119);
            y+=(1-cut)*Ease(0,37,outer)*Ease(2,19,d)*(16.8f+7.3f*a+2.3f*b+8*N(x+8,z,.018f));

            trail=Trail(x,z,out float pathLevel);
            float above=Min(1.55f,d*.21f);
            float pathY=pathLevel+above+Ease(0,3,d)*(.28f*a+.18f*b+.14f*folds);
            y=Lerp(y,pathY,1-Ease(2.3f,8.7f,trail));
            if (d<1.5f) y=Max(y,level+.11f*Min(d,1));
        }
        return new Sample { height=y,stage=level,margin=shore,flow=flow,turbulence=churn,trail=trail };
    }

    public static string Main()
    {
        var scene=SceneManager.GetActiveScene();
        if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=ScenePath || scene.isDirty ||
            SceneManager.sceneCount!=1) throw new InvalidOperationException("Open only the saved InGameScene in Edit Mode.");
        var b=new BuildTideCourt();
        b.Build(scene);
        return $"{b.count} river samples, {b.rocks} rock boxes, {b.trees} tree boxes, {b.used.Count} meshes.";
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
        if (!actor || !ground) throw new Exception("Player and field bounds required");

        // The hidden foundation bounds the playable area and provides the
        // original movement scale. The downhill riverbed extends below zero.
        ground.transform.SetPositionAndRotation(Vector3.up*(WaterPlayer.FoundationHeight-.5f),root.rotation);
        var field=ground.GetComponent<MeshFilter>();
        field.sharedMesh=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        ground.GetComponent<MeshRenderer>().enabled=false;
        land=Child(root,"01 - Watershed");
        banks=Child(root,"02 - Rock boxes");
        stands=Child(root,"03 - Tree boxes");

        SampleLand();
        BuildBlocks();
        BuildLand();
        Fill(actor);
        var cam=Camera.main;
        cam.fieldOfView=30;
        cam.transform.rotation=Quaternion.Euler(27,45,0);
        cam.transform.position=Vector3.up*2.14f-cam.transform.forward*43.5f;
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

    // The only vertex colour is a scalar for baked contact shade.
    static Color32 Light(float value)
    {
        byte k=(byte)RoundToInt(Clamp(value,.48f,1)*255);
        return new Color32(k,k,k,255);
    }

    void SampleLand()
    {
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++) points[Id(x,z)]=Shape(x*Step,z*Step);
        RoundSpurs();
        float Y(int x,int z)=>points[Id(Clamp(x,-HalfX,HalfX),Clamp(z,-HalfZ,HalfZ))].height;
        for (int z=-HalfZ;z<=HalfZ;z++)
        for (int x=-HalfX;x<=HalfX;x++)
            points[Id(x,z)].normal=new Vector3(Y(x-1,z)-Y(x+1,z),2*Step,Y(x,z-1)-Y(x,z+1)).normalized;
    }

    // Two gentle smoothing passes remove single-cell spikes. On the four
    // long diagonal spurs widen the passes into hiking routes, keeping
    // the rough high ground in between. The wet bed is never filtered.
    void RoundSpurs()
    {
        var height=new float[points.Length];
        var rate=new float[points.Length];
        var trail=new float[points.Length];
        for (int z=-HalfZ+1;z<HalfZ;z++)
        for (int x=-HalfX+1;x<HalfX;x++)
        {
            int k=Id(x,z);
            float u=x*Step,v=z*Step;
            float lane=Abs(Abs(u)-.89f*Abs(v)-6.5f*Sin(v*.089f+u*.054f)-4*Cos(u*.155f));
            float dry=Ease(1.35f,5.75f,points[k].margin);
            rate[k]=.67f*dry;
            trail[k]=.78f*dry*(1-Ease(2.7f,14,lane))*Ease(15,39,Abs(u)+Abs(v));
        }
        for (int pass=0;pass<14;pass++)
        {
            var strength=pass<2 ? rate:trail;
            for (int k=0;k<points.Length;k++) height[k]=points[k].height;
            for (int k=Width+1;k<points.Length-Width-1;k++)
            {
                if (strength[k]==0) continue;
                float mean=.25f*(height[k+1]+height[k-1]+height[k+Width]+height[k-Width]);
                points[k].height=Lerp(height[k],mean,strength[k]);
            }
        }
    }

    // Bake broad contact darkening into existing vertices. The detail
    // survives beyond the camera shadow distance without any extra draws.
    void Shade(float x,float z,float radius,float strength)
    {
        int x0=RoundToInt(x/Step),z0=RoundToInt(z/Step),r=CeilToInt(radius/Step);
        float k=1/(radius*radius);
        for (int j=Max(-HalfZ,z0-r);j<=Min(HalfZ,z0+r);j++)
        for (int i=Max(-HalfX,x0-r);i<=Min(HalfX,x0+r);i++)
        {
            float u=i*Step-x,v=j*Step-z;
            float w=Max(0,1-(u*u+v*v)*k);
            ref var sample=ref points[Id(i,j)];
            sample.shade=Max(sample.shade,strength*w*w);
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
                colors.Add(Light(.97f-dip*.103f-s.shade));
                if (x<i+nx && z<j+nz) Quad(k,k+nx+1,k+nx+2,k+1);
            }
            var mesh=Save(key,true);
            Render(item,mesh,grid);
            Collider(item,mesh);
        }
    }

    Sample At(float x,float z) => points[Id(RoundToInt(x/Step),RoundToInt(z/Step))];
    float YAt(float x,float z)
    {
        float dx=Clamp(x/Step,-HalfX,HalfX-.001f),dz=Clamp(z/Step,-HalfZ,HalfZ-.001f);
        int i=FloorToInt(dx),j=FloorToInt(dz);
        dx-=i; dz-=j;
        int k=Id(i,j);
        float a=points[k+1].height,b=points[k+Width].height;
        return dx+dz<1 ? points[k].height*(1-dx-dz)+a*dx+b*dz :
            points[k+Width+1].height*(dx+dz-1)+a*(1-dz)+b*(1-dx);
    }

    // Block out the rocks and trees with single axis-aligned cuboids. A
    // batch has one renderer and its collider uses the exact same mesh.
    readonly List<Rect> footprints=new List<Rect>();

    static Rect Footprint(float x,float z,float rx,float rz) =>
        Rect.MinMaxRect(x-rx,z-rz,x+rx,z+rz);

    void Box(float x,float z,float rx,float rz,float baseY,float top,bool tree=false)
    {
        if (tree) trees++; else rocks++;
        footprints.Add(Footprint(x,z,rx,rz));
        Shade(x,z,1.32f*Max(rx,rz)+.78f,.38f);
        Vector3 center=V(x,z,(baseY+top)*.5f);
        Vector3 right=Vector3.right*rx, forward=Vector3.forward*rz;
        Vector3 up=Vector3.up*((top-baseY)*.5f);
        void Face(Vector3 p,Vector3 u,Vector3 v)
        {
            int k=vertices.Count;
            Vector3 normal=Vector3.Cross(u,v).normalized;
            vertices.Add(p-u-v); vertices.Add(p+u-v);
            vertices.Add(p+u+v); vertices.Add(p-u+v);
            for (int j=k;j<k+4;j++)
            {
                normals.Add(normal);
                colors.Add(Light(vertices[j].y<top-.01f ? .68f:1));
            }
            Quad(k,k+1,k+2,k+3);
        }
        Face(center+up,forward,right);
        Face(center-up,right,forward);
        Face(center+right,up,forward);
        Face(center-right,forward,up);
        Face(center+forward,right,up);
        Face(center-forward,up,right);
    }

    void SaveBlocks(Transform group,string key)
    {
        if (vertices.Count==0) return;
        var item=Child(group,key);
        var mesh=Save(key,true);
        Render(item,mesh,grid);
        Collider(item,mesh);
    }

    void Scatter(float x,float z,bool tree)
    {
        if (Abs(x)<26 && Abs(z)<16) return;
        var sample=At(x,z);
        float rx=tree ? Range(.72f,1.17f) : Range(.84f,2.58f);
        float rz=tree ? rx : rx*Range(.65f,1.31f);
        float radius=Max(rx,rz);
        // Reserve the entire shoreline, the low walking strip and the
        // hillside paths. No thin trunks or hidden trunk colliders.
        if (sample.margin<(tree ? 7.1f:5.65f)+radius || sample.trail<3+radius ||
            sample.normal.y<(tree ? .71f:.57f)) return;
        float gap=tree ? 3.1f:1.92f;
        Rect room=Footprint(x,z,rx+gap,rz+gap);
        foreach (var occupied in footprints) if (room.Overlaps(occupied)) return;
        float high=sample.height,low=sample.height;
        for (int i=-1;i<=1;i++)
        for (int j=-1;j<=1;j++)
        {
            float u=x+i*rx,v=z+j*rz;
            if (At(u,v).margin<4.25f) return;
            float h=YAt(u,v);
            low=Min(low,h); high=Max(high,h);
        }
        if (high-low>(tree ? 2.25f:3.5f)) return;
        float crown=tree ? Range(3.41f,6.1f) : Range(.54f,1.72f);
        Box(x,z,rx,rz,low-.74f,high+crown,tree);
    }

    void BuildBlocks()
    {
        // Supply an uninterrupted dash face and four jump targets. Each
        // top is flat, with no lip or decorative mesh above the collider.
        Box(-11.10f,.10f,2.60f,4.10f,-1,4.35f);
        SaveBlocks(banks,"Dash wall");
        Box(5.70f,.10f,2.06f,2.33f,-1,.91f);
        Box(11.37f,.42f,2.08f,2.61f,-1,1.73f);
        Box(16.90f,-.10f,2.17f,2.57f,-1,1.24f);
        Box(22.70f,-.91f,2.65f,2.96f,-1,2.36f);
        SaveBlocks(banks,"Jump crossing");

        // Keep the first pool readable from the chase camera. Low steps on
        // the banks leave the north/south flow and both side channels open.
        Box(-12.9f,10.4f,2.6f,2.05f,-.91f,2.29f);
        Box(-9.45f,8.9f,1.19f,1.29f,-.94f,.86f);
        Box(10.71f,9.73f,2.75f,2.06f,-1,2.06f);
        Box(8.41f,6.37f,1.38f,1.28f,-1,.77f);
        Box(-10.22f,-10.9f,1.97f,1.81f,-1,1.26f);
        Box(10.13f,-11.9f,2.26f,1.89f,-1,1.42f);
        SaveBlocks(banks,"Pool banks");

        for (int type=0;type<2;type++)
        for (int j=-1;j<=1;j++)
        for (int i=-1;i<=1;i++)
        {
            bool tree=type!=0;
            for (int k=0;k<(tree ? 235:138);k++)
                Scatter(i*92+Range(-46,46),j*102+Range(-51,51),tree);
            SaveBlocks(tree ? stands:banks,(tree ? "Tree":"Rock")+$" boxes {i} {j}");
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
        water.terrain=root.GetComponentsInChildren<MeshCollider>().Where(m=>m.transform.IsChildOf(land)
                || m.transform.IsChildOf(banks) || m.transform.IsChildOf(stands)).ToArray();
        using var reference=new SerializedObject(player);
        reference.FindProperty("basin").objectReferenceValue=sheet;
        reference.ApplyModifiedPropertiesWithoutUndo();
    }

}
