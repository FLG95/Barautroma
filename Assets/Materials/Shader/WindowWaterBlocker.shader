Shader "Custom/WindowWaterBlocker"
{
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Transparent-1" // Juste AVANT l'eau (3000)
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            ColorMask 0  // Totalement invisible
            ZWrite On    // Bloque l'eau derrière lui
            ZTest LEqual
            Cull Off     // Bloque depuis l'intérieur ET l'extérieur
            Offset 1, 1
        }
    }
}