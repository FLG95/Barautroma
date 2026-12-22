Shader "Custom/InteriorVolumeMask"
{
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry+10" // Après la coque (2000), avant l'eau (3000)
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            ColorMask 0
            ZWrite Off
            ZTest LEqual // IMPORTANT : la coque extérieure bloque l'écriture du masque
            Cull Off    // Ne dessine que les faces qui regardent vers la caméra

            Stencil
            {
                Ref 1
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionHCS : SV_POSITION; };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}