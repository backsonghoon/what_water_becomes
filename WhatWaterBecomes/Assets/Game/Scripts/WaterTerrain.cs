using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace WhatWaterBecomes
{
    // The water surface owns its wet mask. Project only the river triangles,
    // then subtract blocks that pierce the column. A dry ridge never acquires
    // a simulated surface, even when it lies below a different reach.
    [BurstCompile]
    internal struct WaterTerrain
    {
        public const float Cell = .1f;
        public const float Depth = WaterPlayer.BasinDepth;
        const int Shift = 5, Size = 1<<Shift, Mask = Size-1;
        public const float MinDepth = .016f;

        public struct Sample
        {
            public half stage;
            public ushort node, b, c;
            public byte wb, wc;
            public byte mm;
            public byte shore;
            public float Column => mm*.001f;
        }

        NativeArray<int> tiles;
        public NativeArray<float> rise;
        NativeList<Sample> cells;
        readonly int x0, z0, width, height;

        public WaterTerrain(ValleyRiver river, Mesh mesh, Vector3[] vertices, Vector4[] data, ref RunoffGrid ground)
        {
            if (mesh.vertexCount>ushort.MaxValue) throw new System.ArgumentException("Split the river graph above 65535 vertices.");
            var area = river.GetComponent<MeshRenderer>().bounds;
            x0 = Mathf.FloorToInt(area.min.x/Cell)-2;
            z0 = Mathf.FloorToInt(area.min.z/Cell)-2;
            width = (Mathf.CeilToInt(area.max.x/Cell)-x0+3+Mask)>>Shift;
            height = (Mathf.CeilToInt(area.max.z/Cell)-z0+3+Mask)>>Shift;
            rise = new NativeArray<float>(mesh.vertexCount,Allocator.Persistent);
            tiles = new NativeArray<int>(width*height,Allocator.Persistent);
            cells = new NativeList<Sample>(mesh.vertexCount*80,Allocator.Persistent);
            using var points = new NativeArray<Vector3>(vertices,Allocator.TempJob);
            using var uv = new NativeArray<Vector4>(data,Allocator.TempJob);
            using var faces = new NativeArray<int>(mesh.triangles,Allocator.TempJob);
            Raster(ref this,points,faces,uv,river.transform.localToWorldMatrix,true);
            foreach (var deck in river.terrain)
            {
                if (!deck || !deck.sharedMesh) continue;
                using var snapshot = Mesh.AcquireReadOnlyMeshData(deck.sharedMesh);
                var solid = snapshot[0];
                using var v = new NativeArray<Vector3>(solid.vertexCount,Allocator.TempJob,NativeArrayOptions.UninitializedMemory);
                using var t = new NativeArray<int>(solid.GetSubMesh(0).indexCount,Allocator.TempJob,NativeArrayOptions.UninitializedMemory);
                solid.GetVertices(v);
                solid.GetIndices(t,0);
                var frame = deck.transform.localToWorldMatrix;
                RunoffGrid.Raster(ref ground,v,t,frame);
                if (deck.bounds.Intersects(area)) Raster(ref this,v,t,uv,frame,false);
            }
            cells.TrimExcess();
            Edges(ref this);
        }

        [BurstCompile]
        static void Raster(ref WaterTerrain map, in NativeArray<Vector3> verts, in NativeArray<int> faces,
                           in NativeArray<Vector4> uv, in Matrix4x4 frame, bool water)
        {
            var v = verts;
            for (int i=0;i<v.Length;i++)
            {
                var p = frame.MultiplyPoint3x4(v[i]);
                v[i] = new Vector3(p.x/Cell-map.x0,p.y,p.z/Cell-map.z0);
            }
            for (int i=0;i<faces.Length;i+=3)
            {
                int ia = faces[i], ib = faces[i+1], ic = faces[i+2];
                var a = v[ia]; var b = v[ib]; var c = v[ic];
                var u = b-a;
                var w = c-a;
                float area = u.z*w.x-u.x*w.z;
                if (area<.0001f) continue;
                var lo = Vector3.Min(a,Vector3.Min(b,c));
                var hi = Vector3.Max(a,Vector3.Max(b,c));
                int left = Mathf.Max(0,Mathf.CeilToInt(lo.x-.001f)), start = Mathf.Max(0,Mathf.CeilToInt(lo.z-.001f));
                int right = Mathf.Min(map.width*Size-1,Mathf.FloorToInt(hi.x+.001f));
                int end = Mathf.Min(map.height*Size-1,Mathf.FloorToInt(hi.z+.001f));
                for (int z=start;z<=end;z++)
                for (int x=left;x<=right;x++)
                {
                    int key = (z>>Shift)*map.width+(x>>Shift);
                    int slot = map.tiles[key]-1;
                    if (!water && slot<0) continue;
                    float p = ((z-a.z)*w.x-(x-a.x)*w.z)/area;
                    float q = ((x-a.x)*u.z-(z-a.z)*u.x)/area;
                    float r = 1-p-q;
                    if (p<-.0001f || q<-.0001f || r<-.0001f) continue;
                    float y = a.y+p*u.y+q*w.y;
                    int offset = (z&Mask)*Size+(x&Mask);
                    if (water)
                    {
                        float d = uv[ia].z*r+uv[ib].z*p+uv[ic].z*q;
                        if (d<MinDepth) continue;
                        if (slot<0)
                        {
                            slot = map.cells.Length;
                            map.tiles[key] = slot+1;
                            map.cells.Resize(slot+Size*Size,NativeArrayOptions.ClearMemory);
                        }
                        // Keep the largest coefficient implicit. Querying a
                        // moving waterline now interpolates the same face as
                        // the renderer instead of jumping by one coarse cell.
                        int first=ia, second=ib, third=ic;
                        float wb=p, wc=q;
                        if (p>r && p>q) { first=ib; second=ia; wb=r; }
                        else if (q>r) { first=ic; third=ia; wc=r; }
                        map.cells[slot+offset] = new Sample { stage=(half)y,
                            node=(ushort)first, b=(ushort)second, c=(ushort)third,
                            wb=(byte)math.round(math.saturate(wb)*255),
                            wc=(byte)math.round(math.saturate(wc)*255), mm=Millimetres(d) };
                    }
                    else
                    {
                        var s = map.cells[slot+offset];
                        if (s.mm==0) continue;
                        float depth = (float)s.stage-y;
                        if (depth<s.Column) s.mm = Millimetres(depth);
                        map.cells[slot+offset] = s;
                    }
                }
            }
        }

        static byte Millimetres(float d) => d<MinDepth ? (byte)0 : (byte)Mathf.Min(255,Mathf.RoundToInt(d*1000));

        [BurstCompile]
        static void Edges(ref WaterTerrain map)
        {
            for (int k=0;k<map.tiles.Length;k++)
            {
                int first = map.tiles[k]-1;
                if (first<0) continue;
                int x0 = k%map.width*Size, z0 = k/map.width*Size;
                for (int i=0;i<Size*Size;i++)
                {
                    var s = map.cells[first+i];
                    if (s.mm==0) continue;
                    int x = x0+(i&Mask), z = z0+(i>>Shift);
                    for (int dz=-1;dz<=1;dz++)
                    for (int dx=-1;dx<=1;dx++)
                    {
                        var n = map.Local(x+dx,z+dz);
                        if (n.mm==0 || Mathf.Abs(n.mm-s.mm)>9) s.shore = 1;
                    }
                    map.cells[first+i] = s;
                }
            }
        }

        Sample Local(int x,int z)
        {
            int tx = x>>Shift, tz = z>>Shift;
            if ((uint)tx>=width || (uint)tz>=height) return default;
            int slot = tiles[tz*width+tx]-1;
            return slot<0 ? default : cells[slot+(z&Mask)*Size+(x&Mask)];
        }

        public Sample Read(int x,int z) => Local(x-x0,z-z0);
        public Sample Read(Vector3 p) => Read(Mathf.RoundToInt(p.x/Cell),Mathf.RoundToInt(p.z/Cell));

        // The coarse grid is rotated relative to the fine mask. At the
        // shoreline nearest-cell rounding may pick a dry point. Accept
        // only neighbouring samples owned by the same coarse node.
        public float ColumnAtNode(Vector3 point,int node)
        {
            int x=Mathf.RoundToInt(point.x/Cell),z=Mathf.RoundToInt(point.z/Cell);
            var s=Read(x,z);
            if (s.node==node && s.mm>0) return s.Column;
            float depth=0;
            for (int j=-1;j<=1;j++)
            for (int i=-1;i<=1;i++)
            {
                var n=Read(x+i,z+j);
                if (n.node==node) depth=Mathf.Max(depth,n.Column);
            }
            return depth;
        }

        // Keep the immutable bed and wet mask separate from the delivered
        // volume. All copies of the terrain see the same live stage.
        public float Level(Sample s)
        {
            if (s.mm==0) return s.stage;
            float a=rise[s.node];
            return (float)s.stage+a+((rise[s.b]-a)*s.wb+(rise[s.c]-a)*s.wc)*(1f/255);
        }

        public bool Surface(Vector3 p, out float level)
        {
            var s = Read(p);
            level = Level(s);
            return s.mm>0 && p.y<level+.016f && p.y>=(float)s.stage-s.Column-.115f;
        }

        public bool Wet(Vector3 p) => Surface(p,out _);

        // Probe from above the valley for the camera, jet range and dry
        // contacts. Do not store a second map of the mountains.
        public float Height(Vector3 p,float fallback=WaterPlayer.FoundationHeight)
        {
            p.y = 96;
            return Physics.Raycast(p,Vector3.down,out var hit,110,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) && hit.collider is not CharacterController ? hit.point.y : fallback;
        }

        public float Spread(Vector3 point, Vector3 side, float reach, float inset=0)
        {
            var s = Read(point);
            if (s.mm==0) return 0;
            for (float r=Cell;r<=reach+inset;r+=Cell)
            {
                var n = Read(point+side*r);
                if (n.mm==0 || Mathf.Abs(Level(n)-Level(s))>.24f)
                    return Mathf.Clamp(r-Cell-inset,0,reach);
            }
            return reach;
        }

        public void Dispose()
        {
            if (tiles.IsCreated) tiles.Dispose();
            if (rise.IsCreated) rise.Dispose();
            if (cells.IsCreated) cells.Dispose();
        }
    }
}
