using UnityEngine;

namespace WhatWaterBecomes
{
    // The launch transfers pressure at the pre-Move footprint. The wave is
    // part of the stream. Only the detached spray continues through air.
    internal static class DashWave
    {
        public static void Launch(WaterSplash spray, Vector3 start, Vector3 forward)
        {
            var water = spray.Wake;
            if (!water.Terrain.Surface(start,out float y))
            {
                water.Scatter(start,forward*7,.8f,14);
                return;
            }
            start.y = y;
            water.Impulse(start,.87f);
            var right = Vector3.Cross(Vector3.up,forward);
            for (int i=0;i<32;i++)
            {
                float x = spray.Range(-1,1);
                var outward = (right*x-forward*spray.Range(.18f,.97f)).normalized;
                var p = start+outward*spray.Range(.21f,.68f);
                if (water.Terrain.Read(p).mm==0) continue;
                p.y += .05f;
                var v = outward*spray.Range(1.9f,5.8f)+Vector3.up*spray.Range(2.1f,6.25f);
                if (i%5==0) spray.Fling(p,v*.44f,v,y,spray.Range(.07f,.12f));
                else spray.WakeBead(p,v,y,spray.Range(.035f,.084f),p-start);
            }
        }
    }
}
