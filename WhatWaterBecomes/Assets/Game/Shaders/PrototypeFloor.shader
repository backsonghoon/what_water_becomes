Shader "What Water Becomes/Prototype Floor"
{
    Properties
    {
        _BaseMap("Prototype texture", 2D) = "white" {}
        _BaseColor("Tint", Color) = (.54,.7,.81,1)
        [HideInInspector] _Player("Player", Vector) = (0,0,0,1)
        [HideInInspector] _Contact("Contact", Vector) = (0,0,0,0)
        [HideInInspector] _Trail0("Trail 0", Vector) = (0,0,1,0)
        [HideInInspector] _Trail1("Trail 1", Vector) = (0,0,1,0)
        [HideInInspector] _Trail2("Trail 2", Vector) = (0,0,1,0)
        [HideInInspector] _Trail3("Trail 3", Vector) = (0,0,1,0)
        [HideInInspector] _Takeoff("Takeoff", Vector) = (0,0,1,0)
        [HideInInspector] _Landing("Landing", Vector) = (0,0,1,0)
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            #include "CourseWater.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _Player;
                float4 _Contact; // clock, foot pool visibility, ground speed
                // Released ripples carry a fixed world centre, age and strength.
                float4 _Trail0, _Trail1, _Trail2, _Trail3;
                float4 _Takeoff;
                float4 _Landing;
            CBUFFER_END

            struct FloorPoint { float4 clip : SV_POSITION; float3 world : TEXCOORD0; };

            FloorPoint FloorVertex(float3 position : POSITION)
            {
                FloorPoint o;
                float3 world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(world);
                o.world = world;
                return o;
            }

            // Slope bends the tile pattern. Curvature focuses light at the
            // crest and takes it away on either side. W holds the wet footprint.
            float4 Ripple(float2 d, float radius, float width, float strength)
            {
                float dist = length(d);
                float q = (dist-radius)/width;
                float wave = strength*exp2(-q*q);
                float wet = strength*(1-smoothstep(.48*radius,radius,dist));
                return float4(d*(wave*q/max(.1,dist)),wave*(1-1.6*q*q),wet);
            }

            float4 Wake(float2 p, float4 source)
            {
                float age = source.z;
                float fade = smoothstep(0,.075,age)*(1-smoothstep(.12,.56,age));
                return Ripple(p-source.xy,.65+1.64*age,.038+.067*age,.33*source.w*fade);
            }

            float4 Splash(float2 p, float4 source, float impact)
            {
                float age = source.z;
                float t = saturate(age/.18);
                // Run just ahead of the spreading lip, then coast as it drains.
                float radius = lerp(.83+.27*t*(2-t),.37+1.29*t*(2-t),impact)+2.05*age;
                float width = .043+.098*age;
                float power = source.w*lerp(.63,1.14,impact)*(1-smoothstep(.08,.77,age));
                float2 d = p-source.xy;
                return Ripple(d,radius,width,power) +
                       Ripple(d,radius-.18-.37*age,.77*width,.45*power*smoothstep(0,.16,age));
            }

            half4 FloorFragment(FloorPoint i) : SV_Target
            {
                float2 ground = i.world.xz;
                float2 d = ground - _Player.xy;
                float r2 = dot(d,d);
                float4 water = 0;
                float light = 0;
                bool trail = _Trail0.w+_Trail1.w+_Trail2.w+_Trail3.w>0;
                bool launch = _Takeoff.w>0 && _Takeoff.z<.77;
                bool land = _Landing.w>0 && _Landing.z<.77;
                // The floor fills the screen. Limit the wave field to the
                // player, the takeoff point and the landing site.
                UNITY_BRANCH
                if ((_Contact.y>0 && r2<6.25) || (trail && r2<16) ||
                    (launch && distance(ground,_Takeoff.xy)<3.25) ||
                    (land && distance(ground,_Landing.xy)<4))
                {
                    float time = _Contact.x;
                    float2 p = ground;
                    float2 swell = sin(4.3*p+2.7*p.yx+time*float2(1.6,-2.1));
                    float2 fine = sin(13.8*p-7.2*p.yx+2*swell+time*float2(-2.7,3.2));
                    p += .047*swell+.018*fine;
                    light = saturate(.54+.32*swell.x+.29*fine.y-.26*fine.x);
                    float phase = frac(.77*time);
                    float idle = _Contact.y*(1-_Contact.z)*phase*(1-phase)*(.33+.76*light);
                    water = Ripple(p-_Player.xy,.84+1.24*phase,.034+.046*phase,.88*idle);
                    if (trail)
                        water += Wake(p,_Trail0)+Wake(p,_Trail1)+Wake(p,_Trail2)+Wake(p,_Trail3);
                    if (launch) water += Splash(p,_Takeoff,0);
                    if (land) water += Splash(p,_Landing,1);
                }

                float2 refracted = ground-.13*water.xy;
                float2 uv = TRANSFORM_TEX(refracted,_BaseMap);
                half3 tile = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb;
                half3 color = _BaseColor.rgb*(.112 + tile*1.38);
                color *= .43 + .57*exp2(-.013*r2);

                // Ground the course without darkening the water highlights.
                float4 coord = TransformWorldToShadowCoord(i.world,false);
                half shade = SampleMainLightRealtimeShadow(coord,false);
                color *= 1-.48*(1-shade)*(1-GetMainLightShadowFade(i.world));

                // The shadow follows the player while the ripple stays where they land.
                float height = _Player.z + (1-_Player.w)*1.1;
                float shadow = exp2(-r2*(1.24+.46*height))/(1+.61*height);
                color *= 1-.75*shadow;
                color *= 1-half3(.31,.21,.13)*saturate(water.w);
                color *= 1-saturate(-water.z);
                color += half3(.29,.61,.78)*saturate(water.z)*(.12+.88*light*light);
                return half4(destinationRipple(color,i.world),1);
            }
            ENDHLSL
        }
    }
}
