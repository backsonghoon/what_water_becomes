// Unity Pipeline, Edit mode: script run --file Tools/Level/PlantRainforest.cs --entry PlantRainforest.Main
// Replant the existing watershed without rebuilding its meshes or changing its heights.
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
using static UnityEngine.Vector3;

public sealed class PlantRainforest
{
    const string Path = "Assets/Game/Models/Rainforest.asset";
    const string Textures = "Assets/Game/Textures/";
    System.Random random = new System.Random(91731);
    float R(float a=0,float b=1) => Lerp(a,b,(float)random.NextDouble());
    int Pick(int n) => random.Next(n);
    static Vector3 Dir(float a) => new Vector3(Cos(a),0,Sin(a));
    static Color Paint(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
    static Color LeafColor(int rgb) => Paint(rgb).linear;

    readonly List<Vector3> points = new();
    readonly List<Vector3> normals = new();
    readonly List<Vector4> uv = new();
    readonly List<Color32> colors = new();
    readonly List<int> triangles = new();
    readonly List<int> distant = new();
    readonly Dictionary<string,Mesh> library = new();
    RainforestLayout layout;

    int Vertex(Vector3 p,Vector3 n,Vector4 data,Color tint)
    {
        points.Add(p); normals.Add(n); uv.Add(data); colors.Add(tint);
        return points.Count-1;
    }
    void Tri(int a,int b,int c)
    {
        triangles.Add(a); triangles.Add(b); triangles.Add(c);
    }
    void Quad(int a,int b,int c,int d)
    {
        Tri(a,b,c); Tri(a,c,d);
    }

    Mesh Save(string key,bool weather=false,bool collider=false,bool lod=false)
    {
        if (!library.TryGetValue(key,out var mesh))
        {
            mesh = new Mesh { name=key };
            AssetDatabase.AddObjectToAsset(mesh,layout);
            library.Add(key,mesh);
        }
        mesh.Clear(false);
        mesh.indexFormat = points.Count>65534 ? IndexFormat.UInt32:IndexFormat.UInt16;
        mesh.SetVertices(points);
        if (!collider)
        {
            mesh.SetUVs(0,uv);
            mesh.SetColors(colors);
            if (!weather) mesh.SetNormals(normals);
        }
        mesh.subMeshCount = lod ? 2:1;
        mesh.SetTriangles(triangles,0);
        if (lod) mesh.SetTriangles(distant,1);
        distant.Clear();
        if (weather) mesh.bounds = new Bounds(zero,new Vector3(104,180,104));
        EditorUtility.SetDirty(mesh);
        points.Clear(); normals.Clear(); uv.Clear(); colors.Clear(); triangles.Clear();
        return mesh;
    }

    // Retain the same contour vertices at a distance but drop the ribs,
    // aerial roots and folds. Both index buffers share one vertex buffer.
    void FarQuad(int a,int b,int c,int d)
    {
        distant.Add(a); distant.Add(b); distant.Add(c);
        distant.Add(a); distant.Add(c); distant.Add(d);
    }

    // A curving taper, also used for buttresses, climbing roots and lianas.
    // Transport one radial axis along the spine to avoid twisting bark seams.
    void Limb(Vector3[] path,float[] widths,float moss,int sides=8,float rib=0)
    {
        int first = points.Count;
        Vector3 u = zero;
        float v = 0;
        float shift = R(0,6);
        for (int j=0;j<path.Length;j++)
        {
            var axis = (path[Min(j+1,path.Length-1)]-path[Max(0,j-1)]).normalized;
            if (j==0) u = Abs(axis.x)<.9f ? right:forward;
            u = ProjectOnPlane(u,axis).normalized;
            Vector3 w = Cross(axis,u);
            if (j>0) v += Distance(path[j-1],path[j]);
            float t = (float)j/(path.Length-1);
            for (int i=0;i<=sides;i++)
            {
                float turn = i*2*PI/sides;
                float fold = Sin(turn*5+t*3+shift)+.42f*Sin(turn*3-t*4);
                var dir = u*Cos(turn)+w*Sin(turn);
                var p = path[j]+dir*(widths[j]*(1+fold*rib*(1-.76f*t)));
                var n = (dir+axis*(.08f+.11f*(1-t))).normalized;
                float green = moss+.11f*fold+.27f*(1-t);
                int k = Vertex(p,n,new Vector4((float)i/sides*Max(1,Round(widths[0]*2)),v*.32f,0,green),
                               Color.white*(.82f+.11f*fold));
                if (i>0 && j>0) Quad(k-sides-2,k-sides-1,k,k-1);
            }
        }
        if (widths[0]<.12f) return;
        int stride = sides>6 ? 2:1;
        for (int j=1;j<path.Length;j++)
        for (int i=0;i<sides;i+=stride)
        {
            int a=first+(j-1)*(sides+1)+i,b=a+Min(stride,sides-i);
            FarQuad(a,b,b+sides+1,a+sides+1);
        }
    }

    // Pleated, arched blades. A raised rib and differently pitched halves
    // catch the light independently as the tip moves in the shower.
    void Blade(Vector3 stem,Vector3 span,float lift,float width,Color color,int rows=7,
               float flex=1,bool torn=false)
    {
        int first = points.Count;
        Vector3 side = Cross(up,span).normalized;
        float twist = R(-.48f,.48f), curl = R(-.25f,.24f);
        int cut = Pick(Max(1,rows-3))+2;
        for (int j=0;j<=rows;j++)
        {
            float t = (float)j/rows;
            var mid = stem+span*t+up*(4*lift*t*(1-t))+side*(curl*width*Sin(PI*t));
            var along = (span+up*(4*lift*(1-2*t))).normalized;
            var across = Quaternion.AngleAxis((2*t-1)*twist*64,along)*side;
            var n = Cross(along,across).normalized;
            float w = width*Pow(Max(.0001f,Sin(PI*Pow(t,.86f))),.68f);
            float shade = .38f+.70f*Sqrt(t);
            for (int x=-1;x<=1;x++)
            {
                float reach = torn && ((j==cut && x<0) || (x>0 && j==rows-2)) ? .16f:1;
                var p = mid+across*(x*w*reach)-n*(x*x*w*(.19f+.13f*t));
                var normal = (n+.37f*x*across).normalized;
                int k = Vertex(p,normal,new Vector4(x,t,2,flex*t*t),
                               color*(shade*(x==0 ? 1.12f:1+.093f*x)));
                if (j>0 && x>-1) Quad(k-4,k-1,k,k-3);
            }
        }
        if (width<.15f && span.sqrMagnitude<.18f) return;
        int midRow = first+3*(rows/2), end = first+3*rows;
        FarQuad(midRow,first+1,midRow+2,end+1);
    }

    // Pinpoint tips on a curved stem for the feather palms and the ferns.
    void Feather(Vector3 stem,Vector3 span,float rise,float breadth,Color tint,int count)
    {
        var side = Cross(up,span).normalized;
        Vector3 At(float t) => stem+span*t+up*(4*rise*t*(1-t));
        for (int j=0;j<=count;j++)
        {
            float t = (float)j/count;
            var center = At(t);
            for (int x=-1;x<=1;x+=2)
            {
                int k = Vertex(center+side*(x*.021f*(1-.92f*t)),up,new Vector4(0,t,3,t),tint*1.12f);
                if (j>0 && x>0) Quad(k-3,k-1,k,k-2);
            }
            if (j==count || j==0) continue;
            for (int x=-1;x<=1;x+=2)
            {
                float length = breadth*(.31f+.74f*Sin(PI*t))*(1-.44f*t)*R(.91f,1.09f);
                var root = At(t+.014f*x);
                var tip = root+side*(length*x)+span*(.094f+.052f*t)-up*(length*R(.21f,.51f));
                Vector3 mid = (root+tip)*.5f+up*(length*.26f);
                var n = (up+side*(x*.47f)+span.normalized*.31f).normalized;
                var edge = span*((count>12 ? .79f:.61f)/count);
                Color c = tint*R(.72f,1.16f);
                int k = Vertex(root,n,new Vector4(0,0,3,t),c*.61f);
                Vertex(mid-edge,n,new Vector4(-1,.5f,3,t),c);
                Vertex(tip,n,new Vector4(0,1,3,t),c*1.12f);
                Vertex(mid+edge,n,new Vector4(1,.5f,3,t),c);
                Quad(k,k+1,k+2,k+3);
            }
        }
    }

    void Rosette(Vector3 p,float size,int leaves,int green,bool split=false)
    {
        float phase = R(0,6);
        for (int i=0;i<leaves;i++)
        {
            float t = (float)i/leaves;
            var dir = Dir(phase+i*2.4f+R(-.23f,.23f));
            float h = size*R(.85f,1.12f);
            Blade(p,(dir*(1.11f-.66f*t)+up*(.24f+1.31f*t))*h,h*R(.21f,.44f),h*R(.16f,.39f),
                  LeafColor(green)*R(.63f,1.14f),split ? 10:6,.86f,split);
        }
    }

    void Palm(Vector3 p,float size,bool low)
    {
        var dir = Dir(R(0,6));
        Vector3 crown = p+size*(up*2.56f+dir*.38f);
        if (low) crown = p;
        else Limb(new[]{p-up*.37f,p+up*size,crown},new[]{.23f,.143f,.114f},.24f);
        for (int i=0;i<8;i++)
        {
            var heading = Dir(i*2.4f);
            float h = R(.26f,.67f);
            if (!low) Blade(crown,heading*size*.54f+up*(.55f*size),.32f*size,.144f*size,LeafColor(0x6cad3e),5);
            Feather(crown,(heading*(1.94f-h)+up*(low ? h*1.6f:h-1.01f))*size,
                    size*R(.39f,.69f),size*R(.34f,.62f),LeafColor(low ? 0x92cb4f:0x58a957)*R(.57f,1.14f),
                    low ? 11:15);
        }
    }

    void Heliconia(Vector3 p,float size)
    {
        Rosette(p,size*.92f,8,0x388957);
        for (int j=0;j<3;j++)
        {
            var axis = Dir(j*2.4f);
            var stem = p+(up*R(1.21f,1.73f)+axis*.41f)*size;
            Limb(new[]{p,stem,stem+up*.58f},new[]{.036f,.026f,.016f},1,4);
            for (int i=0;i<5;i++)
            {
                var dir = axis*(i%2==1 ? 1:-1);
                float w = (.31f-.025f*i)*size;
                var root = stem+up*(.108f*i);
                Blade(root,(dir*.86f+up*.63f)*w,-.09f*w,.32f*w,
                      LeafColor(i<3 ? 0xff4716:0xff9317)*1.74f,4,.15f);
                Blade(root+(dir*.53f+up*.26f)*w,(dir*.32f+up*.46f)*w,.02f,.08f*w,
                      LeafColor(0xffda41)*1.9f,3,.14f);
            }
        }
    }

    void Boulder(Vector3 center,Vector3 extent)
    {
        const int sides=11;
        for (int j=0;j<=5;j++)
        {
            float a = Lerp(-.71f,PI*.5f,j/5f);
            for (int i=0;i<=sides;i++)
            {
                var radial = Dir(2*PI*i/sides);
                var n = radial*Cos(a)+up*Sin(a);
                float rough = 1+.14f*Sin(3*i*2*PI/sides+a*3)+.075f*Cos(5*i*2*PI/sides-a);
                var p = center+Scale(n,extent)*rough;
                var coords = new Vector4((p.x+p.y*.36f)*.46f,(p.z+p.y*.42f)*.46f,1,.29f+.47f*n.y);
                int k = Vertex(p,n,coords,Color.white*.92f);
                if (i>0 && j>0) Quad(k-sides-2,k-sides-1,k,k-1);
            }
        }
    }

    void Liana(Vector3 from,Vector3 to,float sag)
    {
        var rope = new Vector3[14];
        var thickness = new float[rope.Length];
        var sideways = Cross(up,to-from).normalized;
        for (int i=0;i<rope.Length;i++)
        {
            float t = (float)i/(rope.Length-1);
            rope[i] = Vector3.Lerp(from,to,t)-up*(sag*4*t*(1-t))+sideways*Sin(PI*2*t)*.24f;
            thickness[i] = .035f+.027f*Sin(PI*t);
            if (i==0 || Pick(4)==0) continue;
            var s = sideways*(i%2==0 ? 1:-1);
            Blade(rope[i],(s*.23f+(to-from).normalized*.18f-up*.31f)*R(.61f,1.33f),.076f,.14f,
                  LeafColor(0x95c950)*R(.62f,1.23f),4,.6f);
        }
        Limb(rope,thickness,.72f,4);
    }

    void Tree(float radius,float height)
    {
        var lean = Dir(R(0,6));
        var bend = Cross(lean,up);
        Vector3 At(float t) => up*(t*height)+lean*(2.2f*t*t)+bend*(.91f*t*Sin(6*t));
        Vector3[] trunk = { down*2.2f,zero,At(.07f),At(.16f),At(.29f),At(.47f),At(.66f),At(.84f),At(1) };
        float[] widths = { 1.61f,1.42f,1.14f,1,.92f,.76f,.59f,.43f,.17f };
        for (int j=0;j<widths.Length;j++) widths[j] *= radius;
        Limb(trunk,widths,.36f,20,.156f);

        // Blade-shaped spreading roots and the smaller roots riding over them.
        float start = R(0,6);
        for (int j=0;j<7;j++)
        {
            var dir = Dir(start+j*.9f+R(-.21f,.21f));
            var side = Cross(up,dir);
            float reach = radius*R(2.75f,4.6f);
            float rise = radius*R(2.4f,5.3f);
            var shoulder = dir*(1.12f*radius)+up*(rise*.59f);
            var heel = dir*(reach*.64f)+up*R(.26f,.67f)+side*.29f;
            var toe = dir*reach+side*R(-.69f,.58f)-up*.71f;
            var arc = new[]{up*rise+dir*(radius*.79f),shoulder,heel,toe};
            Limb(arc,new[]{.12f*radius,.37f*radius,.29f*radius,.076f},.61f,8,.13f);
            foreach (int sign in new[]{-1,1})
            for (int i=0;i<4;i++)
            {
                var normal = (side*sign+up*.19f+dir*.24f).normalized;
                var e = arc[i]+side*(sign*radius*.19f);
                int k = Vertex(e,normal,new Vector4(.45f*i,.52f*e.y,0,.74f),Color.white);
                Vertex(new Vector3(e.x,-1.5f,e.z)+side*(sign*.17f),normal,
                       new Vector4(.45f*i,-.71f,0,.19f),Color.white*.43f);
                if (i>0) Quad(k-2,k-1,k+1,k);
            }
            if (j%2==0) Rosette(shoulder+dir*.2f,radius*R(.44f,.93f),6,0x86bd46);
        }

        // Stagger the lower boughs, including living plants in their forks.
        for (int b=0;b<7;b++)
        {
            // Leave a layer of open air below the crowns. Low boughs
            // still carry vines and bromeliads along the sides of a trail.
            float t = (b<2 ? .29f+.12f*b : .64f+.067f*(b-2))+R(-.031f,.031f);
            var dir = Dir(start+2.4f*b);
            var from = At(t);
            float length = (b<2 ? R(2.7f,4.1f):R(3.7f,5.8f))*Min(1,radius+.19f);
            var elbow = from+length*(dir*.46f+up*.23f);
            var tip = from+length*(dir+up*R(.31f,.74f))+Cross(dir,up)*R(-.95f,.93f);
            Limb(new[]{from,elbow,Vector3.Lerp(elbow,tip,.54f)-up*.37f,tip},
                 new[]{radius*.53f,radius*.34f,radius*.23f,.084f},.48f,9,.097f);
            if (b<4)
            {
                Liana(elbow,tip,Min(length*.71f,from.y*.78f));
                if (b%2==0) Liana(from+up*2,tip-up*.03f,from.y*.67f);
                Rosette(elbow+up*(radius*.29f),R(.71f,1.23f),9,0x69ad45);
            }
            if (b<2)
            {
                Rosette(tip,.96f,9,0x4e9845);
                continue;
            }
            for (int j=0;j<3;j++)
            {
                var c = tip+Dir(j*2.11f)*1.61f+up*R(-.47f,1.2f);
                Limb(new[]{tip-dir*.51f,c},new[]{.156f,.05f},.42f,5);
                for (int i=0;i<11;i++)
                {
                    var span = Dir(i*2.4f+start)*R(1.11f,2.51f)+up*R(-.86f,.96f);
                    Blade(c,span,R(.31f,.72f),R(.46f,.89f),LeafColor(0x448541)*R(.61f,1.25f),4);
                }
            }
        }
        Rosette(At(1),2.3f,12,0x689c41);
        for (int j=0;j<3;j++)
        {
            // Twining aerial roots with alternating heart-shaped leaves.
            float a = R(0,6);
            var vine = new Vector3[17];
            var widths2 = new float[vine.Length];
            for (int i=0;i<vine.Length;i++)
            {
                float t = .6f*i/(vine.Length-1);
                var dir = Dir(a+6*t);
                vine[i] = At(t)+dir*radius*(1.1f-.79f*t+.38f*Exp(-34*t));
                widths2[i] = R(.056f,.115f);
                if (i==0 || Pick(5)==0) continue;
                var side = Cross(dir,up)*(i%2==0 ? 1:-1);
                Blade(vine[i],dir*.36f+side*.44f-up*R(.18f,.63f),.072f,R(.13f,.28f),
                      LeafColor(0x77ba39)*R(.46f,1.18f),4,.43f);
            }
            Limb(vine,widths2,.49f,5);
        }
    }

    readonly List<RainforestLayout.Stand> stands = new();
    readonly List<List<Vector4>> sites = new();
    readonly List<(Vector3 p,float radius)> trunks = new();
    readonly List<float> radii = new();

    void Species(string key,float range,float radius=0,bool lod=false)
    {
        stands.Add(new RainforestLayout.Stand { plant=Save(key,lod:radius>0 || lod),range=range });
        sites.Add(new List<Vector4>());
        radii.Add(radius);
    }
    const int Trees=4, Palms=4, Fans=6, Ferns=9, Flowers=11, Stones=12, Carpet=14;

    void Nursery()
    {
        for (int i=0;i<Trees;i++)
        {
            float radius = new[]{1.24f,.91f,.68f,.45f}[i];
            Tree(radius,new[]{28,26,24,22}[i]);
            Species("Kapok "+(i+1),78,radius);
        }
        for (int i=0;i<2;i++)
        {
            Palm(down*.18f,i==0 ? 1.62f:2.18f,false);
            Species("Feather palm "+(i+1),54);
        }
        for (int i=0;i<3;i++)
        {
            Rosette(down*.22f,R(1.19f,1.87f),12,new[]{0x298956,0x75b542,0x439d5b}[i],i!=1);
            Species("Broad leaves "+(i+1),49,lod:true);
        }
        for (int i=0;i<2;i++)
        {
            Palm(down*.13f,R(.88f,1.26f),true);
            Species("Fern "+(i+1),39);
        }
        Heliconia(down*.13f,1.16f);
        Species("Lobster claws",44);
        for (int i=0;i<2;i++)
        {
            Boulder(down*.19f,new Vector3(1.7f,.96f,1.17f));
            Boulder(right*1.21f,new Vector3(.73f,.49f,.89f));
            if (i==0) Rosette(right*.85f+up*.39f,.62f,9,0x8bbd3e);
            Species("Moss stones "+(i+1),42);
        }
        for (int i=0;i<2;i++)
        {
            for (int j=0;j<4;j++)
            {
                var p = Dir(2.4f*j)*R(.06f,.62f)-up*.126f;
                Rosette(p,R(.26f,.71f),6,i==0 ? 0x9bc449:0x50a535);
            }
            Species("Forest floor "+(i+1),33,lod:true);
        }
    }

    // Read the exact diagonals and margin channel of BuildTideCourt's tiles.
    const float Step=WaterPlayer.GroundSpacing;
    int X,Z,W,H;
    Vector2[] samples;
    const int Res=1024;
    readonly Color32[] map = new Color32[Res*Res];
    void ReadLand(Transform land)
    {
        var patches = land.GetComponentsInChildren<MeshFilter>();
        var bounds = new Bounds(Vector3.zero,Vector3.zero);
        foreach (var patch in patches) bounds.Encapsulate(patch.sharedMesh.bounds);
        X = RoundToInt(bounds.extents.x/Step);
        Z = RoundToInt(bounds.extents.z/Step);
        if (X==0 || Z==0 || bounds.center.x!=0 || bounds.center.z!=0)
            throw new Exception("Expected a centered watershed with non-empty ground.");
        W = 2*X+1;
        H = 2*Z+1;
        samples = new Vector2[W*H];
        var read = new bool[W*H];
        foreach (var patch in patches)
        {
            var mesh = patch.sharedMesh;
            var vertices = mesh.vertices;
            var shade = mesh.colors32;
            for (int i=0;i<vertices.Length;i++)
            {
                var p = vertices[i];
                int k = RoundToInt(p.x/Step)+X+(RoundToInt(p.z/Step)+Z)*W;
                read[k] = true;
                samples[k] = new Vector2(p.y,32*(shade[i].g/255f-.25f));
            }
        }
        if (read.Any(v=>!v)) throw new Exception("Expected the complete watershed.");
        for (int j=0;j<Res;j++)
        for (int i=0;i<Res;i++)
        {
            float x = ((i+.5f)/Res-.5f)*(2*X*Step);
            float z = ((j+.5f)/Res-.5f)*(2*Z*Step);
            var s = Sample(x,z);
            int y = RoundToInt((s.x+16)*(255*255/128f));
            map[j*Res+i] = new Color32(255,255,(byte)(y/255),(byte)(y%255));
        }
    }

    Vector2 Sample(float x,float z)
    {
        float u = Clamp(x/Step+X,0,W-1),v = Clamp(z/Step+Z,0,H-1);
        int i = Min(W-2,(int)u),j = Min(H-2,(int)v);
        int k = j*W+i,step=1;
        u -= i; v -= j;
        if (u+v>1)
        {
            k += W+1;
            step = -1;
            u = 1-u; v = 1-v;
        }
        Vector2 s = samples[k];
        return s+(samples[k+step]-s)*u+(samples[k+W*step]-s)*v;
    }

    void Shade(float x,float z,float radius,float density,bool canopy)
    {
        float dx = Res/(2*X*Step),dz = Res/(2*Z*Step);
        float u = x*dx+Res*.5f-.5f,v = z*dz+Res*.5f-.5f;
        for (int j=Max(0,(int)(v-radius*dz));j<=Min(Res-1,v+radius*dz);j++)
        for (int i=Max(0,(int)(u-radius*dx));i<=Min(Res-1,u+radius*dx);i++)
        {
            float a=(i-u)/(dx*radius),b=(j-v)/(dz*radius);
            float falloff=Max(0,1-a*a-b*b);
            float mask=1-density*falloff*falloff;
            ref var c = ref map[j*Res+i];
            if (canopy) c.r = (byte)Max(16,RoundToInt(c.r*mask));
            else c.g = (byte)Max(27,RoundToInt(c.g*mask));
        }
    }

    void Plant(int kind,float x,float z,float scale)
    {
        float y = Sample(x,z).x;
        sites[kind].Add(new Vector4(x,y,z,scale));
        float r = radii[kind]*scale;
        if (r>0)
        {
            trunks.Add((new Vector3(x,y,z),r));
            Shade(x,z,2.95f*r+.92f,.94f,false);
            Shade(x+1.4f,z-1.8f,6.3f*scale+2*r,.82f,true);
        }
        else
        {
            float w = kind<Fans ? 1.46f:kind<Ferns ? 2.33f:kind<Carpet ? 1.72f:.89f;
            Shade(x,z,w*scale,.78f,false);
            if (kind<Ferns) Shade(x+.46f,z-.49f,3.67f*scale,.43f,true);
        }
    }

    void Clearing()
    {
        // Two framing kapoks, a wet foreground apron and a staggered
        // corridor towards the first uphill fork, in the camera's axes.
        Plant(0,-8.25f,3.15f,1.08f);
        Plant(1,7.8f,4.12f,1.16f);
        // Keep the near bank lush but low where the two paths cross.
        Plant(Stones,-10.9f,-5.5f,1.29f);
        Plant(Stones+1,10.8f,-5.9f,1.23f);
        Plant(Ferns,-9.9f,-5.98f,1.33f);
        Plant(Ferns+1,9.71f,-6.47f,1.42f);
        Plant(1,6.8f,14.8f,1.09f);
        Plant(0,-9.3f,14.7f,1.1f);
        Plant(3,-16.3f,7.8f,1.24f);
        Plant(2,16.2f,11.8f,1.12f);
        Plant(1,-11.1f,-15.4f,1.08f);
        Plant(2,10.8f,-16,1);
        Plant(Palms,-5.1f,6.5f,.91f);
        Plant(Palms+1,11.23f,3.92f,.88f);
        Plant(Fans+2,-6.9f,-4.1f,1.12f);
        Plant(Fans,7.35f,-3.5f,1.25f);
        Plant(Stones,-5.8f,-.31f,1.1f);
        Plant(Stones+1,4.28f,5.3f,.9f);
        Plant(Flowers,5.6f,1.2f,1.26f);
        Plant(Flowers,-5.08f,-2.64f,.88f);
        Plant(Flowers,-4.87f,8.16f,1);
        Plant(Ferns,4.24f,-1.9f,1.14f);
        Plant(Ferns+1,-3.86f,3.72f,1.38f);
        for (int i=0;i<275;i++)
        {
            float z = R(-13,14), x = R(3.7f,13.75f)*(Pick(2)*2-1);
            float edge = 4.2f+.83f*Sin(z*.66f)+.86f*Cos(.93f*z+.34f*x);
            if (Abs(x)<edge) continue;
            int type = Pick(4)==0 ? Fans+Pick(3):Pick(3)==0 ? Ferns+Pick(2):Carpet+Pick(2);
            if (Abs(x)<4.35f || Abs(z+.58f)<1.52f) type=Carpet+Pick(2);
            Plant(type,x,z,R(.55f,1.39f));
        }
    }

    void Scatter()
    {
        Clearing();
        // Keep changes to the trailhead local and seed each layer separately.
        random = new System.Random(137031);
        float east=X*Step, north=Z*Step;
        const float spacing=12.35f;
        bool NearStart(float x,float z) => Abs(x)<15 && Abs(z)<15;
        // Slightly jittered strata keep the dense stands irregular without
        // making unwalkable knots of large solid trunks.
        for (float z=-north+spacing*.5f;z<north;z+=spacing)
        for (float x=-east+spacing*.5f;x<east;x+=spacing)
        {
            float u=x+R(-.42f,.42f)*spacing, v=z+R(-.42f,.42f)*spacing;
            if (Abs(u)>east-1 || Abs(v)>north-1 || NearStart(u,v)) continue;
            // Bake open riverbeds and keep trunks clear of the first fork.
            // No tree moves or changes opacity when the camera turns.
            if (Sample(u,v).y<R(1.75f,4.25f) || R()<.05f) continue;
            if (Abs(u)<6.6f && Abs(v)<66 || Abs(v+5.1f)<10.4f && Abs(u)<64) continue;
            if (trunks.Any(a=>Abs(a.p.z-v)<7 && (a.p.x-u)*(a.p.x-u)+(a.p.z-v)*(a.p.z-v)<49)) continue;
            int kind=Pick(Trees);
            if (PerlinNoise(31+u*.093f,55+v*.093f)<.45f) kind=Max(kind,2);
            Plant(kind,u,v,R(.9f,1.2f));
        }
        random = new System.Random(28114);
        int undergrowth=RoundToInt(4*east*north*.224f);
        for (int i=0;i<undergrowth;i++)
        {
            float x=R(1-east,east-1),z=R(1-north,north-1);
            if (NearStart(x,z)) continue;
            var s = Sample(x,z);
            float grove = PerlinNoise(31+x*.093f,55+z*.093f);
            float verge = s.y+(grove-.5f)*5;
            if (verge<-2.16f || (grove<.23f && R()<.6f)) continue;
            float choice=R();
            int type = choice<.078f ? Palms+Pick(2):choice<.38f ? Fans+Pick(3):
                       choice<.57f ? Ferns+Pick(2):choice<.613f ? Flowers:
                       choice<.71f ? Stones+Pick(2):Carpet+Pick(2);
            // Feather the edges of the two main routes with knee-high plants.
            bool along=Abs(x)<4.1f && Abs(z)<64.1f;
            bool across=Abs(z+1.2f)<4.88f && Abs(x)<64.1f;
            if (verge<.6f || along || across) type=Carpet+Pick(2);
            float scale=R(.59f,1.42f)*(.70f+.53f*grove);
            if (type<Ferns) scale*=Lerp(.47f,.96f,InverseLerp(.65f,5.6f,verge));
            if (type<Fans)
            {
                // Tall palms in the thickest groves, low feather crowns
                // on open ground. The second palm species is taller.
                float groveDepth=InverseLerp(.54f,.81f,grove)*InverseLerp(5,14,verge);
                float crown=(.61f+.2f*scale)*Lerp(.8f,1.7f,groveDepth);
                scale=Min(scale,crown*(type==Palms ? 1:.74f));
            }
            if (type>=Carpet) scale*=.89f;
            Plant(type,x,z,scale);
        }
        // Dense pockets of ferns break up the moss along wet banks.
        for (int i=0;i<undergrowth/4;i++)
        {
            float x=R(1-east,east-1),z=R(1-north,north-1);
            if (NearStart(x,z)) continue;
            float bank=Sample(x,z).y;
            if (bank< -5.6f || bank>2 || PerlinNoise(17+x*.143f,32+z*.143f)<.43f) continue;
            int kind=Ferns+Pick(2);
            Plant(kind,x,z,R(.51f,.85f));
            Plant(Carpet+Pick(2),x+R(-.9f,.9f),z+R(-.9f,.9f),R(.65f,1.17f));
        }
        for (int i=0;i<stands.Count;i++)
        {
            var entry = stands[i];
            entry.sites = sites[i].ToArray();
            stands[i] = entry;
        }
        layout.stands = stands.ToArray();
        layout.groundSize = new Vector2(2*east,2*north);

        var habitat = layout.habitat;
        if (!habitat)
        {
            habitat = new Texture2D(Res,Res,TextureFormat.RGBA32,false,true)
                { name="Forest light and elevation",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear };
            AssetDatabase.AddObjectToAsset(habitat,layout);
        }
        habitat.SetPixels32(map);
        habitat.Apply(false);
        layout.habitat = habitat;
        EditorUtility.SetDirty(habitat);
    }

    Mesh Collision()
    {
        // An open ring of vertical faces for each woody core. The terrain
        // remains the only surface under vertical foot and wake probes.
        const int sides=10;
        foreach (var (p,radius) in trunks)
        {
            int start = points.Count;
            for (int j=0;j<sides;j++)
            {
                var edge = p+Dir(j*2*PI/sides)*radius*1.04f;
                points.Add(edge-up*2);
                points.Add(edge+up*8);
                int k=start+j*2,next=start+(j+1)%sides*2;
                Quad(k,k+1,next+1,next);
            }
        }
        return Save("Trunk cores",false,true);
    }

    void Particle(Vector3 p,int kind,Color color)
    {
        float seed = R();
        int k=Vertex(p,zero,new Vector4(-1,-1,kind,seed),color);
        Vertex(p,zero,new Vector4(1,-1,kind,seed),color);
        Vertex(p,zero,new Vector4(1,1,kind,seed),color);
        Vertex(p,zero,new Vector4(-1,1,kind,seed),color);
        Quad(k,k+1,k+2,k+3);
    }

    void Butterfly(Vector3 p,bool blue)
    {
        float seed = R();
        var wing = new Vector2[]{new(.024f,.22f),new(.45f,.78f),new(.96f,.95f),new(1,.57f),
            new(.86f,.12f),new(.61f,-.09f),new(.79f,-.39f),new(.52f,-.82f),new(.28f,-.74f),new(.014f,-.28f)};
        Color dark = LeafColor(0x0b1a29);
        Color tint = LeafColor(blue ? 0x22d8ff:0xffb329);
        Color inner = LeafColor(blue ? 0x3341ed:0xff5114);
        for (int sign=-1;sign<=1;sign+=2)
        {
            int Wing(Vector2 a,Color c) => Vertex(p,zero,new Vector4(a.x*sign,a.y,2,seed),c);
            int center=Wing(new Vector2(.09f,0),inner);
            for (int j=0;j<wing.Length;j++)
            {
                int k=Wing(wing[j]*.79f,j<6 ? tint:tint*.73f);
                Wing(wing[j]*.86f,dark);
                Wing(wing[j],j==2 || j==7 ? Color.white:dark);
                if (j==0) continue;
                Tri(center,k-3,k);
                Quad(k-3,k-2,k+1,k);
                Quad(k-2,k-1,k+2,k+1);
            }
            int n=Wing(new Vector2(0,.55f),dark);
            Wing(new Vector2(.074f,.11f),dark);
            Wing(new Vector2(0,-.63f),dark);
            Tri(n,n+1,n+2);
        }
    }

    void Weather()
    {
        for (int j=0;j<4700;j++)
            Particle(new Vector3(R(-21,21),R(),R(-21,21)),0,new Color(.71f,.89f,1,R(.58f,1)));
        layout.rainfall = Save("Falling rain",true);
        for (int j=0;j<56;j++)
            Particle(new Vector3(R(-37,37),R(.65f,3.91f),R(-37,37)),1,new Color(.69f,.89f,.84f,.76f));
        // Broad, softly broken shafts through the vapour. Their anchors stay
        // fixed in the clearing and fade out at the edge of the weather cell.
        Particle(new Vector3(-3,0,7),4,new Color(1,.94f,.64f,.39f));
        Particle(new Vector3(4,0,-2),4,new Color(1,.96f,.69f,.31f));
        for (int j=0;j<17;j++) Particle(new Vector3(R(-31,31),0,R(-31,31)),4,
            new Color(1,.97f,.71f,R(.21f,.37f)));
        layout.mist = Save("Forest vapour",true);
        random = new System.Random(91025);
        Butterfly(new Vector3(-3.26f,1.74f,1.8f),true);
        Butterfly(new Vector3(3.82f,1.16f,-2.77f),true);
        Butterfly(new Vector3(1.82f,1.51f,5.26f),false);
        for (int j=0;j<4;j++)
            Butterfly(new Vector3(R(-10,10),R(1.45f,3.16f),R(-10,10)),j%3!=0);
        for (int j=0;j<47;j++)
            Particle(new Vector3(R(-13,13),R(.54f,2.77f),R(-13,13)),3,new Color(1,.91f,.34f));
        layout.wildlife = Save("Morphos and midges",true);
    }

    static T Source<T>(string path) where T:UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!asset) throw new Exception("Missing rainforest asset "+path);
        return asset;
    }

    static Material Surface(string file,string shader,Texture2D habitat)
    {
        string path = "Assets/Game/Materials/"+file+".mat";
        var program = Shader.Find("What Water Becomes/"+shader);
        if (!program || ShaderUtil.ShaderHasError(program)) throw new Exception("Check "+shader);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(program);
            AssetDatabase.CreateAsset(m,path);
        }
        m.shader = program;
        m.SetTexture("_Habitat",habitat);
        if (m.HasProperty("_Moss")) m.SetTexture("_Moss",Source<Texture2D>(Textures+"Moss.png"));
        if (m.HasProperty("_Bark"))
        {
            m.SetTexture("_Bark",Source<Texture2D>(Textures+"FlutedBark.png"));
            m.enableInstancing = true;
        }
        if (m.HasProperty("_BaseMap"))
        {
            m.SetTexture("_BaseMap",Source<Texture2D>(Textures+"LeafLitter.png"));
            m.SetTextureScale("_BaseMap",Vector2.one/5.6f);
            m.SetColor("_BaseColor",new Color(.91f,.96f,.95f,1));
        }
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    public static string Main()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.isDirty || scene.path!="Assets/Game/Scenes/InGameScene.unity" ||
            SceneManager.sceneCount!=1) throw new Exception("Open the saved InGameScene by itself in Edit Mode.");
        return new PlantRainforest().Build(scene);
    }

    string Build(Scene scene)
    {
        var land = GameObject.Find("Tide Court/01 - Watershed").transform;
        var root = land.parent;
        ReadLand(land);
        var node = root.Find("02 - Rainforest");
        if (!node)
        {
            node = new GameObject("02 - Rainforest").transform;
            node.SetParent(root,false);
        }
        T Get<T>() where T:Component => node.TryGetComponent<T>(out var existing) ? existing:node.gameObject.AddComponent<T>();
        var forest = Get<Rainforest>();
        forest.enabled = false;
        var solid = Get<MeshCollider>();
        solid.sharedMesh = null;

        layout=AssetDatabase.LoadAssetAtPath<RainforestLayout>(Path);
        if (!layout)
        {
            layout=ScriptableObject.CreateInstance<RainforestLayout>();
            AssetDatabase.CreateAsset(layout,Path);
        }
        foreach (var m in AssetDatabase.LoadAllAssetsAtPath(Path).OfType<Mesh>()) library.Add(m.name,m);
        Nursery();
        random = new System.Random(73107);
        Scatter();
        random = new System.Random(517321);
        Weather();
        solid.sharedMesh = Collision();
        EditorUtility.SetDirty(layout);
        AssetDatabase.SaveAssetIfDirty(layout);
        forest.layout = layout;
        forest.player = GameObject.Find("JJudy").transform;
        forest.foliage = Surface("Rainforest","Rainforest",layout.habitat);
        forest.atmosphere = Surface("CanopyWeather","Canopy Weather",layout.habitat);
        Surface("PrototypeFloor","Prototype Floor",layout.habitat);
        var sound = Get<AudioSource>();
        sound.clip = Source<AudioClip>("Assets/Game/Audio/CanopyRain.wav");
        sound.playOnAwake = true;
        sound.loop = true;
        sound.volume = .19f;
        sound.spatialBlend = 0;
        forest.rain = sound;
        forest.enabled = true;

        var view = Camera.main;
        // Raise the eye and shorten its horizontal reach. The wider lens
        // keeps the water body at its original size in the frame.
        view.fieldOfView = 53;
        var pivot = forest.player.position+up*.97f;
        var rotation = root.rotation*Quaternion.Euler(48,0,0);
        view.transform.SetPositionAndRotation(pivot-rotation*forward*18,rotation);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save the planted scene.");
        return $"{stands.Count} species, {trunks.Count} trunks, {sites.Sum(s=>s.Count)} planting sites";
    }
}
