Shader "What Water Becomes/Prototype Floor"
{
    Properties
    {
        _BaseMap("Prototype texture", 2D) = "white" {}
        _BaseColor("Tint", Color) = (.72,.88,.98,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        HLSLINCLUDE
            #include "CourseContact.hlsl"
            #include "ValleyLight.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
            CBUFFER_END

            struct FloorPoint
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 grid : TEXCOORD2;
                half occlusion : TEXCOORD3;
            };

            FloorPoint FloorVertex(float3 position : POSITION,float3 normal : NORMAL,half4 light : COLOR)
            {
                FloorPoint o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                // All patches share court-space coordinates. Use the same
                // metre scale on vertical box sides without a UV seam on hills.
                float2 metres = position.xz;
                if (normal.y==0)
                    metres = float2(abs(normal.x)>.5 ? position.z : position.x, position.y);
                o.grid = TRANSFORM_TEX(metres,_BaseMap);
                o.occlusion = light.r;
                return o;
            }
        ENDHLSL

        Pass
        {
            Name "CourseDepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FloorVertex
            #pragma fragment CourseNormals
            half4 CourseNormals(FloorPoint i) : SV_Target
            {
                return half4(normalize(i.normal),0);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FloorVertex
            #pragma fragment FloorFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                float3 n = normalize(i.normal);
                half3 tile = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.grid).rgb;
                half3 base = _BaseColor.rgb*(.105+tile*1.38);
                half3 color = valleySun(base*i.occlusion,i.world,n,.16);
                float2 d = i.world.xz-_CoursePlayer.xz;
                float r2 = dot(d,d);
                float height = max(0,_CoursePlayer.y-i.world.y)+max(0,_CoursePlayer.w-1)*1.1;
                float shadow = exp2(-r2*(1.24+.46*height))/(1+.61*height);
                shadow *= 1-smoothstep(.15,.52,i.world.y-_CoursePlayer.y);
                color *= 1-.74*shadow*saturate(n.y);
                return half4(valleyHaze(WetSurface(i.world,n,color),i.world),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
