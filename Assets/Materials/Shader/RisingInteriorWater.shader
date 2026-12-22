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
            Cull Off // Visible du dessus ET du dessous (quand tu es submergé)
            
            Stencil
            {
                Ref 1
                Comp Equal
            }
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
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // Vagues en world space pour que tous les étages restent raccordés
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
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                float waterDepth = max(0.0, sceneEyeDepth - IN.viewZ);
                float depthFactor = saturate(waterDepth / max(0.001, _DepthDistance));
                half4 waterColor = lerp(_ShallowColor, _DeepColor, depthFactor);

                float foamNoise = sin(IN.positionWS.x * 6.0 + _Time.y * _FoamSpeed)
                                * cos(IN.positionWS.z * 6.0 - _Time.y * _FoamSpeed * 0.9);
                float adjustedFoamDist = _FoamDistance + foamNoise * 0.03;
                float foamMask = 1.0 - smoothstep(0.0, max(0.001, adjustedFoamDist), waterDepth);

                return lerp(waterColor, _FoamColor, saturate(foamMask));
            }
            ENDHLSL
        }
    }
}