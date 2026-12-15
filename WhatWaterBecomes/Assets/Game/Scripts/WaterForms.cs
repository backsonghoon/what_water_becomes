using UnityEngine;

namespace WhatWaterBecomes
{
    // Keys map directly to these one-based indices. Every profile samples the
    // same material coordinate s in [0,1], from the lower pole to the upper one.
    internal static class WaterForms
    {
        public const int Count = 9;
        public const int Ball = 1, Sword = 2, Spear = 3, Axe = 4, Hammer = 5;
        public const int Scythe = 6, Mace = 7, Bow = 8, Trident = 9;

        public static readonly float[] Height = { 0, 2, 7.6f, 8.5f, 6.4f, 5.8f, 7.2f, 6.5f, 7, 7.7f };
        public static readonly float[] Tilt = { 0, 48, 48, 51, 35, 33, 30, 41, 15, 37 };
        public static readonly float[] Frame = { 0, 4.72f, 7.15f, 7.65f, 7.45f, 7.3f, 7.86f, 7.42f, 8.7f, 8.45f };

        // s, half width, half depth before final volume normalization.
        static readonly Vector3[][] Profile =
        {
            null, null, // zero is unused, the ball is analytic
            new Vector3[] {
                new(0,0,0),new(.006f,.116f,.136f),new(.023f,.21f,.228f),new(.042f,.19f,.214f),
                new(.061f,.124f,.155f),new(.069f,.148f,.175f),new(.081f,.126f,.16f),
                new(.147f,.106f,.146f),new(.203f,.122f,.152f),new(.211f,.16f,.186f),
                new(.219f,.162f,.191f),new(.227f,.276f,.258f),new(.237f,.62f,.25f),
                new(.248f,.86f,.202f),new(.253f,.911f,.183f),new(.259f,.86f,.213f),
                new(.267f,.58f,.258f),new(.274f,.411f,.277f),new(.29f,.353f,.261f),
                new(.319f,.375f,.245f),new(.335f,.352f,.23f),new(.382f,.311f,.217f),
                new(.64f,.284f,.186f),new(.844f,.242f,.163f),new(.9f,.212f,.144f),
                new(.95f,.132f,.101f),new(1,0,0)
            },
            new Vector3[] {
                new(0,0,0),new(.043f,.19f,.19f),new(.06f,.12f,.12f),new(.067f,.152f,.152f),
                new(.079f,.116f,.116f),new(.365f,.098f,.098f),new(.37f,.135f,.135f),
                new(.38f,.132f,.132f),new(.39f,.102f,.102f),new(.623f,.102f,.102f),
                new(.638f,.175f,.175f),new(.655f,.128f,.128f),new(.683f,.166f,.166f),
                new(.702f,.138f,.134f),new(.723f,.426f,.16f),new(.74f,.372f,.17f),
                new(.804f,.322f,.16f),new(.905f,.155f,.105f),new(1,0,0)
            },
            new Vector3[] {
                new(0,0,0),new(.027f,.25f,.23f),new(.055f,.153f,.153f),new(.079f,.187f,.187f),
                new(.104f,.146f,.146f),new(.34f,.18f,.18f),new(.36f,.234f,.22f),
                new(.386f,.149f,.149f),new(.666f,.156f,.156f),new(.697f,.272f,.24f),
                new(.736f,.235f,.22f),new(.754f,.504f,.29f),new(.766f,1.36f,.27f),
                new(.788f,1.6f,.32f),new(.83f,1.68f,.346f),new(.88f,1.588f,.312f),
                new(.9f,1.29f,.263f),new(.916f,.43f,.26f),new(.933f,.24f,.24f),
                new(.954f,.22f,.22f),new(1,0,0)
            },
            new Vector3[] {
                new(0,0,0),new(.019f,.265f,.26f),new(.046f,.279f,.271f),
                new(.066f,.159f,.158f),new(.09f,.186f,.18f),new(.4f,.185f,.175f),
                new(.421f,.246f,.221f),new(.442f,.163f,.16f),new(.646f,.17f,.17f),
                new(.682f,.31f,.253f),new(.719f,.315f,.251f),new(.731f,1.31f,.335f),
                new(.756f,1.47f,.412f),new(.939f,1.47f,.412f),new(.962f,1.31f,.332f),
                new(.977f,.265f,.221f),new(.99f,.237f,.225f),new(1,0,0)
            },
            new Vector3[] {
                new(0,0,0),new(.047f,.178f,.17f),new(.065f,.121f,.12f),new(.079f,.17f,.169f),
                new(.095f,.132f,.13f),new(.31f,.132f,.13f),new(.33f,.165f,.156f),
                new(.35f,.113f,.117f),new(.73f,.123f,.122f),new(.762f,.17f,.17f),
                new(.783f,.138f,.135f),new(.805f,.25f,.22f),new(.829f,.47f,.207f),
                new(.853f,1.15f,.17f),new(.906f,1.83f,.116f),new(.924f,1.51f,.148f),
                new(.946f,.47f,.214f),new(.97f,.255f,.19f),new(1,0,0)
            },
            new Vector3[] {
                new(0,0,0),new(.033f,.26f,.245f),new(.064f,.158f,.153f),
                new(.087f,.201f,.184f),new(.303f,.199f,.181f),new(.325f,.254f,.24f),
                new(.345f,.152f,.152f),new(.55f,.16f,.157f),new(.593f,.25f,.247f),
                new(.616f,.212f,.217f),new(.64f,.39f,.39f),new(.65f,.418f,.416f),
                new(.68f,.601f,.6f),new(.733f,.832f,.832f),new(.795f,.931f,.931f),
                new(.86f,.836f,.837f),new(.914f,.587f,.59f),new(.94f,.255f,.257f),
                new(.95f,.197f,.195f),new(1,0,0)
            },
            new Vector3[] {
                new(0,0,0),new(.048f,.082f,.075f),new(.074f,.105f,.09f),new(.10f,.069f,.065f),
                new(.16f,.128f,.117f),new(.27f,.176f,.16f),new(.35f,.214f,.212f),
                new(.38f,.148f,.14f),new(.399f,.175f,.17f),new(.419f,.117f,.122f),
                new(.5f,.104f,.108f),new(.581f,.117f,.122f),new(.601f,.175f,.17f),
                new(.62f,.148f,.14f),new(.65f,.214f,.212f),new(.73f,.176f,.16f),
                new(.84f,.128f,.117f),new(.9f,.069f,.065f),new(.926f,.105f,.09f),
                new(.952f,.082f,.075f),new(1,0,0)
            },
            new Vector3[] {
                new(0,0,0),new(.036f,.198f,.18f),new(.058f,.131f,.138f),new(.07f,.166f,.16f),
                new(.09f,.12f,.12f),new(.292f,.124f,.124f),new(.306f,.169f,.16f),
                new(.319f,.112f,.112f),new(.555f,.115f,.115f),new(.58f,.204f,.19f),
                new(.605f,.152f,.16f),new(.643f,.239f,.22f),new(.68f,.734f,.22f),
                new(.717f,.96f,.197f),new(.748f,1.04f,.198f),new(.823f,1.063f,.198f),
                new(.91f,1.06f,.156f),new(.972f,1.036f,.103f),new(.991f,.803f,.057f),new(1,0,0)
            }
        };

