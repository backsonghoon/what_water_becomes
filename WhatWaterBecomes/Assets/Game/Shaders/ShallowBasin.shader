Shader "What Water Becomes/Shallow Basin"
{
    Properties
    {
        _WaterDetail("Prototype grid",2D) = "gray" {}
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
            // Pull grazing films towards the eye by a single depth unit.
            // The physical separation is provided by the terrain mesh.
            Offset 0, -1
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "ValleyLight.hlsl"
            #include "CourseContact.hlsl"
            #if defined(WWB_SCENE_COLOR)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #endif

            TEXTURE2D(_RiverState);
            TEXTURE2D(_BasinState);
            SAMPLER(sampler_BasinState);
            TEXTURE2D(_WaterDetail);
            SAMPLER(sampler_WaterDetail);
            CBUFFER_START(UnityPerMaterial)
                float4 _BasinWindow;
                float4 _WaterDetail_ST;
                float _HasFlow;
                float _Runoff;
            CBUFFER_END

            struct Point
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 stream : TEXCOORD1; // velocity XZ, depth, foam
                float2 grade : TEXCOORD2;
                float2 grid : TEXCOORD4;
                float4 sheet : TEXCOORD3; // elevation, gradient, lake overlap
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
                return 1-smoothstep(.40,.49,length(offset));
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

            float4 column(uint id)
            {
                return LOAD_TEXTURE2D(_RiverState,int2(id&255u,id>>8u));
            }

            Point SurfaceVertex(float3 position : POSITION,float3 normal : NORMAL,
                                float4 bed : TEXCOORD0,float4 weights : TEXCOORD1,float join : TEXCOORD2)
            {
                Point o;
                o.world = TransformObjectToWorld(position);
                o.grid = TRANSFORM_TEX(position.xz,_WaterDetail);
                // The continuous watercourse and the simulated perturbation
                // are both height fields. Add their gradients in world space.
                float3 baseNormal = TransformObjectToWorldNormal(normal);
                o.grade = baseNormal.xz/max(.25,baseNormal.y);
                o.sheet = 0;
                if (_Runoff>.5)
                {
                    // The thin film ends at the intersection of the
                    // moving water plane with each bank triangle.
                    o.stream = float4(bed.xy,weights.x,bed.w);
                    o.sheet = float4(weights.yzw,join);
                    o.clip = TransformWorldToHClip(o.world);
                    return o;
                }
                float4 state;
                if (_HasFlow>.5)
                {
                    // LakeSurface keeps the exact barycentric coordinates
                    // of each new vertex in its coarse simulation face.
                    state = column((uint)bed.x);
                    if (any(weights.xy>0))
                        state += weights.x*(column((uint)bed.y)-state)+weights.y*(column((uint)bed.w)-state);
                }
                else state = float4(TransformObjectToWorldDir(float3(bed.x,0,bed.y),false).xz,0,bed.w);
                float2 offset = (o.world.xz-_BasinWindow.xy)*_BasinWindow.z;
                float crest = _BasinWindow.z==0 ? 0 :
                    stateAt(offset+.5+_BasinWindow.w).x*fieldMask(offset);
                float depth = bed.z+state.z;
                float wave = max(min(0,.004-depth),smoothstep(.016,.1,depth)*crest);
                o.world.y += state.z+wave;
                o.stream = float4(state.xy,depth+wave,state.w);
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }

            // Two crossing wave trains. The flow moves these highlights,
            // while the prototype grid stays registered to the stream bed.
            half4 wavelets(float2 p)
            {
                float2 phases = float2(dot(p,float2(24.1,11.3)),dot(p,float2(-9.7,29.4)));
                float2 pair = sin(phases+1.35*sin(phases.yx*.45));
                float2 secondary = sin(phases*1.78+pair.yx);
                return half4(.5+.32*pair+.18*secondary,.5+.25*(pair.x+secondary.y),
                             .5+.25*(pair.y-secondary.x));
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
                return lerp(wavelets(u),wavelets(w),abs(2*a-1));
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
                // A runoff mesh already carries its own gradient.
                float4 wave;
                UNITY_BRANCH if (film>.5)
                    wave = float4(i.sheet.x,clamp(i.sheet.yz,-.65,.65),0)*bank;
                else
                    wave = sampleBasin(p)*bank;
                float t = _Time.y;
                float2 drift = p-.33*wave.yz;
                float4 a = advect(drift,flow,.115,2.36,.01);
                float4 b = advect(drift,flow,.318,1.64,.23);
                float2 fine = (a.xy-.5)+.62*(b.xy-.5);
                float2 swell = sin(float2(dot(p,float2(1.44,.73))-.85*t,dot(p,float2(-.7,1.69))+.72*t));
                float steep = length(wave.yz);
                float white = i.stream.w;
                // Wind ripples cross the solved flow. Their amplitude
                // falls off on the last millimetres of the strand.
                float2 wind = float2(.067,-.038);
                float2 facets = .5*sin(2.7*p.yx+wind*t*9+swell);
                float2 ripple = (.012*swell+.029*facets+(.031+.037*wave.w+.056*white+.019*speed)*fine)
                               *lerp(.42,1,bank);
                // A mound of newly delivered water changes the refraction
                // and reflection even after the fine ripples have passed.
                float3 face = cross(ddy(i.world),ddx(i.world));
                float2 grade = face.xz*sign(face.y)/max(abs(face.y),1e-7);
                float2 slope = lerp(i.grade,clamp(grade,-2,2),.48*(1-film))
                             +ripple-lerp(.76,.23,film)*wave.yz;
                float3 n = normalize(float3(slope.x,1,slope.y));
                float nv = saturate(dot(n,v));
                float3 r = reflect(-v,n);
                float shore = 1-smoothstep(.016,.081,depth);
                half lit = canopyShadow(i.world);
                float caustic = pow(saturate(.81*b.b+.42*a.b),1.8);
                float air = saturate(wave.w*1.25+max(0,wave.x)*2.37+steep*.32);
                float front = saturate(6.6*steep+8.2*abs(wave.x));
                float disturbed = saturate(film+front+wave.w);
                float focus = saturate(.22+.92*steep+2*wave.x);
                #if defined(WWB_SCENE_COLOR)
                // The simulated water column sets attenuation and refraction.
                // Fade at the banks and cap the offset at foreground edges.
                float path = depth/max(.36,nv);
                float3 shift = float3(-n.x,0,-n.z);
                float2 offset = TransformWorldToViewDir(shift,false).xy*
                    float2(UNITY_MATRIX_P._m00,UNITY_MATRIX_P._m11*_ProjectionParams.x);
                offset *= .18*min(.38,path)*(1-shore)/max(.25,TransformWorldToHClip(i.world).w);
                half3 bed = SampleSceneColor(saturate(uv+clamp(offset,-.004,.004)));
                float rimLight = saturate(dot(-wave.yz,skySun().xz)*1.7+wave.x*1.35);
                // Runoff and pools come from the player. Transmit the terrain
                // itself, including its grid, without the river's depth colour.
                UNITY_BRANCH if (film>.5)
                {
                    bed *= waterTransmission(path);
                    bed += (.15+bed)*.36*caustic*focus*lit;
                }
                else
                {
                    float3 transmission = exp(-path*float3(16.3,5.82,4.81));
                    float3 scatter = lerp(float3(.009,.318,.287),float3(.004,.086,.157),
                                          smoothstep(.14,.51,path+.065*(a.x-.5)));
                    bed = bed*transmission + scatter*(1-transmission);
                    half3 causticLight = lerp(half3(.52,1.13,1.21),1.,disturbed);
                    bed += (.15+bed)*causticLight*caustic*focus*lit;
                }
                bed += .29*rimLight*lit;
                #else
                // Without a scene copy the terrain shows through the blend.
                half3 bed = lerp(half3(.048,.329,.344),.18,film)*(.65+.37*lit+.47*caustic);
                #endif

                if (film<.5)
                {
                    half tile = SAMPLE_TEXTURE2D(_WaterDetail,sampler_WaterDetail,i.grid).r;
                    bed *= .88+1.87*min(.23,tile);
                    bed += half3(.25,.47,.59)*max(0,tile-.12);
                }
                float sheet = smoothstep(.005,.095,depth);
                float exposed = film*(1-smoothstep(.05,.83,i.sheet.w));
                // Reflect the same low-frequency cloud cover as the banks.
                // A single projected layer is enough to reveal the wave slope.
                half cover = 1-cloudShadow(float3(r.x,0,r.z)*190);
                half3 mirror = lerp(airLight(r),half3(1.08,1.01,.86),cover*1.75);
                float fresnel = .021+.979*pow(1-nv,5);
                mirror = lerp(mirror,Luminance(mirror),disturbed);
                half3 color = lerp(bed,mirror,saturate(.089+fresnel+.18*steep+.082*exposed));
                color *= .67+.33*lit;
                float2 delta = p-_CoursePlayer.xz;
                float height = max(0,_CoursePlayer.y-i.world.y);
                float shadow = exp2(-dot(delta,delta)*.87/(1+height*.36))/(1+.85*height);
                color *= 1-.47*shadow*saturate(_CoursePlayer.w*2);
                float sun = saturate(dot(r,skySun()));
                float rough = saturate(.46*white+.31*wave.w+.18*speed);
                half3 sunlight = lerp(_MainLightColor.rgb,Luminance(_MainLightColor.rgb),disturbed);
                color += lit*sunlight*(pow(sun,lerp(524,108,rough))*2.07+pow(sun,39)*.15);

                // Footfalls and impacts disturb the river, but introduce no dye.
                float glint = bell((r.y-.19+.043*a.x)*19)*.48+bell((r.y-.45+.042*b.y)*24)*.18;
                float lightSlope = dot(wave.yz,float2(.83,.56));
                float crest = smoothstep(.003,.039,wave.x+.016*steep);
                float trough = smoothstep(.002,.031,-wave.x);
                color *= 1-.47*front-.27*trough;
                // Thin moving glints ride the exposed face. Preserve
                // deep transmission in the space between two fronts.
                half3 highlight = lerp(WaterGlint,1.,disturbed);
                half3 rim = lerp(WaterRim,.84,disturbed);
                color += .68*crest*(.153+.107*a.a);
                color += highlight*(glint*(.04+steep)+.047*air+.055*front
                                    +.32*saturate(8*lightSlope)+.115*saturate(10*wave.x));
                float froth = saturate(air+.89*white);
                float bubbles = smoothstep(.82-froth*.46,1.05-froth*.47,.83*a.a+.57*b.a);
                float foam = froth*(.105+.81*bubbles);
                float lace = smoothstep(.69,.92,b.g*.59+a.a*.55);
                foam += lace*(.26*shore+.29*saturate(speed-.29))+.04*shore;
                color = lerp(color,highlight*(.86+.21*a.b),saturate(foam));
                color += rim*shore*(.067+.09*b.a);
                color += exposed*rim*(.075+.09*saturate(speed*.43))*
                         smoothstep(.22,.93,a.b+.53*b.a);
                float fringe = bell((depth-.036-.016*(a.r+b.g-1)-.007*swell.x)*62);
                color += (1-film)*fringe*highlight*(.06+.26*smoothstep(.43,.83,a.a+.29*b.a));
                float alpha = .923+.25*froth+.19*steep+.2*fresnel-.19*shore;
                float filmAlpha = .12+.12*sheet+.2*foam+.23*steep+.46*fresnel;
                #if !defined(WWB_SCENE_COLOR)
                alpha -= .21;
                filmAlpha *= .7;
                #endif
                alpha = lerp(alpha,saturate(filmAlpha),film);
                alpha *= 1-smoothstep(.35,1,i.sheet.w);
                // The terrain behind a film already includes aerial perspective.
                color = lerp(valleyHaze(color,i.world),color,film);
                return half4(color,saturate(alpha)*smoothstep(
                    lerp(.006,.0015,film),lerp(.032,.014,film),depth));
            }
            ENDHLSL
        }
    }
}
