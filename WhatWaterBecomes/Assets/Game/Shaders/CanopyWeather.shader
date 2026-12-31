Shader "What Water Becomes/Canopy Weather"
{
    Properties
    {
        [NoScaleOffset] _Habitat("Canopy and ground",2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+30" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex WeatherVertex
            #pragma fragment WeatherFragment
            #pragma target 3.5
            #include "RainforestLight.hlsl"

            struct WeatherPoint
            {
                float4 clip : SV_POSITION;
                half4 tint : COLOR;
                float4 uv : TEXCOORD0;
            };

            // Wrap at the far end of a cell and fade near all four edges.
            float3 place(float2 location,float size,out float fade)
            {
                float2 rel = frac((location-_RainforestFocus.xz)/size+.5)-.5;
                fade = 1-smoothstep(.38,.5,max(abs(rel.x),abs(rel.y)));
                float2 xz = _RainforestFocus.xz+size*rel;
                return float3(xz.x,0,xz.y);
            }

            WeatherPoint WeatherVertex(float3 origin : POSITION, float4 uv : TEXCOORD0, half4 tint : COLOR)
            {
                WeatherPoint o;
                float t = WWB_CLOCK;
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float seed = uv.w;
                float phase = 6.283*seed;
                float fade;
                float3 p;
                if (uv.z<.5) // rain, slanted with the same gusts as the leaves
                {
                    float h = 18*frac(origin.y-t*(.70+.39*seed));
                    float2 wind = float2(.059+.036*_RainforestWeather.y,.027);
                    p = place(origin.xz-h*wind,42,fade);
                    p.y = forestHeight(p)+h;
                    float stretch = (.21+.16*seed)*uv.y;
                    p += float3(-wind.x,1,-wind.y)*stretch+right*uv.x*.014;
                    float dist = distance(_WorldSpaceCameraPos,p);
                    fade *= smoothstep(3,10,dist)*smoothstep(0,.44,h);
                    fade *= 1-smoothstep(13,18,h);
                    fade *= step(hash21(origin.zx),.14+.86*WWB_RAIN);
                    tint.a *= (.25+.19*WWB_RAIN)*fade;
                }
                else if (uv.z<1.5) // layers of low, drifting vapour
                {
                    p = place(origin.xz+float2(t*.31,t*.086),74,fade);
                    p.y = forestHeight(p)+origin.y;
                    p += right*uv.x*(7+seed*8)+up*uv.y*(1.56+seed*1.4);
                    tint.a *= fade*smoothstep(1.2,13,forestDepth(p))*(.28+.19*WWB_RAIN);
                }
                else if (uv.z<2.5) // two lobed wings with a stationary hinge
                {
                    float a = t*(.78+.32*seed)+phase;
                    float b = t*(1.23+.19*seed)+phase*3;
                    float2 path = float2(2.4*sin(a)+.63*sin(b),1.51*cos(b));
                    p = place(origin.xz+path,22,fade);
                    // In a downpour a few settle into the low foliage.
                    float rest = smoothstep(.63,1,WWB_RAIN)*smoothstep(.37,.75,seed);
                    p.y = forestHeight(p)+lerp(origin.y+.41*sin(2*a)+.19*sin(3*b),.43,rest);
                    fade *= 1-rest;
                    float2 forward = normalize(float2(2.4*cos(a)+.78*cos(b),-1.93*sin(b))+.001);
                    float flap = .36+1.02*sin((22+12*seed)*t+phase)+.11*sin(37*t+phase);
                    float span = uv.x*(.28+.12*seed);
                    p.xz += float2(forward.y,-forward.x)*span*cos(flap)+forward*uv.y*.29;
                    p.y += abs(span)*sin(flap)+.042*uv.x*cos(b);
                    tint.rgb *= .76+.38*cos(flap);
                    tint.a *= fade*smoothstep(3,6,distance(p,_WorldSpaceCameraPos));
                }
                else if (uv.z<3.5) // tiny midges hanging just above the understory
                {
                    float a = t*(.79+1.17*seed)+phase;
                    float2 path = float2(sin(2*a)+cos(a*.73),sin(a+phase))*.51;
                    p = place(origin.xz+path,27,fade);
                    p.y = forestHeight(p)+origin.y+.29*cos(3*a);
                    p += .095*(right*uv.x+up*uv.y);
                    tint.a *= fade*(.69+.30*sin(3*a))*(1-.56*WWB_RAIN);
                }
                else // veils of light between the crowns
                {
                    p = place(origin.xz,62,fade);
                    p.y = forestHeight(p);
                    fade *= smoothstep(-6,3,forestDepth(p))*(1-.93*WWB_RAIN);
                    float3 beam = skySun();
                    p += right*uv.x*(1.52+seed*2.35)+beam*(7.8+8.2*uv.y);
                    tint.a *= fade*(.76+.19*sin(t*.28+phase));
                }
                o.clip = TransformWorldToHClip(p);
                o.uv = uv;
                o.tint = tint;
                return o;
            }

            half4 WeatherFragment(WeatherPoint i) : SV_Target
            {
                float2 q = i.uv.xy;
                float r = dot(q,q);
                if (i.uv.z<.5)
                    i.tint.a *= saturate(1-r)*(.8-.44*q.y);
                else if (i.uv.z<1.5)
                {
                    float2 p = q*float2(3,1.6)+i.uv.w*83;
                    float v = cloudNoise(p+WWB_CLOCK*.043)+.5*cloudNoise(p*2.62-WWB_CLOCK*.06);
                    i.tint.a *= pow(saturate(1-r),2)*smoothstep(.29,1.35,v);
                }
                else if (i.uv.z>3.5)
                {
                    float u = q.x*(1+.28*q.y)+.085*sin(WWB_CLOCK*.39+i.uv.w*51);
                    float rays = cloudNoise(float2(14*u,i.uv.w*95))+.42*cloudNoise(float2(42*u,4.5));
                    i.tint.a *= exp2(-5*u*u)*saturate(1-q.y*q.y)*(.21+.63*rays);
                }
                else if (i.uv.z>2.5)
                    i.tint.a *= saturate(1-7*r)+.21*saturate(1-r);
                return i.tint;
            }
            ENDHLSL
        }
    }
}