        static Vector3 Tangent(Vector3[] p, int i)
        {
            if (i == 0) return (p[1] - p[0]) / p[1].x;
            if (i == p.Length-1) return (p[i]-p[i-1])/(p[i].x-p[i-1].x);
            Vector3 a = (p[i]-p[i-1]) / (p[i].x-p[i-1].x);
            Vector3 b = (p[i+1]-p[i]) / (p[i+1].x-p[i].x);
            static float Mean(float x, float y) => x*y > 0 ? 2*x*y/(x+y) : 0;
            return new Vector3(1,Mean(a.y,b.y),Mean(a.z,b.z));
        }

        // Monotone Hermite tangents avoid negative radii at the narrowest points.
        public static Vector2 Sample(int id, float s)
        {
            var p = Profile[id];
            int i = 0;
            while (s > p[i+1].x) i++;
            float span = p[i+1].x - p[i].x;
            float t = (s-p[i].x)/span;
            Vector3 v = Vector3.Lerp(p[i],p[i+1], t*t*(3-2*t))
                + span*t*(1-t)*((1-t)*Tangent(p,i)-t*Tangent(p,i+1));
            return new Vector2(v.y,v.z);
        }

        public static float BowArc(float s)
        {
            float a = Mathf.Abs(2*s-1);
            return -.46f + .98f*Mathf.SmoothStep(0,1,Mathf.Pow(a,1.35f))
                        + .09f*Mathf.Sin(2*Mathf.PI*a)*Mathf.Sin(Mathf.PI*a);
        }
    }
}
