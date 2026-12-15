Shader "What Water Becomes/Open Sky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment
            #pragma target 3.5
            #include "SkyLighting.hlsl"

            struct SkyPoint { float4 clip : SV_POSITION; float3 direction : TEXCOORD0; };

            SkyPoint SkyVertex(float3 vertex : POSITION)
            {
                SkyPoint o;
                o.clip = TransformObjectToHClip(vertex);
                o.direction = vertex;
                return o;
            }

            half4 SkyFragment(SkyPoint i) : SV_Target
            {
                return half4(skyBackdrop(normalize(i.direction)),1);
            }
            ENDHLSL
        }
    }
}
