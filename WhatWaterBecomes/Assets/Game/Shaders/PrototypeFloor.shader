Shader "What Water Becomes/Prototype Floor"
{
    Properties
    {
        _BaseMap("Damp leaf litter", 2D) = "white" {}
        [NoScaleOffset] _Relief("Surface slopes and roughness",2D) = "gray" {}
        [NoScaleOffset] _Moss("Cushion moss",2D) = "white" {}
        [NoScaleOffset] _Habitat("Canopy and ground",2D) = "white" {}
        _BaseColor("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        HLSLINCLUDE
            #include "CourseContact.hlsl"
            #include "RainforestLight.hlsl"
            TEXTURE2D(_Moss);
            SAMPLER(sampler_Moss);
            TEXTURE2D(_Relief);
            SAMPLER(sampler_Relief);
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
                float3 site : TEXCOORD2; // local XZ, distance from the old channel
                half4 light : TEXCOORD3; // ambient light, transmittance
                half4 air : TEXCOORD4;   // scattered light, jet shadow
                half2 sun : TEXCOORD5;   // sunlight, exposure
            };

            FloorPoint FloorVertex(float3 position : POSITION,float3 normal : NORMAL,half4 light : COLOR)
            {
                FloorPoint o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.site = float3(position.xz,light.g);
                half sky = forestSample(o.world).r;
                half sun = canopySun(o.world,sky)*saturate((dot(o.normal,skySun())+.21)*.88);
                half ao = saturate(1-(1-light.r)*1.32);
                half mist = forestFog(o.world);
                o.light = half4(half3(.42,.73,.85)*(.43+.53*sky)*ao,1-mist);
                o.air = half4(forestAir(o.world)*mist,jetShadow(o.world));
                o.sun = half2(sun*ao,sky);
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
            // Soften both shadow gradients without dimming the refracted light.
            static const half WaterShadowStrength = .5h;

            // The near shadow anchors the feet. A second, softer lobe follows
            // the sun through a jump, even when the receiver is inclined.
            half3 waterFootprint(half3 color,float3 world,float3 n,float sun,float grain)
            {
                float3 d = world-_CoursePlayer.xyz;
                float dist2 = dot(d,d);
                if (_CoursePlayer.w<.5 || dist2>36) return color;
                float lift = max(0,_CoursePlayer.w-1)*1.1;
                float above = lift-d.y;
                float height = max(0,above);
                float contact = exp2(-2.55*dist2-height*1.8);
                float3 light = skySun();
                float2 q = d.xz+light.xz*((above+.91)/max(.34,light.y));
                float r2 = dot(q,q);
                float receive = smoothstep(-.87,-.12,above)*saturate(n.y*1.65)*saturate((36-dist2)*.05);
                float softness = 1/(1+.39*height);
                float cast = exp2(-1.43*r2*softness)*softness;
                color *= 1-WaterShadowStrength*receive*saturate(.62*contact+cast*(.34+.26*sun));

                #if defined(WWB_SCENE_COLOR)
                // Fold a little of the missing sunlight into an irregular
                // crescent at the far edge of the transparent body.
                if (r2<2.6 && receive>0)
                {
                    float t = _Time.y;
                    float2 flow = sin(4.8*q.yx+float2(t*2.1,-t*2.4)+2.6*q);
                    float rim = r2+.15*flow.x+.09*flow.y+.13*grain;
                    float focus = bell(5.5*(rim-.76))+.44*bell(11*(rim-1.13));
                    float arc = saturate(.30-.88*dot(q,light.xz)+.23*flow.y);
                    color += half3(.68,.77,.83)*(focus*sun*receive*arc*softness);
                }
                #endif
                return color;
            }

            // An impact expands into two concentric rings. Fade out before
            // reaching the cell edge so neighbouring drops never form seams.
            float2 shower(float2 p)
            {
                float2 id = floor(p);
                float random = hash21(id);
                float t = frac(WWB_CLOCK*(.66+.62*random)+hash21(id+57));
                float2 delta = frac(p)-.32-.36*float2(random,hash21(id-11));
                float r = length(delta);
                float wave = r-.29*t;
                float band = bell(50*wave)-.58*bell(55*(wave+.057));
                float life = saturate(t*12)*(1-t)*step(hash21(id+17),WWB_RAIN);
                return delta/max(.01,r)*band*life;
            }

            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                float2 p = i.site.xy;
                half3 litter = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,TRANSFORM_TEX(p,_BaseMap)).rgb;
                half3 moss = SAMPLE_TEXTURE2D(_Moss,sampler_Moss,p*.248).rgb;
                half4 pattern = SAMPLE_TEXTURE2D(_Relief,sampler_Relief,i.world.xz*.26);
                half grain = pattern.a-.38;
                half2 slope = 2*(pattern.rg-.5);
                float noise = .58*cloudNoise(.31*p)+.27*cloudNoise(.81*p)+.15*cloudNoise(p*2.7);
                half edge = smoothstep(.07,.34,i.site.z);
                half contact = SAMPLE_TEXTURE2D(_Habitat,sampler_Habitat,forestUV(i.world)).g;
                half carpet = smoothstep(.56,.76,noise+.33*edge+.38*(moss.g-.21)+.11*(1-contact));
                half3 base = lerp(litter*_BaseColor.rgb,moss*half3(.77,.81,.84),carpet);
                half sun = i.sun.x*terrainShadow(i.world);
                half3 diffuse = i.light.rgb+half3(1.85,1.54,.89)*sun;
                half3 color = base*(diffuse*(1+.28*grain)-.2*sun*dot(slope,skySun().xz));
                color *= contact;

                // An uneven film on the clay picks up patches of the canopy
                // and the light between them. No second water plane or depth.
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                half flat = smoothstep(.91,.995,i.normal.y);
                half pool = flat*(1-carpet)*smoothstep(.54,.605,1-noise+.033*grain+.047*WWB_RAIN-.14*edge);
                half wet = max(wallCoating(i.world,i.normal),JetMoisture(i.world,i.normal));
                float3 normal = i.normal;
                normal.xz -= slope*lerp(.12,.033,pool);
                #if defined(WWB_SCENE_COLOR)
                if (flat>.01 && i.light.w>.41)
                {
                    float2 ripple = shower(p*.91)+shower(p*1.62+4.12);
                    normal.xz += ripple*(.053+.22*pool);
                    color += half3(.37,.63,.64)*length(ripple)*flat*(.13+.31*pool);
                }
                #endif
                normal = normalize(normal);
                float3 ray = reflect(-view,normal);
                half glint = saturate(dot(ray,skySun()));
                half grazing = 1-saturate(dot(view,normal));
                half sheen = .018+.15*grazing*grazing;
                half film = max(pool,.88*wet);
                half fresnel = (.061+.53*grazing*grazing)*film;
                half gap = smoothstep(.36,.65,cloudNoise(.18*p+ray.xz*5.3)+.18*grain);
                half3 reflection = lerp(half3(.036,.10,.085),half3(.45,.73,.78),gap);
                reflection *= .48+.52*i.sun.y;
                color *= 1-.64*wet-.15*pool;
                color = lerp(color,reflection,(sheen*(1-.76*carpet)+fresnel)*contact);
                color += half3(1.,.91,.73)*sun*pow(glint,lerp(17,94,film))*(.091+.87*film);
                // Fold light under the jet, broken by the same surface grain.
                half jet = i.air.w;
                color *= 1-WaterShadowStrength*jet*(.38+.51*sun);
                if (jet>.01)
                {
                    float caustic = bell(16*(jet-.36+.21*grain));
                    color += half3(.08,.11,.14)*(caustic*sun);
                }
                color = waterFootprint(color,i.world,i.normal,sun,grain);
                return half4(color*i.light.w+i.air.rgb,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
