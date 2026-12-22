using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using UnityEngine;

namespace WhatWaterBecomes
{
    // One upper walk and the basin below it. Project the static collision
    // triangles once so a wave can cross mesh seams without crossing a
    // cliff. The underside of a vault opens a second path at basin level.
    [BurstCompile]
    internal struct WaterTerrain
    {
        public const float Cell = .10f;
        public const float Riser = .29f;
        public const float LevelTolerance = .03f;
        public const byte Solid = byte.MaxValue;
        struct Sample
        {
            public float rise;
            public byte basin, walk;
        }
        NativeArray<Sample> cells;
        readonly int x0, z0, width, height;
        public readonly float floor;

        public WaterTerrain(Bounds field)
        {
            floor = field.max.y;
            var center = field.center;
            center.y = floor+field.extents.y;
            var objects = Physics.OverlapBox(center,field.extents+Vector3.up*field.size.magnitude,
                Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var area = new Bounds(center,Vector3.zero);
            var decks = new List<MeshCollider>();
            foreach (var c in objects)
            {
                if (c is not MeshCollider deck || deck.attachedRigidbody ||
                    !deck.sharedMesh || !deck.sharedMesh.isReadable) continue;
                decks.Add(deck);
                area.Encapsulate(deck.bounds);
            }
            x0 = Mathf.FloorToInt(area.min.x/Cell)-2;
            z0 = Mathf.FloorToInt(area.min.z/Cell)-2;
            width = Mathf.CeilToInt(area.max.x/Cell)-x0+3;
            height = Mathf.CeilToInt(area.max.z/Cell)-z0+3;
            cells = new NativeArray<Sample>(width*height,Allocator.Persistent);
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            foreach (var deck in decks)
            {
                var mesh = deck.sharedMesh;
                mesh.GetVertices(vertices);
                var matrix = deck.transform.localToWorldMatrix;
                for (int j=0;j<vertices.Count;j++)
                {
                    var v = matrix.MultiplyPoint3x4(vertices[j]);
                    vertices[j] = new Vector3(v.x/Cell-x0,v.y-floor,v.z/Cell-z0);
                }
                for (int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    mesh.GetTriangles(indices,sub);
                    for (int j=0;j<indices.Count;j+=3)
                        Project(vertices[indices[j]],vertices[indices[j+1]],vertices[indices[j+2]]);
                }
            }
            Edges(ref this);
        }

        void Project(Vector3 a, Vector3 b, Vector3 c)
        {
            var u = b-a;
            var v = c-a;
            float area = u.z*v.x-u.x*v.z;
            if (Mathf.Abs(area)<.0001f) return;
            var lo = Vector3.Min(a,Vector3.Min(b,c));
            var hi = Vector3.Max(a,Vector3.Max(b,c));
            int x1 = Mathf.FloorToInt(hi.x+.001f), z1 = Mathf.FloorToInt(hi.z+.001f);
            int first = Mathf.CeilToInt(lo.x-.001f);
            for (int z=Mathf.CeilToInt(lo.z-.001f);z<=z1;z++)
                for (int x=first;x<=x1;x++)
                {
                    float p = ((z-a.z)*v.x-(x-a.x)*v.z)/area;
                    float q = ((x-a.x)*u.z-(z-a.z)*u.x)/area;
                    if (p<-.0001f || q<-.0001f || p+q>1.0001f) continue;
                    int i = z*width+x;
                    var cell = cells[i];
                    float y = a.y+p*u.y+q*v.y;
                    if (area>0) cell.rise = Mathf.Max(cell.rise,y);
                    else if (y>.1f) cell.basin = 1;
                    cells[i] = cell;
                }
        }

        [BurstCompile]
        static void Edges(ref WaterTerrain map)
        {
            int w = map.width;
            var grid = map.cells;
            for (int i=0;i<grid.Length;i++)
            {
                var s = grid[i];
                bool raised = s.rise>LevelTolerance;
                s.basin = raised && s.basin==0 ? Solid : (byte)0;
                s.walk = raised ? (byte)0 : Solid;
                grid[i] = s;
            }
            for (int i=w+1;i<grid.Length-w-1;i++)
            {
                var s = grid[i];
                // Reflect the lower wave from piers. Leave a dry sample
                // on either side of a drop higher than an ordinary riser.
                for (int z=-1;z<=1;z++)
                    for (int x=-1;x<=1;x++)
                    {
                        var n = grid[i+z*w+x];
                        if (s.basin!=Solid && n.basin==Solid)
                            s.basin += (byte)(x*z==0 ? 4 : 1);
                        if (Mathf.Abs(n.rise-s.rise)>Riser) s.walk = Solid;
                    }
                grid[i] = s;
            }
        }

        Sample Read(int x, int z)
        {
            x -= x0;
            z -= z0;
            return (uint)x<width && (uint)z<height ? cells[z*width+x] : new Sample { walk=Solid };
        }

        public int Weight(int x, int z, bool raised)
        {
            var sample = Read(x,z);
            return raised ? sample.walk : sample.basin;
        }

        public float Height(int x, int z) => floor+Read(x,z).rise;
        public float Height(Vector3 p) => Height(Mathf.RoundToInt(p.x/Cell),Mathf.RoundToInt(p.z/Cell));

        // Follow the waterline along a ramp or a flight of stairs. At
        // basin level pass under a vault, but stop at its supporting piers.
        public float Spread(Vector3 point, Vector3 side, float reach, bool raised=true, float inset=0)
        {
            float previous = point.y;
            for (float r=Cell; r<reach+Cell; r+=Cell)
            {
                var p = point+side*r;
                var sample = Read(Mathf.RoundToInt(p.x/Cell),Mathf.RoundToInt(p.z/Cell));
                float y = floor+sample.rise;
                bool blocked = raised ? Mathf.Abs(y-previous)>Riser : sample.basin==Solid;
                // A crest has width. Adjacent rays can straddle a concave
                // corner even if both run entirely along the upper deck.
                if (raised && inset>0 && sample.rise>LevelTolerance && sample.walk==Solid)
                    blocked = true;
                if (blocked) return Mathf.Max(0,Mathf.Clamp(r-.5f*Cell,.13f,reach)-inset);
                previous = y;
            }
            return reach;
        }

        public void Dispose()
        {
            if (cells.IsCreated) cells.Dispose();
        }
    }
}
