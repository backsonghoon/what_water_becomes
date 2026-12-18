Shader "What Water Becomes/Prototype Obstacle"
{
    Properties
    {
        _BaseMap("Prototype texture", 2D) = "white" {}
        _BaseColor("Tint", Color) = (.18,.65,.57,1)
        _Band("Top stripe", Color) = (.72,.96,.83,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ObstacleVertex
            #pragma fragment ObstacleFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _Band;
            CBUFFER_END
            float4 _CoursePlayer;

            struct Point
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 local : TEXCOORD2;
                float3 axis : TEXCOORD3;
            };

            Point ObstacleVertex(float3 pos : POSITION, float3 normal : NORMAL)
            {
                Point o;
                o.world = TransformObjectToWorld(pos);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                // Use metres, not the stretched UVs of a scaled primitive.
                float4x4 m = GetObjectToWorldMatrix();
                o.local = pos*float3(length(m._m00_m10_m20),length(m._m01_m11_m21),length(m._m02_m12_m22));
                o.axis = normal;
                return o;
            }

            half4 ObstacleFragment(Point i) : SV_Target
            {
                // Keep the landing splash visible behind a wall, from any orbit.
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                float3 offset = i.world - _CoursePlayer.xyz;
                float front = dot(offset.xz,view.xz);
                float3 ray = offset - float3(0,1,0);
                float radius = length(ray-view*dot(ray,view));
                float reveal = _CoursePlayer.w * smoothstep(.06,.36,offset.y)
                             * smoothstep(.06,.55,front) * (1-smoothstep(1.25,1.86,radius));
                clip(InterleavedGradientNoise(i.clip.xy,0)-reveal);

                float3 weight = i.axis*i.axis;
                weight *= weight;
                weight /= max(.001,weight.x+weight.y+weight.z);
                half grid = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,TRANSFORM_TEX(i.local.zy,_BaseMap)).r * weight.x
                          + SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,TRANSFORM_TEX(i.local.xz,_BaseMap)).r * weight.y
                          + SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,TRANSFORM_TEX(i.local.xy,_BaseMap)).r * weight.z;
                float3 n = normalize(i.normal);
                float top = unity_RendererBounds_Max.y-i.world.y;
                float base = i.world.y-unity_RendererBounds_Min.y;
                float band = 1-smoothstep(.035,.06,abs(top-.14));
                half3 paint = _BaseColor.rgb*(.61+grid*4.9);
                paint = lerp(paint,_Band.rgb,band);
                float light = .64+.46*dot(n,_MainLightPosition.xyz)+.11*n.y;
                light *= .58+.42*smoothstep(0,.38,base);
                return half4(paint*light,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
