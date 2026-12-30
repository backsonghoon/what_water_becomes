Shader "What Water Becomes/Shore Grass"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Sedges"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GrassVertex
            #pragma fragment GrassFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "CourseContact.hlsl"
            #include "ValleyLight.hlsl"
            TEXTURE2D(_RunoffWetness);
            SAMPLER(sampler_RunoffWetness);
            float4 _WetWindow;

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tint : COLOR;
            };

            Varyings GrassVertex(float3 position : POSITION,float3 normal : NORMAL,half4 tint : COLOR)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(position);
                float phase = dot(p.xz,float2(.69,.46))-.94*_Time.y;
                float wind = sin(phase)+.36*sin(4.36*phase+1.3*p.z);
                float2 delta = p.xz-_CoursePlayer.xz;
                float brush = saturate(1.24-dot(delta,delta))*saturate(1.62-abs(p.y-_CoursePlayer.y));
                p.xz += tint.a*(wind*float2(.078,.041)+brush*delta*.67);
                float2 uv=(position.xz-_WetWindow.xy)*_WetWindow.z+.5;
                float wet=0;
                if (_WetWindow.z>0 && all(abs(uv-.5)<.49))
                    wet=SAMPLE_TEXTURE2D_LOD(_RunoffWetness,sampler_RunoffWetness,uv,0).r;
                p.y -= tint.a*(.021*wind*wind+.28*brush+.16*wet);
                tint.rgb*=lerp(half3(1,1,1),half3(.45,.67,.66),wet);
                o.world = p;
                o.normal = TransformObjectToWorldNormal(normal);
                o.tint = tint;
                o.clip = TransformWorldToHClip(p);
                return o;
            }

            half4 GrassFragment(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                float wrap = .42+.38*abs(dot(n,skySun()));
                float glow = pow(saturate(dot(-eye,skySun())),3)*i.tint.a;
                half3 light = half3(.32,.44,.51)+canopyShadow(i.world)*
                             (half3(1.15,1.04,.71)*wrap+half3(1.36,1.14,.28)*glow);
                return half4(valleyHaze(light*i.tint.rgb,i.world),1);
            }
            ENDHLSL
        }
    }
}
