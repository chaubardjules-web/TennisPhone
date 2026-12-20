// Sol du stade : gazon en bandes de tonte, taches, usure et vagues de vent, calculés dans le repère
// du monde (voir Grass.cginc). Une seule matière couvre le court et ses abords. Les brins d'herbe en
// relief sont dessinés par-dessus (TennisPhone/GrassShell).
Shader "TennisPhone/Ground"
{
    Properties
    {
        _ColorA ("Bande claire", Color) = (0.42, 0.66, 0.24, 1)
        _ColorB ("Bande sombre", Color) = (0.30, 0.54, 0.18, 1)
        _StripeWidth ("Largeur d'une bande (m)", Float) = 1.37
        _Grain ("Grain", 2D) = "gray" {}
        _Fine ("Echelle du grain fin", Float) = 0.9
        _Coarse ("Echelle des taches", Float) = 0.07
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Lambert
        #pragma target 3.0
        #include "Grass.cginc"

        struct Input
        {
            float3 worldPos;
        };

        void surf(Input IN, inout SurfaceOutput o)
        {
            float wear;
            fixed3 c = GrassColor(IN.worldPos.xz, wear);

            // Sous les brins, la terre et les racines : plus sombre.
            c = lerp(c * 0.86, fixed3(0.8, 0.8, 0.76), CourtLine(IN.worldPos.xz));
            o.Albedo = c * NetShadow(IN.worldPos);
        }
        ENDCG
    }

    Fallback "Diffuse"
}
