Shader "Custom/UnderwaterFogMasked"
{
    Properties
    {
        _FogColor ("Fog Color", Color) = (0.04, 0.18, 0.24, 1)
        _FogDensity ("Fog Density", Range(0, 0.2)) = 0.04
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+100" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        // Clé du système : ne s'applique PAS là où InteriorWaterMask a écrit 1
        Stencil
        {
            Ref 1
            Comp NotEqual
        }

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _FogColor;
                float _FogDensity;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // Lit la vraie profondeur à l'écran, indépendamment de la taille/ratio du Quad
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float linearDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                float fogFactor = 1.0 - exp(-linearDepth * _FogDensity);
                return half4(_FogColor.rgb, saturate(fogFactor));
            }
            ENDHLSL
        }
    }
}