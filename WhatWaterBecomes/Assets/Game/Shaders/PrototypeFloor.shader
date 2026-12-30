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
                half3 ground : TEXCOORD3;
            };

            FloorPoint FloorVertex(float3 position : POSITION,float3 normal : NORMAL,half4 light : COLOR)
            {
                FloorPoint o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.grid = TRANSFORM_TEX(position.xz,_BaseMap);
                o.ground = light.rgb;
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
            // Directional grain in the sand, broad streaks in the grass
            // and fractured slate on the high slopes. The original scale
            // grid stays aligned to the metre coordinates across patches.
            float grain(float2 p)
            {
                float2 k = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash21(k),hash21(k+float2(1,0)),f.x),
                            lerp(hash21(k+float2(0,1)),hash21(k+1),f.x),f.y);
            }

            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float2 p = i.world.xz;
                float2 axis = float2(.8*p.x+.6*p.y,.8*p.y-.6*p.x);
                float large = grain(axis*.186);
                float mid = grain(axis*.74+large*1.34);
                float grit = grain(axis*float2(3.6,6.7)+mid);
                float fleck = grain(axis*15.4);
                float detail = .46*large+.31*mid+.15*grit+.08*fleck;
                float bank = (i.ground.g-.25)*32;
                float wet = 1-smoothstep(-.42,.92,bank+detail*1.32-.65);
                float2 st = (i.grid/_BaseMap_ST.xy-_WetWindow.xy)*_WetWindow.z+.5;
                st += float2(mid-.5,grit-.5)*(.21*_WetWindow.z);
                if (_WetWindow.z>0 && all(abs(st-.5)<.49))
                    wet = max(wet,smoothstep(.038,.97,SAMPLE_TEXTURE2D(_RunoffWetness,sampler_RunoffWetness,st).r));
                float turf = smoothstep(.81,4.1,bank+6.3*(detail-.5)+.61*(grit-.5));
                float high = smoothstep(.26,.93,i.ground.b+.31*(large-.5));
                float stone = 1-smoothstep(.60,.87,n.y+.36*(detail-.5)-.14*high);
                float gravel = smoothstep(.52,.77,.59*grit+.41*fleck);
                half3 sand = lerp(half3(.31,.214,.136),half3(.69,.545,.333),detail);
                half3 grass = lerp(half3(.033,.103,.082),half3(.247,.358,.094),saturate(detail*1.54-.25));
                grass = lerp(grass,half3(.112,.229,.17),high);
                half3 rock = lerp(half3(.087,.111,.132),half3(.39,.403,.363),detail);
                half3 base = lerp(lerp(sand,grass,turf),rock,stone);
                base = lerp(base,half3(.576,.663,.701),smoothstep(.72,1.14,i.ground.b+.24*(detail-.5))*n.y);
                base *= .76+.39*detail+.14*gravel;
                // Normal and roughness variation follows the same grains.
                float relief = (.003*fleck+.016*grit+.03*mid)*lerp(1.1,.46,wet);
                float3 dx = ddx(i.world), dy = ddy(i.world);
                float3 u = cross(dy,n), v = cross(n,dx);
                float det = dot(dx,u);
                float3 slope = sign(det)*(ddx(relief)*u+ddy(relief)*v);
                n = normalize(n-slope/max(.00001,abs(det)));
                half3 tile = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.grid).rgb;
                float scale = 1-smoothstep(45,115,distance(_WorldSpaceCameraPos,i.world));
                base += _BaseColor.rgb*max(tile-.085,0)*(.27-.15*wet)*scale;
                base *= lerp(half3(1,1,1),half3(.43,.50,.54),wet);
                // The lake is transparent and is drawn after the free
                // spray. Keep the bed cool in the camera's opaque copy.
                float bed = smoothstep(.04,1.63,-bank);
                base = lerp(base,base*half3(.283,.734,.95)+half3(.004,.012,.03),bed);
                half3 color = valleySun(base*i.ground.r,i.world,n,.135);
                float3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                float3 sky = reflect(-eye,n);
                float fresnel = pow(1-saturate(dot(n,eye)),4);
                float gloss = lerp(16,126,wet)*(.63+.69*grit);
                float shine = pow(saturate(dot(normalize(eye+skySun()),n)),gloss);
                color = lerp(color,airLight(sky),wet*(.066+.42*fresnel));
                color += _MainLightColor.rgb*shine*(.028+.47*wet)*canopyShadow(i.world);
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
