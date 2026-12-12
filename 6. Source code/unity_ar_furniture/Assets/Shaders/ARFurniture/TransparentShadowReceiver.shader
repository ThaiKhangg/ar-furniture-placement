Shader "ARFurniture/TransparentShadowReceiver"
{
    Properties
    {
        _ShadowColor ("Shadow Color", Color) = (0.04, 0.05, 0.08, 0.46)
        _EdgeFade ("Radial Edge Fade", Range(0.05, 0.5)) = 0.20
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-5"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Name "ShadowReceiverForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadowColor;
                half _EdgeFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                half shadowAtten = MainLightRealtimeShadow(shadowCoord);
                half shadowFade = GetMainLightShadowFade(input.positionWS);

                // Lam mem vien quad nhan bong de khong lo ranh gioi mat phang
                float2 centered = input.uv * 2.0 - 1.0;
                half radialDist = length(centered);
                half edgeMask = 1.0h - smoothstep(1.0h - _EdgeFade, 1.0h, radialDist);

                half shadowStrength = (1.0h - shadowAtten) * (1.0h - shadowFade) * edgeMask;
                half finalAlpha = saturate(shadowStrength * _ShadowColor.a);
                return half4(_ShadowColor.rgb, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
