Shader "Custom/RoofHeightCapture"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4x4 _SubWorldToLocal;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float localY : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);

                // On enregistre la hauteur Y LOCALE au sous-marin
                OUT.localY = mul(_SubWorldToLocal, float4(posWS, 1.0)).y;
                return OUT;
            }

            float4 frag(Varyings IN) : SV_Target
            {
                return float4(IN.localY, 0, 0, 1);
            }
            ENDHLSL
        }
    }
}