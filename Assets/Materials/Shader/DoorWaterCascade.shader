Shader "Custom/DoorWaterCascade"
{
    Properties
    {
        _WaterColor ("Water Color", Color) = (0.10, 0.45, 0.55, 0.72)
        _FoamColor ("Foam Color", Color) = (0.85, 0.96, 1.0, 0.95)
        _FlowSpeed ("Flow Speed", Float) = 3.5
        _StreakScale ("Streak Scale", Float) = 10.0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+1" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _WaterColor;
                float4 _FoamColor;
                float _FlowSpeed;
                float _StreakScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // UV qui défile vers le bas de la cascade
                float vScroll = IN.uv.y - _Time.y * _FlowSpeed;

                // Stries verticales simulant le courant rapide
                float streak1 = sin(IN.uv.x * _StreakScale * 3.14159 + sin(vScroll * 6.0) * 0.6);
                float streak2 = cos(IN.uv.x * _StreakScale * 5.2 - vScroll * 8.0);
                float streaks = saturate((streak1 * 0.5 + 0.5) * 0.6 + (streak2 * 0.5 + 0.5) * 0.4);

                // Plus d'écume en haut (passage du seuil) et en bas (impact)
                float impactFoam = smoothstep(0.65, 1.0, IN.uv.y) + (1.0 - smoothstep(0.0, 0.25, IN.uv.y)) * 0.5;
                float foamMask = saturate(streaks * 0.55 + impactFoam * 0.75);

                half4 col = lerp(_WaterColor, _FoamColor, foamMask);

                // Fondu léger sur les bords gauche/droite pour éviter un ruban trop rigide
                float edgeFade = smoothstep(0.0, 0.12, IN.uv.x) * smoothstep(1.0, 0.88, IN.uv.x);
                col.a *= edgeFade;

                return col;
            }
            ENDHLSL
        }
    }
}