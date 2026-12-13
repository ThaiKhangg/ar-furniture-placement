Shader "ARFurniture/CollisionFresnelRim"
{
    Properties
    {
        [HDR] _RimColor ("HDR Rim Glow Color", Color) = (1.55, 0.24, 0.19, 1.0)
        _RimPower ("Fresnel Power", Range(1.0, 5.0)) = 1.85
        _PulseSpeed ("Pulse Speed", Range(0.0, 12.0)) = 6.5
        _BaseTintAlpha ("Inner Tint Alpha", Range(0.0, 0.4)) = 0.20
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+20"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "CollisionFresnelPass"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS    : TEXCOORD0;
                float3 viewDirWS   : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                half  _RimPower;
                half  _PulseSpeed;
                half  _BaseTintAlpha;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posIn = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posIn.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posIn.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half3 N = normalize(IN.normalWS);
                half3 V = normalize(IN.viewDirWS);
                half ndotv = saturate(dot(N, V));
                half fresnel = pow(1.0h - ndotv, _RimPower);
                half pulse = 0.72h + 0.28h * sin(_Time.y * _PulseSpeed);
                half alpha = saturate((_BaseTintAlpha + fresnel * 1.15h) * pulse * _RimColor.a);
                return half4(_RimColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
