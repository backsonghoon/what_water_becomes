using Unity.Burst;
using Unity.Collections;
using UnityEngine;

namespace WhatWaterBecomes
{
    // A read-only copy of the course vertices, shared across all the effects.
    // The small ripples subdivide the original triangles in the same frame.
    // No depth, flow or wet mask is stored on the terrain.
    [BurstCompile]
    internal struct WaterTerrain
    {
        const float Spacing = WaterPlayer.GroundSpacing;
        public const float Cell = Spacing/8;
        [ReadOnly] NativeArray<float> heights;
        Matrix4x4 local;
        int left, bottom, width, rows;
        float originY;

        public WaterTerrain(Transform course)
        {
            this = default;
            local = course ? course.worldToLocalMatrix : Matrix4x4.identity;
            if (!course) return;
            originY = course.position.y;
            var tiles = course.GetComponentsInChildren<MeshCollider>();
            if (tiles.Length==0) return;
            // BuildTideCourt writes all patches in the same local coordinates,
            // with a shared row of vertices along each tile boundary.
            var bounds = new Bounds(Vector3.zero,Vector3.zero);
            int capacity = 0;
            foreach (var tile in tiles)
            {
                var mesh = tile.sharedMesh;
                if (!mesh) continue;
                bounds.Encapsulate(mesh.bounds);
                capacity = Mathf.Max(capacity,mesh.vertexCount);
            }
            if (capacity==0) return;
            left = Mathf.RoundToInt(bounds.min.x/Spacing);
            bottom = Mathf.RoundToInt(bounds.min.z/Spacing);
            width = Mathf.RoundToInt(bounds.max.x/Spacing)-left+1;
            rows = Mathf.RoundToInt(bounds.max.z/Spacing)-bottom+1;
            heights = new NativeArray<float>(width*rows,Allocator.Persistent);
            using var vertices = new NativeArray<Vector3>(capacity,Allocator.TempJob,NativeArrayOptions.UninitializedMemory);
            foreach (var tile in tiles)
            {
                if (!tile.sharedMesh) continue;
                using var data = Mesh.AcquireReadOnlyMeshData(tile.sharedMesh);
                var points = vertices.GetSubArray(0,data[0].vertexCount);
                data[0].GetVertices(points);
                Copy(ref this,points);
            }
        }

        [BurstCompile]
        static void Copy(ref WaterTerrain map,in NativeArray<Vector3> points)
        {
            for (int i=0;i<points.Length;i++)
            {
                var v = points[i];
                int x = Mathf.RoundToInt(v.x/Spacing)-map.left;
                int z = Mathf.RoundToInt(v.z/Spacing)-map.bottom;
                map.heights[z*map.width+x] = v.y;
            }
        }

        public Vector3 Local(Vector3 p) => local.MultiplyPoint3x4(p);
        public Vector3 Direction(Vector3 v) => local.MultiplyVector(v);

        // The two faces of each quad share the (-X,+Z) to (+X,-Z)
        // diagonal. Bilinear interpolation would float above concave seams.
        public float Sample(float x,float z,out Vector3 normal)
        {
            normal = Vector3.up;
            if (!heights.IsCreated) return 0;
            x = Mathf.Clamp(x/Spacing-left,0,width-1);
            z = Mathf.Clamp(z/Spacing-bottom,0,rows-1);
            int i = Mathf.Min(width-2,Mathf.FloorToInt(x));
            int j = Mathf.Min(rows-2,Mathf.FloorToInt(z));
            float u = x-i, v = z-j;
            int k = i+j*width, step = 1;
            if (u+v>1)
            {
                k += width+1;
                step = -1;
                u = 1-u;
                v = 1-v;
            }
            float y = heights[k];
            float dx = heights[k+step]-y, dz = heights[k+width*step]-y;
            normal = new Vector3(-dx*step,Spacing,-dz*step);
            return y+u*dx+v*dz;
        }

        public float Height(Vector3 point)
        {
            var p = Local(point);
            return originY+Sample(p.x,p.z,out _);
        }

        public void Dispose()
        {
            if (heights.IsCreated) heights.Dispose();
        }
    }
}
