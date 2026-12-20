Shader "What Water Becomes/Prototype Floor"
{
    Properties
    {
        _BaseMap("Prototype texture", 2D) = "white" {}
        _BaseColor("Tint", Color) = (.54,.7,.81,1)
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
            #include "CourseContact.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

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
                float2 edge : TEXCOORD2;
            };

            FloorPoint FloorVertex(float3 position : POSITION, float3 normal : NORMAL, float2 edge : TEXCOORD2)
            {
                FloorPoint o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                // The stock cube used for the base repeats its primary UV
                // when UV3 is absent. Only the court stores edge lighting.
                o.edge = edge.y>1 ? float2(edge.x,edge.y-2) : 0;
                return o;
            }

            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                RevealPlayer(i.world,i.clip.xy);
                float3 n = normalize(i.normal);
                // Keep the floor grid continuous over the walks and ramps.
                // Unroll it around a curved wall at the very same scale.
                float2 metres = abs(n.y)>.7 ? i.world.xz : float2(i.edge.x,i.world.y);
                half3 tile = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,TRANSFORM_TEX(metres,_BaseMap)).rgb;
                half3 color = _BaseColor.rgb*(.112 + tile*1.38);
                float2 d = i.world.xz-_CoursePlayer.xz;
                float r2 = dot(d,d);
                color *= .72+.28*exp2(-.009*r2);

                // Raking light defines the risers and the curved soffits.
                float light = .54+.32*dot(n,skySun())+.26*n.y;
                float sky = saturate((i.world.y+2.4)/7.2);
                color *= max(.2,light)*(.56+1.72*sky)*(1+i.edge.y);
                color *= lerp(half3(.77,.92,1),half3(1,1.06,1.08),sky);
                color += max(0,i.edge.y)*half3(.085,.16,.19);
                float4 coord = TransformWorldToShadowCoord(i.world,false);
                half shade = SampleMainLightRealtimeShadow(coord,false);
                color *= 1-.58*(1-shade)*(1-GetMainLightShadowFade(i.world));

                float height = max(0,_CoursePlayer.y-i.world.y)+max(0,_CoursePlayer.w-1)*1.1;
                float shadow = exp2(-r2*(1.24+.46*height))/(1+.61*height);
                // A passing player underneath a vault cannot shadow its roof.
                shadow *= 1-smoothstep(.15,.52,i.world.y-_CoursePlayer.y);
                color *= 1-.75*shadow*saturate(n.y);
                return half4(WetSurface(i.world,n,color),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
