// Calcule la carte du gazon : une image de tout le sol du stade (couleur et usure), dessinée une
// fois au lancement. Le sol et les brins d'herbe la lisent ensuite au lieu de tout recalculer.
Shader "Hidden/TennisPhone/GrassBake"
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
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Grass.cginc"

            float4 _BakeRect;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float wear;
                fixed3 c = GrassPaint(_BakeRect.xy + i.uv * _BakeRect.zw, wear);
                return fixed4(c, wear);
            }
            ENDCG
        }
    }
}
