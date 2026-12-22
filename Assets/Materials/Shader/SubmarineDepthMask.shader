Shader "Custom/RisingInteriorWater"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.12, 0.45, 0.55, 0.55)
        _DeepColor ("Deep Color", Color) = (0.03, 0.16, 0.24, 0.80)
        _DepthDistance ("Depth Fade Distance", Float) = 1.2

        [Header(Foam)]
        _FoamColor ("Foam Color", Color) = (0.75, 0.92, 0.96, 0.9)
        _FoamDistance ("Foam Distance", Range(0.01, 0.8)) = 0.18
        _FoamSpeed ("Foam Wobble Speed", Float) = 2.0

        [Header(Waves)]
        _WaveHeight ("Wave Height", Range(0.0, 0.15)) = 0.03
        _WaveFrequency ("Wave Frequency", Float) = 2.5
        _WaveSpeed ("Wave Speed", Float) = 1.8

        [Header(Bounds Clipping)]
        _SubMinLocal ("Box Min (Local)", Vector) = (-2, -5, -6, 0)
        _SubMaxLocal ("Box Max (Local)", Vector) = (2, 5, 6, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off // Visible depuis le dessus ET depuis le dessous (pièce inondée)

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float _DepthDistance;

                float4 _FoamColor;
                float _FoamDistance;
                float _FoamSpeed;

                float _WaveHeight;
                float _WaveFrequency;
                float _WaveSpeed;

                float4 _SubMinLocal;
                float4 _SubMaxLocal;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float viewZ : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionOS = IN.positionOS.xyz;

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // Vagues simples en world space pour qu'elles restent continues
                float wave = sin(posWS.x * _WaveFrequency + _Time.y * _WaveSpeed)
                           * cos(posWS.z * _WaveFrequency * 0.8 + _Time.y * _WaveSpeed * 1.1);
                posWS.y += wave * _WaveHeight;

                float3 posVS = TransformWorldToView(posWS);
                OUT.positionWS = posWS;
                OUT.viewZ = -posVS.z;
                OUT.positionHCS = TransformWViewToHClip(posVS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Coupe net tout ce qui sort des limites X / Z du Plane
                if (IN.positionOS.x < _SubMinLocal.x || IN.positionOS.x > _SubMaxLocal.x ||
                    IN.positionOS.z < _SubMinLocal.z || IN.positionOS.z > _SubMaxLocal.z)
                {
                    discard;
                }

                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                // Profondeur réelle sous la surface de l'eau
                float waterDepth = max(0.0, sceneEyeDepth - IN.viewZ);

                // Dégradé de couleur selon la profondeur
                float depthFactor = saturate(waterDepth / max(0.001, _DepthDistance));
                half4 waterColor = lerp(_ShallowColor, _DeepColor, depthFactor);

                // Écume animée au contact des murs et des objets
                float foamNoise = sin(IN.positionWS.x * 6.0 + _Time.y * _FoamSpeed)
                                * cos(IN.positionWS.z * 6.0 - _Time.y * _FoamSpeed * 0.9);
                float adjustedFoamDist = _FoamDistance + foamNoise * 0.03;
                float foamMask = 1.0 - smoothstep(0.0, max(0.001, adjustedFoamDist), waterDepth);

                half4 finalColor = lerp(waterColor, _FoamColor, saturate(foamMask));
                return finalColor;
            }
            ENDHLSL
        }
    }
}