Shader "What Water Becomes/Controls"
{
    Properties
    {
        [HideInInspector] _Control("Control state", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" "RenderType"="Transparent" }
        Pass
        {
            Name "Controls"
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex HintsVertex
            #pragma fragment HintsFragment
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Control;
                float4 _MoveKeys;
                float4 _JumpKey;
                float4 _DashKey;
                float4 _SpinKey;
                float4 _JetKey;
                float _Spinning;
                float _Pouring;
            CBUFFER_END
            #include "KeyHints.hlsl"

            struct ScreenPoint { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };

            ScreenPoint HintsVertex(float2 uv : TEXCOORD0)
            {
                ScreenPoint o;
                o.uv = uv;
                // Collapse the hidden quad before rasterization.
                float2 xy = (uv*2-1)*float2(1,_ProjectionParams.x);
                o.clip = float4(xy*step(.5,_Control.w),.5,1);
                return o;
            }

            half4 HintsFragment(ScreenPoint i) : SV_Target
            {
                return DrawHints(i.uv);
            }
            ENDHLSL
        }
    }
}
