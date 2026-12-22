Shader "Custom/UnderwaterCaveSkybox"
{
    Properties
    {
        _TopColor ("Top Color (Surface Glow)", Color) = (0.04, 0.22, 0.28, 1)
        _HorizonColor ("Horizon / Fog Color", Color) = (0.01, 0.06, 0.09, 1)
        _BottomColor ("Bottom Color (Abyss)", Color) = (0.005, 0.02, 0.03, 1)
        _TopExponent ("Top Falloff", Range(0.5, 8.0)) = 2.5
        _BottomExponent ("Bottom Falloff", Range(0.5, 8.0)) = 1.5

        [Header(Light Shafts)]
        _LightColor ("Ambient Glow Color", Color) = (0.10, 0.45, 0.50, 1)
        _GlowIntensity ("Glow Intensity", Range(0.0, 2.0)) = 0.6
        _GlowSpeed ("Drift Speed", Float) = 0.15
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _BottomColor;
                float _TopExponent;
                float _BottomExponent;
                half4 _LightColor;
                float _GlowIntensity;
                float _GlowSpeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dir = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 d = normalize(IN.dir);

                // Dégradé vertical : abysses en bas, lueur froide en haut
                half3 col;
                if (d.y >= 0.0)
                    col = lerp(_HorizonColor.rgb, _TopColor.rgb, pow(saturate(d.y), _TopExponent));
                else
                    col = lerp(_HorizonColor.rgb, _BottomColor.rgb, pow(saturate(-d.y), _BottomExponent));

                // Légère lueur ondulante au plafond (façon lumière filtrée par la roche/eau)
                float topMask = saturate(d.y * 1.4 - 0.1);
                float wave1 = sin(d.x * 5.0 + _Time.y * _GlowSpeed) * cos(d.z * 4.5 - _Time.y * _GlowSpeed * 0.8);
                float wave2 = sin(d.x * 9.0 - _Time.y * _GlowSpeed * 0.6) * sin(d.z * 8.0 + _Time.y * _GlowSpeed * 0.5);
                float glow = saturate(wave1 * 0.5 + wave2 * 0.5 + 0.35) * topMask;

                col += _LightColor.rgb * glow * _GlowIntensity;

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}