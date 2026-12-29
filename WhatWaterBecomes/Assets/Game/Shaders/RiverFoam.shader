Shader "What Water Becomes/River Foam"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+12" }
        Pass
        {
            Name "Surface streaks"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FoamVertex
            #pragma fragment FoamFragment
            #include "SkyLighting.hlsl"

            struct FoamPoint
            {
                float4 clip : SV_POSITION;
                float4 shape : TEXCOORD0;
            };

            FoamPoint FoamVertex(float3 vertex : POSITION, float4 shape : TEXCOORD0)
            {
                FoamPoint o;
                o.clip = TransformObjectToHClip(vertex);
                o.shape = shape;
                return o;
            }

            half4 FoamFragment(FoamPoint i) : SV_Target
            {
                float u = i.shape.y;
                float lane = i.shape.x+.16*sin(17*u+53*i.shape.z);
                float crest = 1-smoothstep(.28,1,abs(lane));
                float fleck = .5+.5*sin(13.9*u+49*i.shape.z+2.4*_Time.y);
                float patches = .27+.73*smoothstep(.19,.78,fleck);
                float ridge = patches*(1-smoothstep(.22,.93,u))*smoothstep(0,.15,u);
                ridge += .44*smoothstep(.52,.96,fleck)*smoothstep(.48,.78,u)*(1-smoothstep(.87,1,u));
                return half4(WaterGlint,crest*ridge*i.shape.w);
            }
            ENDHLSL
        }
    }
}
