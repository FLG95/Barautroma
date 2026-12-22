Shader "Custom/WindowFog"
{
    Properties
    {
        _FogColor ("Fog Color", Color) = (0.04, 0.22, 0.30, 1)
        _FogDensity ("Fog Density", Range(0.0, 0.3)) = 0.06
        _BaseTint ("Glass Tint Alpha", Range(0.0, 0.6)) = 0.15
    }
    SubShader
    {
        Tags { "RenderType"="Transparent+10" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _FogColor;
                float _FogDensity;
                float _BaseTint;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float viewZ : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posVS = TransformWorldToView(TransformObjectToWorld(IN.positionOS.xyz));
                OUT.viewZ = -posVS.z; // Distance entre la caméra et la vitre
                OUT.positionHCS = TransformWViewToHClip(posVS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);

                // Distance réelle de l'eau DERRIÈRE la vitre
                float waterThickness = max(0.0, sceneEyeDepth - IN.viewZ);
                float fogFactor = 1.0 - exp(-waterThickness * _FogDensity);
                float alpha = saturate(max(_BaseTint, fogFactor));

                return half4(_FogColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}