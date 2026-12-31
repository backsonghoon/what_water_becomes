Shader "What Water Becomes/Rainforest"
{
    Properties
    {
        [NoScaleOffset] _Bark("Fluted bark",2D) = "gray" {}
        [NoScaleOffset] _Moss("Living moss",2D) = "white" {}
        [NoScaleOffset] _Habitat("Canopy and ground",2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ForestVertex
            #pragma fragment ForestFragment
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap
            #include "CourseContact.hlsl"
            #include "RainforestLight.hlsl"
            TEXTURE2D(_Bark);
            SAMPLER(sampler_Bark);
            TEXTURE2D(_Moss);
            SAMPLER(sampler_Moss);

            struct Plant
            {
                float3 pos : POSITION;
                float3 normal : NORMAL;
                float4 uv : TEXCOORD0; // surface coordinates, kind, moss or flex
                half4 tint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Leaf
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float4 uv : TEXCOORD2;
                half3 light : TEXCOORD3;
                half4 air : TEXCOORD4;
                half4 tint : COLOR;
            };

            Leaf ForestVertex(Plant v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Leaf o;
                float3 root = TransformObjectToWorld(float3(0,0,0));
                float3 p = TransformObjectToWorld(v.pos);
                half3 n = TransformObjectToWorldNormal(v.normal);
                half flex = v.uv.z>1.5 ? v.uv.w : 0;
                float t = WWB_CLOCK;
                float sway = sin(t*1.87-dot(p.xz,float2(.43,.52))+.37*p.y)+.3*sin(4*t+2*p.z);
                p.xz += flex*(sway+_RainforestWeather.y)*float2(.062,.038)*(.82+WWB_RAIN);
                float2 offset = p.xz-_CoursePlayer.xz;
                float push = saturate(1.62-dot(offset,offset))*saturate(2.4-abs(p.y-_CoursePlayer.y));
                p.xz += offset*flex*push*.66;
                p.y -= flex*(.54*push+.032*sway*sway);
                o.world = p;
                o.clip = TransformWorldToHClip(p);
                o.uv = v.uv;
                o.normal = n;
                half variant = hash21(root.xz);
                o.tint = v.tint*half4(.81+.38*variant,.88+.25*variant,1.23-.53*variant,1);

                float h = max(0,p.y-root.y);
                half2 light = forestSample(p).rg;
                half sky = lerp(light.r,1,saturate(.17+.063*h));
                half ao = lerp(max(.23,light.g),1,saturate(h*.52));
                half sun = canopySun(p,sky);
                half mist = forestFog(p);
                o.air = half4(mist*forestAir(p),1-mist);
                o.light = half3(ao,sun,sky);
                return o;
            }

            half4 ForestFragment(Leaf i) : SV_Target
            {
                half3 n = normalize(i.normal);
                float3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                half3 base = i.tint.rgb;
                half sun = i.light.y;
                half ambient = .38+.31*i.light.z;
                half wet = .5;
                half wrap = saturate(.34+.66*dot(n,skySun()));
                half3 light;
                half drops = 0;
                if (i.uv.z<1.5)
                {
                    half4 bark = SAMPLE_TEXTURE2D(_Bark,sampler_Bark,i.uv.xy);
                    half3 moss = SAMPLE_TEXTURE2D(_Moss,sampler_Moss,i.uv.xy*1.7).rgb;
                    float patch = cloudNoise(i.world.xz*.93+i.world.y*float2(.17,.3));
                    half cover = smoothstep(.51,.71,i.uv.w+.68*(patch-.5)+.72*(moss.g-.21)+.16*n.y);
                    half3 stone = half3(.08,.102,.105)*(.44+5*bark.g);
                    base *= lerp(i.uv.z>.5 ? stone:bark.rgb*half3(.83,.86,.77),
                                 moss*half3(.88,.91,.82),cover);
                    wet = .29+.49*(1-cover)+JetMoisture(i.world,n);
                    light = ambient*half3(.57,.87,.91)+sun*wrap*half3(1.63,1.34,.82);
                }
                else
                {
                    float x = abs(i.uv.x);
                    float v = i.uv.y-x*.17-.07*x*x;
                    float width = max(.009,fwidth(v));
                    float rib = 1-smoothstep(.004,.036+fwidth(x)*.38,x);
                    float veins = (1-smoothstep(.04,.17+width*3,abs(frac(10*v)-.5)))*saturate(1-18*width);
                    half detail = i.uv.z<2.5 ? 1:0;
                    base *= 1+detail*(.18*veins+.18*x);
                    base += detail*half3(.061,.089,.016)*rib*saturate(1-3*width);
                    n = dot(n,eye)>0 ? n:-n;
                    half back = saturate(-dot(n,skySun()));
                    light = ambient*half3(.47,.84,1.04)*(.78+.31*n.y);
                    light += sun*(half3(1.66,1.39,.81)*wrap+half3(1.53,1.16,.26)*back);
                    wet = .83;
                    // Specular points on the curved cuticle. Filter away any
                    // bead smaller than a pixel before it starts to sparkle.
                    float2 q = i.uv.xy*float2(6.7,13.4)+i.world.xz*.37;
                    float2 id = floor(q);
                    float rand = hash21(id);
                    float2 bead = frac(q)-.28-.44*float2(rand,hash21(id+19));
                    float aa = max(fwidth(q.x),fwidth(q.y));
                    float size = .066+.096*rand;
                    float core = 1-smoothstep(size-aa*.34,size+aa*.43,length(bead));
                    drops = core*detail*saturate(1-1.61*aa)*step(.59,rand);
                    base *= 1-.34*drops;
                    drops *= .19+.68*saturate(.46+dot(bead,float2(-2.7,3.7)));
                }
                half3 color = base*light*i.light.x;
                // Cool waxy glints on the folds, warm reflections at sun gaps.
                half3 ray = reflect(-eye,n);
                half gloss = saturate(dot(ray,skySun()));
                half rim = 1-abs(dot(n,eye));
                half spec = pow(gloss,38)*(.073+.53*sun)+.13*rim*rim*saturate(ray.y+.33);
                spec += drops*(.31+.76*sun)+.025*pow(saturate(ray.y),9);
                color += wet*spec*half3(.77,1,1)*i.light.x;
                return half4(color*i.air.a+i.air.rgb,1);
            }
            ENDHLSL
        }
    }
}
