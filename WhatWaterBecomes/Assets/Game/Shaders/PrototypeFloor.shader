Shader "What Water Becomes/Prototype Floor"
{
    Properties
    {
        _BaseMap("Prototype texture", 2D) = "white" {}
        [NoScaleOffset] _Relief("Surface slopes and roughness",2D) = "gray" {}
        _BaseColor("Tint", Color) = (.72,.88,.98,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        HLSLINCLUDE
            #include "CourseContact.hlsl"
            #include "ValleyLight.hlsl"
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
                float2 grid : TEXCOORD2;
                half4 light : TEXCOORD3; // ambient light, transmittance
                half4 air : TEXCOORD4;   // scattered light, jet shadow
                half2 sun : TEXCOORD5;   // sunlight, broad specular
            };

            FloorPoint FloorVertex(float3 position : POSITION,float3 normal : NORMAL,half4 light : COLOR)
            {
                FloorPoint o;
                o.world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.grid = TRANSFORM_TEX(position.xz,_BaseMap);
                // Low-frequency lighting varies slowly over the 75 cm grid.
                half sky = cloudShadow(o.world);
                half sun = sky*saturate((dot(o.normal,skySun())+.13)*.885);
                half ao = saturate(1-(1-light.r)*1.68);
                half mist = valleyMist(o.world);
                // Distant ridges share the same air. Let the local shafts
                // dissolve instead of imprinting the clouds on the haze.
                half beam = lerp(sky*.63,.16,smoothstep(.05,.61,mist));
                half3 air = lerp(half3(.21,.48,.74),half3(.94,.83,.67),beam);
                float3 view = GetWorldSpaceNormalizeViewDir(o.world);
                half glint = saturate(dot(reflect(-view,o.normal),skySun()));
                o.light = half4(valleyAmbient(o.normal,ao),1-mist);
                o.air = half4(air*mist,jetShadow(o.world));
                o.sun = half2(sun*ao,.049*sun*pow(glint,5));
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

            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                half3 tile = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.grid).rgb;
                half3 base = _BaseColor.rgb*(.054+tile*2.16);

                // Only the original prototype grid supplies colour. Reuse
                // the packed slopes at rest, in metres across tile borders.
                // Mips filter out the relief as it recedes into the distance.
                half grain = 0;
                half2 slope = 0;
                #if defined(WWB_SCENE_COLOR)
                    half4 pattern = SAMPLE_TEXTURE2D(_Relief,sampler_Relief,i.world.xz*.26);
                    grain = pattern.a-.38;
                    slope = 2*(pattern.rg-.5);
                #endif
                half light = terrainShadow(i.world);
                half sun = i.sun.x*light;
                half relief = -.19*dot(slope,skySun().xz);
                half3 diffuse = i.light.rgb+half3(1.91,1.33,.72)*sun;
                half3 color = base*(diffuse*(1+.22*grain)+sun*relief);
                color += half3(1.,.86,.67)*i.sun.y*light*saturate(1+relief-.55*grain);

                // Grazing highlights widen on dry ground and tighten on
                // the short-lived film. Skip wet optics outside the marks.
                half wet = max(wallCoating(i.world,i.normal),JetMoisture(i.world,i.normal));
                if (wet>.001)
                {
                    float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                    float3 normal = i.normal;
                    normal.xz -= slope*.06;
                    normal = normalize(normal);
                    float3 ray = reflect(-view,normal);
                    float glint = saturate(dot(ray,skySun()));
                    color *= 1-.63*wet;
                    color += half3(1.,.86,.67)*(sun*pow(glint,60*(1+.87*grain))*.87*wet);
                    float edge = 1-saturate(dot(view,normal));
                    float fresnel = .062+.46*edge*edge*edge;
                    color = lerp(color,waterReflection(ray).xxx,wet*fresnel);
                }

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
