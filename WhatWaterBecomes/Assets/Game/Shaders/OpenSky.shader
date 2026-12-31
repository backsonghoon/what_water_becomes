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

            float4 _RainforestWeather;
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
                float3 dir = normalize(i.direction);
                float storm = _RainforestWeather.x;
                float3 wind = float3(.003,0,.002)*_RainforestWeather.z;
                half3 sky = skyBackdrop(dir);
                if (_RainforestWeather.w<.5) return half4(sky,1);
                half clouds = skyNoise(dir*6+wind);
                half3 overcast = lerp(half3(.25,.40,.43),half3(.91,.98,.95),clouds);
                half3 air = lerp(sky,overcast,.69+.29*storm);
                air = lerp(half3(.60,.77,.72),air,smoothstep(.03,.52,dir.y));
                return half4(air*(1-.31*storm),1);
            }
            ENDHLSL
        }
    }
}
