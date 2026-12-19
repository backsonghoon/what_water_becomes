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
            float _WetCount;
            float4 _WetPoint[6];  // world-space contact, age in seconds
            float4 _WetNormal[6]; // horizontal normal, energy, tangential speed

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
                half3 color = paint*light;
                // A thin coating stays on the struck face after the sheet
                // breaks. Uneven rivulets fall faster than the drying fringe.
                float coating = 0, sparkle = 0, lightBand = 0;
                [loop] for (int j=0; j<(int)_WetCount; j++)
                {
                    float3 delta = i.world-_WetPoint[j].xyz;
                    float age = _WetPoint[j].w;
                    float4 contact = _WetNormal[j];
                    if (dot(delta,delta)>=13 || dot(n.xz,contact.xy)<=.45) continue;
                    float x = dot(delta.xz,float2(contact.y,-contact.x));
                    float trail = sin(11*x+.67*sin(27*x))+.52*sin(18*x);
                    float down = max(0,trail)*smoothstep(.13,1.4,age);
                    float2 at = float2(x-.47*contact.w,delta.y+.21*age+.83*down);
                    float size = (1.07+1.18*contact.z)*(1-pow(1-saturate(age*6),3));
                    float edge = length(at)+.11*trail+.065*sin(15*at.y+trail)-size;
                    float wet = (1-smoothstep(-.12,.05,edge))*(1-smoothstep(.36,1.65,age));
                    float surface = 1-smoothstep(.32,.92,abs(dot(delta.xz,contact.xy)));
                    wet *= surface;
                    float glint = pow(saturate(1-abs(edge+.12)*12),2);
                    coating = max(coating,wet);
                    sparkle = max(sparkle,wet*glint);

                    // Light focused through the impact travels out across the
                    // struck face, then drains into the longer wet streaks.
                    float surge = 1-pow(1-saturate(age/.32),3);
                    float2 offsetUV = float2(x-.64*contact.w*surge,delta.y);
                    float chop = .08*sin(12*x+8*delta.y+trail-14*age)+.044*trail;
                    float d = length(offsetUV)+chop-(1.46+1.67*contact.z)*surge;
                    float crest = exp2(-34*d*d)+.44*exp2(-58*(d+.46)*(d+.46));
                    float flash = exp2(-.82*dot(offsetUV,offsetUV)-23*age);
                    float beam = surface*(1-smoothstep(.14,.38,age))*(.75+.25*trail);
                    lightBand = max(lightBand,beam*(.81*crest+1.45*flash));
                }
                color = lerp(color,color*half3(.54,.69,.79),coating);
                color += half3(.23,.52,.66)*sparkle+half3(.32,.75,.94)*lightBand;
                return half4(color,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
