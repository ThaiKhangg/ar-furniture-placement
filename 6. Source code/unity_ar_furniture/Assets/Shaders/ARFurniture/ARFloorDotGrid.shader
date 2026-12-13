Shader "ARFurniture/ARFloorDotGrid"
{
    Properties
    {
        _DotColor ("Dot Color", Color) = (0.14, 0.86, 0.58, 0.72)
        _FillColor ("Subtle Fill Color", Color) = (0.10, 0.72, 0.50, 0.045)
        _GridSpacing ("Grid Spacing (m)", Range(0.08, 0.40)) = 0.18
        _DotRadius ("Dot Radius (UV)", Range(0.03, 0.20)) = 0.085
        _FadeStart ("Fade Start Dist (m)", Range(1.0, 6.0)) = 2.6
        _FadeEnd ("Fade End Dist (m)", Range(2.0, 9.0)) = 5.2
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-10"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "ARFloorDotGridPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _DotColor;
                half4 _FillColor;
                float _GridSpacing;
                float _DotRadius;
                float _FadeStart;
                float _FadeEnd;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(OUT.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 cell = frac(IN.positionWS.xz / max(_GridSpacing, 0.04)) - 0.5;
                float d = length(cell);
                half dotMask = 1.0h - smoothstep(_DotRadius * 0.70, _DotRadius * 1.15, d);

                float camDist = length(_WorldSpaceCameraPos.xz - IN.positionWS.xz);
                half distFade = 1.0h - smoothstep(_FadeStart, max(_FadeStart + 0.5, _FadeEnd), camDist);

                half3 rgb = lerp(_FillColor.rgb, _DotColor.rgb, dotMask);
                half alpha = lerp(_FillColor.a, _DotColor.a, dotMask) * distFade;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}

