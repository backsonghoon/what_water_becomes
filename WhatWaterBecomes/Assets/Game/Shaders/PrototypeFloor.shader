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
            TEXTURE2D(_RunoffWetness);
            SAMPLER(sampler_RunoffWetness);
            float4 _WetWindow;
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
                half2 ground : TEXCOORD3;
            };

            FloorPoint FloorVertex(float3 position : POSITION,float3 normal : NORMAL,half4 light : COLOR)
            {
                FloorPoint o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.grid = TRANSFORM_TEX(position.xz,_BaseMap);
                o.ground = light.rg;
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
            // The original prototype grid is the entire ground albedo.
            // Keep the same metre coordinates across banks and tile borders.
            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                float3 n = normalize(i.normal);
                half3 tile = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.grid).rgb;
                half3 base = _BaseColor.rgb*(.092+tile*2.15);
                float bank = (i.ground.g-.25)*32;
                float wet = 1-smoothstep(-.25,.66,bank);
                float damp = 0;
                float2 st = (i.grid/_BaseMap_ST.xy-_WetWindow.xy)*_WetWindow.z+.5;
                if (_WetWindow.z>0 && all(abs(st-.5)<.49))
                    damp = smoothstep(.038,.97,SAMPLE_TEXTURE2D(_RunoffWetness,sampler_RunoffWetness,st).r);
                // Preserve the bank. New wet marks only darken the underlying grid.
                damp = max(0,damp-wet);
                base *= lerp(half3(1,1,1),half3(.48,.65,.79),wet);
                base *= 1-.37*damp;
                half3 color = valleySun(base*i.ground.r,i.world,n,.15);
                float3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                float3 sky = reflect(-eye,n);
                float fresnel = pow(1-saturate(dot(n,eye)),4);
                float shine = pow(saturate(dot(normalize(eye+skySun()),n)),116);
                half3 reflected = airLight(sky);
                float reflection = .045+.31*fresnel;
                color = lerp(color,reflected,wet*reflection);
                color = lerp(color,Luminance(reflected),damp*reflection);
                color += (_MainLightColor.rgb*wet+Luminance(_MainLightColor.rgb)*damp)*shine*.35*canopyShadow(i.world);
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
