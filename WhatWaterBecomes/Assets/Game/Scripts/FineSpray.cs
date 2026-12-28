using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhatWaterBecomes
{
    // One indexed quad per small ellipsoid. The shader projects its two radii
    // for the current camera. Entrained air scatters light in the fast mist.
    internal sealed class FineSpray
    {
        internal struct Corner
        {
            public Vector3 center, axis;
            public Vector2 radii;
            public float air;
        }

        public NativeArray<Corner> corners;
        readonly Mesh mesh;
        readonly MeshRenderer display;

        public FineSpray(WaterSplash owner, Material water, int capacity)
        {
            var root = new GameObject("Fine spray") { layer = owner.gameObject.layer };
            root.transform.SetParent(owner.transform,false);
            display = root.AddComponent<MeshRenderer>();
            display.enabled = false;
            display.sharedMaterial = water;
            display.shadowCastingMode = ShadowCastingMode.Off;
            var properties = new MaterialPropertyBlock();
            properties.SetFloat("_Spray",3);
            display.SetPropertyBlock(properties);

            corners = new NativeArray<Corner>(capacity*4,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            mesh = new Mesh { name = "Fine spray", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(corners.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,1));
            var indices = new ushort[capacity*6];
            for (int i=0, j=0; i<corners.Length; i+=4)
            {
                indices[j++] = (ushort)i;
                indices[j++] = (ushort)(i+1);
                indices[j++] = (ushort)(i+2);
                indices[j++] = (ushort)i;
                indices[j++] = (ushort)(i+2);
                indices[j++] = (ushort)(i+3);
            }
            mesh.SetIndexBufferParams(indices.Length,IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices,0,0,indices.Length);
            mesh.subMeshCount = 1;
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        // The splash builder fills the projected quads alongside the solid beads.
        internal struct Buffer
        {
            public NativeArray<Corner> corners;
            public Bounds bounds;
            public float extent;
            public int count;

            public void Add(Vector3 center, Vector3 axis, float radius, float ratio, float air=0)
            {
                float width = radius/Mathf.Sqrt(ratio), length = radius*ratio;
                if (count==0) bounds = new Bounds(center,Vector3.zero);
                else bounds.Encapsulate(center);
                extent = Mathf.Max(extent,Mathf.Max(width,length));
                var corner = new Corner { center=center, axis=axis, radii=new Vector2(-width,-length), air=air };
                corners[count++] = corner;
                corner.radii.y = length;
                corners[count++] = corner;
                corner.radii.x = width;
                corners[count++] = corner;
                corner.radii.y = -length;
                corners[count++] = corner;
            }
        }

        public void Draw(int count, Bounds bounds)
        {
            if (count==0 && !display.enabled) return;
            display.enabled = count>0;
            if (count>0) mesh.SetVertexBufferData(corners,0,0,count);
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,count/4*6) {
                vertexCount=count, bounds=bounds
            },MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = bounds;
        }

        public void Dispose()
        {
            if (corners.IsCreated) corners.Dispose();
            if (mesh) Object.Destroy(mesh);
        }
    }
}
