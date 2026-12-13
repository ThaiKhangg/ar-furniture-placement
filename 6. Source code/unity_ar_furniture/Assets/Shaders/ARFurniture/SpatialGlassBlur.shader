Shader "ARFurniture/SpatialGlassBlur"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _VeilColor ("Cool Midnight Slate Veil", Color) = (0.059, 0.090, 0.165, 0.74)
        _BlurRadius ("Kawase Blur Radius", Range(0, 6)) = 2.6
        _TopRimAlpha ("Top Specular Rim Alpha", Range(0, 0.5)) = 0.22

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "SpatialGlassBlurPass"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half4  color       : COLOR;
                float2 uv          : TEXCOORD0;
                float4 screenPos   : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D_X(_CameraOpaqueTexture);
            SAMPLER(sampler_CameraOpaqueTexture);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _VeilColor;
                float _BlurRadius;
                half  _TopRimAlpha;
                float4 _CameraOpaqueTexture_TexelSize;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color * _Color;
                OUT.screenPos = ComputeScreenPos(OUT.positionHCS);
                return OUT;
            }

            half3 SampleKawaseBlur(float2 uv)
            {
                float2 texel = _CameraOpaqueTexture_TexelSize.xy;
                texel = max(texel, float2(1.0 / 1080.0, 1.0 / 2400.0));
                float2 d1 = texel * _BlurRadius;
                float2 d2 = texel * (_BlurRadius * 2.1);

                half3 acc = SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv).rgb * 0.20h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2( d1.x,  d1.y)).rgb * 0.12h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2(-d1.x,  d1.y)).rgb * 0.12h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2( d1.x, -d1.y)).rgb * 0.12h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2(-d1.x, -d1.y)).rgb * 0.12h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2( d2.x,  0.0)).rgb * 0.08h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2(-d2.x,  0.0)).rgb * 0.08h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2( 0.0,   d2.y)).rgb * 0.08h;
                acc += SAMPLE_TEXTURE2D_X(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv + float2( 0.0,  -d2.y)).rgb * 0.08h;
                return acc;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 spriteSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * IN.color;
                if (spriteSample.a < 0.004h)
                    discard;

                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                half3 bgBlur = SampleKawaseBlur(screenUV);

                // Khir am vang/nau cua nen phong bang cach giam bao hoa va ha do sang truoc khi pha xanh than #0F172A
                half bgLuma = dot(bgBlur, half3(0.299h, 0.587h, 0.114h));
                half hasBg = smoothstep(0.002h, 0.025h, bgLuma);
                half3 coolBg = lerp(bgBlur, bgLuma.xxx * half3(0.84h, 0.92h, 1.05h), 0.45h);

                half bodyMask = smoothstep(0.55h, 0.80h, spriteSample.a);
                half3 frostedBody = lerp(coolBg, _VeilColor.rgb, _VeilColor.a);
                half3 blendedRgb = lerp(spriteSample.rgb, frostedBody, bodyMask * hasBg * 0.65h);

                // Vien sang manh 1px trang 20-22% o canh tren the kinh
                half topRim = smoothstep(0.94h, 0.995h, (half)IN.uv.y) * bodyMask * _TopRimAlpha;
                blendedRgb = saturate(blendedRgb + topRim);

                half finalAlpha = lerp(spriteSample.a, max(spriteSample.a * 0.95h, 0.86h), bodyMask * hasBg);
                return half4(blendedRgb, finalAlpha);
            }
            ENDHLSL
        }
    }
}
