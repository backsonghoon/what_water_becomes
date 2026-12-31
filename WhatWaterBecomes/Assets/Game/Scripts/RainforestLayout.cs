using UnityEngine;

namespace WhatWaterBecomes
{
    // PlantRainforest bakes one copy of each plant, its planting sites and
    // a shared map of canopy light, ground contact and terrain height.
    [PreferBinarySerialization]
    public sealed class RainforestLayout : ScriptableObject
    {
        [System.Serializable]
        public struct Stand
        {
            public Mesh plant;
            public Vector4[] sites; // x,y,z in court space, uniform scale
            public float range;
        }

        public Stand[] stands;
        public Mesh rainfall;
        public Mesh wildlife;
        public Mesh mist;
        public Texture2D habitat;
        public Vector2 groundSize; // Width and depth represented by the habitat map.
    }
}
