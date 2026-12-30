using Unity.Burst;
using Unity.Collections;
using UnityEngine;
using Unity.Mathematics;

namespace WhatWaterBecomes
{
    // The texture follows the observer. Wake coordinates stay fixed in
    // the valley even when a smaller or larger part is visible.
    [BurstCompile]
    internal sealed class ShallowBasin
    {
        // Keep a wave visible out beyond the runoff from an entire slope.
        // On handhelds reduce the upload area at the same physical spacing.
#if UNITY_STANDALONE
        public const int Resolution = 640;
#else
        public const int Resolution = 480;
#endif
        const float Cell = WaterTerrain.Cell;
        static readonly int State = Shader.PropertyToID("_BasinState");
        static readonly int Window = Shader.PropertyToID("_BasinWindow");
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly MeshRenderer sheet;
        readonly Texture2D texture;
        public NativeArray<half2> image;
        public int X { get; private set; }
        public int Z { get; private set; }
        public bool Drawing { get; private set; }

        public ShallowBasin(MeshRenderer renderer, Texture2D currents)
        {
            sheet = renderer;
            block.SetTexture("_RiverState",currents);
            block.SetFloat("_HasFlow",1);
            sheet.SetPropertyBlock(block);
            texture = new Texture2D(Resolution,Resolution,TextureFormat.RGHalf,false,true) {
                name = "Shallow water height and foam", hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
        }

        public void Follow(Vector3 center)
        {
            X = Mathf.RoundToInt(center.x/Cell)-Resolution/2;
            Z = Mathf.RoundToInt(center.z/Cell)-Resolution/2;
        }

        public void Begin()
        {
            // Write straight into the texture. No full-frame CPU pass to
            // reconstruct slopes or quantise the signed height.
            image = texture.GetRawTextureData<half2>();
            Clear(ref image);
        }

        [BurstCompile]
        static void Clear(ref NativeArray<half2> values)
        {
            for (int i=0;i<values.Length;i++) values[i] = default;
        }

        public void Draw(bool active)
        {
            if (!sheet || (!active && !Drawing)) return;
            if (active)
            {
                image = default;
                texture.Apply(false,false);
                block.SetTexture(State,texture);
                block.SetVector(Window,new Vector4((X+Resolution/2)*Cell,(Z+Resolution/2)*Cell,
                                                   1/(Resolution*Cell),.5f/Resolution));
            }
            else block.SetVector(Window,Vector4.zero);
            sheet.SetPropertyBlock(block);
            Drawing = active;
        }

        public void Dispose()
        {
            if (sheet) sheet.SetPropertyBlock(null);
            Object.Destroy(texture);
        }
    }
}
