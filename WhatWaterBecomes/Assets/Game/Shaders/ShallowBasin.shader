Shader "What Water Becomes/Shallow Basin"
{
    Properties
    {
        [NoScaleOffset] _WaterDetail("Capillary waves",2D) = "gray" {}
        [HideInInspector] _BasinState("Water state",2D) = "gray" {}
        [HideInInspector] _BasinWindow("Grid origin and scale",Vector) = (0,0,0,0)
        [HideInInspector] _RiverState("Velocity, level, foam",2D) = "black" {}
        [HideInInspector] _Runoff("Hillside sheet",Float) = 0
        [HideInInspector] _HasFlow("Simulation active",Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Name "Shallows"
            Tags { "LightMode"="UniversalForwardOnly" }
            // The body and spray have already written depth. Tint submerged
            // toes through the water and keep every emerging drop in front.
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "ValleyLight.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_RiverState);
            TEXTURE2D(_BasinState);
            SAMPLER(sampler_BasinState);
            TEXTURE2D(_WaterDetail);
            SAMPLER(sampler_WaterDetail);
            CBUFFER_START(UnityPerMaterial)
                float4 _BasinWindow;
                float _HasFlow;
                float _Runoff;
            CBUFFER_END

            struct Point
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 stream : TEXCOORD1; // velocity XZ, depth, foam
                float2 grade : TEXCOORD2;
            };

            // Limit the visible crest and trough, leaving the simulated
            // pressure intact. Taller broken crests are separate sheets.
            float surfaceHeight(float h)
            {
                float k = h<0 ? 6.49 : 3.33;
                return h*rsqrt(1+k*k*h*h);
            }

            float2 stateAt(float2 uv)
            {
                float2 sampleRG = SAMPLE_TEXTURE2D_LOD(_BasinState,sampler_BasinState,uv,0).rg;
                return float2(surfaceHeight(sampleRG.x),sampleRG.y);
            }

            float fieldMask(float2 offset)
            {
                return 1-smoothstep(.39,.49,max(abs(offset.x),abs(offset.y)));
            }

            float4 sampleBasin(float2 p)
            {
                if (_BasinWindow.z==0) return 0;
                float2 offset = (p-_BasinWindow.xy)*_BasinWindow.z;
                UNITY_BRANCH if (max(abs(offset.x),abs(offset.y))>=.49) return 0;
                float2 uv = offset+.5+_BasinWindow.w;
                float2 dx = float2(2*_BasinWindow.w,0);
                float2 value = stateAt(uv);
                float2 slope = float2(stateAt(uv+dx).x-stateAt(uv-dx).x,
                                      stateAt(uv+dx.yx).x-stateAt(uv-dx.yx).x)*5;
                return float4(value.x,slope,saturate(value.y))*fieldMask(offset);
            }

            Point SurfaceVertex(float3 position : POSITION,float3 normal : NORMAL,
                                float4 bed : TEXCOORD0,uint id : SV_VertexID)
            {
                Point o;
                o.world = TransformObjectToWorld(position);
                // The continuous watercourse and the simulated perturbation
                // are both height fields. Add their gradients in world space.
                float3 baseNormal = TransformObjectToWorldNormal(normal);
                o.grade = baseNormal.xz/max(.25,baseNormal.y);
                if (_Runoff>.5)
                {
                    o.stream = bed;
                    o.clip = TransformWorldToHClip(o.world);
                    return o;
                }
                float4 state;
                if (_HasFlow>.5) state = LOAD_TEXTURE2D(_RiverState,int2(id&255u,id>>8u));
                else state = float4(TransformObjectToWorldDir(float3(bed.x,0,bed.y),false).xz,0,bed.w);
                float2 offset = (o.world.xz-_BasinWindow.xy)*_BasinWindow.z;
                float crest = _BasinWindow.z==0 ? 0 :
                    stateAt(offset+.5+_BasinWindow.w).x*fieldMask(offset);
                float mask = smoothstep(.016,.1,bed.z);
                o.world.y += mask*(state.z+.65*crest);
                o.stream = float4(state.xy,bed.z+state.z,state.w);
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }

            float eyeDepth(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams);
            }

            // Banks and blocks are visible in the same depth
            // image as the bed. Trace a short ray in screen space, refining
            // the first crossing. Off-screen rays return to the sky smoothly.
            half3 reflection(float3 p, float3 r, half3 sky)
            {
                half3 result = sky;
                #if !defined(SHADER_API_MOBILE)
                float3 start = TransformWorldToView(p);
                float3 dir = TransformWorldToViewDir(r);
                float2 projection = float2(UNITY_MATRIX_P._m00,UNITY_MATRIX_P._m11*_ProjectionParams.x)*.5;
                float lo = .035;
                float hi = .32;
                float2 uv = 0;
                bool found = false;
                [loop] for (int k=0;k<8;k++)
                {
                    float3 ray = start+dir*hi;
                    if (ray.z>=-_ProjectionParams.y) break;
                    uv = .5-projection*ray.xy/ray.z;
                    if (any(abs(uv-.5)>.5)) break;
                    float gap = -ray.z-eyeDepth(uv);
                    if (gap>.018) { found = true; break; }
                    lo = hi;
                    hi = hi*1.64+.20;
                }
                if (found)
                {
                    [unroll] for (int j=0;j<3;j++)
                    {
                        float mid = (lo+hi)*.5;
                        float3 q = start+dir*mid;
                        float2 screen = .5-projection*q.xy/q.z;
                        if (-q.z>eyeDepth(screen)) { hi = mid; uv = screen; }
                        else lo = mid;
                    }
                    float2 margin = min(uv,1-uv);
                    float fade = saturate(16*min(margin.x,margin.y));
                    fade *= 1-smoothstep(9,18,hi);
                    result = lerp(sky,SampleSceneColor(uv),fade);
                }
                #endif
                return result;
            }

            // Two overlapping phases re-seed distortion without freezing
            // the flow. The velocity comes from the solved discharge, not
            // from the camera, an input axis or a scrolling global texture.
            half4 advect(float2 p,float2 v,float scale,float cycle,float offset)
            {
                float a = frac(_Time.y/cycle+offset);
                float b = frac(a+.5);
                float2 u = (p-(a-.5)*cycle*v)*scale;
                float2 w = (p-(b-.5)*cycle*v)*scale+float2(.341,.752);
                half4 primary = SAMPLE_TEXTURE2D(_WaterDetail,sampler_WaterDetail,u);
                half4 next = SAMPLE_TEXTURE2D(_WaterDetail,sampler_WaterDetail,w);
                return lerp(primary,next,abs(2*a-1));
            }

            half4 SurfaceFragment(Point i) : SV_Target
            {
                float depth = i.stream.z;
                float film = _Runoff;
                clip(depth-lerp(.006,.0015,film));
                float2 p = i.world.xz;
                float2 flow = i.stream.xy;
                float speed = min(length(flow),6);
                float3 v = GetWorldSpaceNormalizeViewDir(i.world);
                float2 uv = GetNormalizedScreenSpaceUV(i.clip);
                float bank = smoothstep(.016,.072,depth);
                float4 wave = sampleBasin(p)*bank;
                float t = _Time.y;
                float2 drift = p-.33*wave.yz;
                float4 a = advect(drift,flow,.115,2.36,.01);
                float4 b = advect(drift,flow,.318,1.64,.23);
                float2 fine = (a.xy-.5)+.62*(b.xy-.5);
                float2 swell = sin(float2(dot(p,float2(1.44,.73))-.85*t,dot(p,float2(-.7,1.69))+.72*t));
                float steep = length(wave.yz);
                float white = i.stream.w;
                float2 ripple = .013*swell+(.066+.11*wave.w+.1*white+.026*speed)*fine;
                float2 slope = i.grade+ripple-wave.yz;
                float3 n = normalize(float3(slope.x,1,slope.y));
                float nv = saturate(dot(n,v));
                float3 r = reflect(-v,n);
                float shore = 1-smoothstep(.016,.081,depth);
                half lit = canopyShadow(i.world);
                float caustic = max(0,a.b+.48*b.b-.37);
                float air = saturate(wave.w*1.25+max(0,wave.x)*2.37+steep*.32);
                float focus = saturate(.22+.86*steep+2*wave.x);
                float4 view = TransformWorldToHClip(i.world);

                #if !defined(SHADER_API_MOBILE)
                float gap = eyeDepth(uv)-view.w;
                shore = max(shore,1-smoothstep(.012,.132,gap));
                float3 bent = refract(-v,n,.7502);
                float3 flat = refract(-v,float3(0,1,0),.7502);
                float3 shift = bent/max(.25,-bent.y)-flat/max(.25,-flat.y);
                float2 offset = TransformWorldToViewDir(shift).xy*float2(UNITY_MATRIX_P._m00,
                                  UNITY_MATRIX_P._m11*_ProjectionParams.x)*(.5*depth/view.w);
                float2 refracted = uv+offset*(1-shore);
                if (eyeDepth(refracted)<view.w) refracted = uv;
                half3 bed = SampleSceneColor(refracted);
                bed *= exp(-depth*float3(5.84,2.33,1.64)/max(.45,nv));
                bed += half3(.014,.235,.255)*(.22+depth*1.31);
                bed += (.09+bed)*half3(.34,.94,1.04)*caustic*focus*lit;
                #else
                // No camera opaque/depth copy in the mobile pipeline.
                half3 bed = half3(.048,.329,.344)*(.65+.37*lit+.47*caustic);
                #endif

                // A thin moving film picks up the sky tint of JJudy's spray.
                // Preserve the terrain grain and the ripples of the current.
                bed = lerp(bed,bed*half3(.36,.81,.95)+half3(.035,.246,.36),
                           film*(.56+.27*saturate(speed)));
                half3 sky = airLight(r);
                float clouds = .53+.23*sin(6.1*r.x+3.6*r.z+.065*t)
                                    +.24*sin(9.8*r.z-2.6*r.x-.091*t);
                sky += WaterGlint*.18*smoothstep(.29,.87,clouds);
                half3 mirror = reflection(i.world,r,sky);
                float fresnel = .021+.979*pow(1-nv,5);
                half3 color = lerp(bed,mirror,saturate(.115+fresnel+.08*steep));
                color *= .67+.33*lit;
                float sun = saturate(dot(r,skySun()));
                color += lit*_MainLightColor.rgb*(pow(sun,320)*2.15+pow(sun,39)*.15);

                // The same tint and crest response for footfalls, jumps,
                // returning droplets, rapids and the spreading dash wake.
                float glint = bell((r.y-.19+.043*a.x)*19)*.48+bell((r.y-.45+.042*b.y)*24)*.18;
                float lightSlope = dot(wave.yz,float2(.83,.56));
                float front = saturate(1.9*steep+3*abs(wave.x));
                color *= 1-.54*front;
                color += WaterGlint*(glint*(.049+steep)+.121*air+.21*front
                                    +.21*saturate(3*lightSlope)+.17*saturate(7*wave.x));
                float froth = saturate(air+.89*white);
                float bubbles = smoothstep(.82-froth*.46,1.05-froth*.47,.83*a.a+.57*b.a);
                float foam = froth*(.18+.82*bubbles);
                float lace = smoothstep(.69,.92,b.g*.59+a.a*.55);
                foam += lace*(.26*shore+.29*saturate(speed-.29))+.04*shore;
                color = lerp(color,WaterGlint*(.86+.21*a.b),saturate(foam));
                color += WaterRim*shore*(.067+.09*b.a);
                color += film*WaterRim*(.075+.09*saturate(speed*.43))*
                         smoothstep(.22,.93,a.b+.53*b.a);
                float alpha = .82+.25*froth+.19*steep+.2*fresnel-.22*shore;
                #if defined(SHADER_API_MOBILE)
                alpha -= .21;
                #endif
                return half4(valleyHaze(color,i.world),saturate(alpha+.18*film)*smoothstep(
                    lerp(.006,.0015,film),lerp(.032,.014,film),depth));
            }
            ENDHLSL
        }
    }
}
