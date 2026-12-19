Shader "What Water Becomes/Prototype Floor"
{
    Properties
    {
        _BaseMap("Prototype texture", 2D) = "white" {}
        _BaseColor("Tint", Color) = (.54,.7,.81,1)
        [HideInInspector] _Player("Player", Vector) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FloorVertex
            #pragma fragment FloorFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _Player;
            CBUFFER_END

            struct FloorPoint { float4 clip : SV_POSITION; float3 world : TEXCOORD0; };

            FloorPoint FloorVertex(float3 position : POSITION)
            {
                FloorPoint o;
                float3 world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(world);
                o.world = world;
                return o;
            }

            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                float2 ground = i.world.xz;
                float2 d = ground - _Player.xy;
                float r2 = dot(d,d);
                float2 uv = TRANSFORM_TEX(ground,_BaseMap);
                half3 tile = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                half3 color = _BaseColor.rgb*(.112 + tile*1.38);
                color *= .43 + .57*exp2(-.013*r2);

                // Ground the course without darkening the water highlights.
                float4 coord = TransformWorldToShadowCoord(i.world,false);
                half shade = SampleMainLightRealtimeShadow(coord,false);
                color *= 1-.48*(1-shade)*(1-GetMainLightShadowFade(i.world));

                // Only the soft shadow follows the player.
                float height = _Player.z + (1-_Player.w)*1.1;
                float shadow = exp2(-r2*(1.24+.46*height))/(1+.61*height);
                color *= 1-.75*shadow;
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
