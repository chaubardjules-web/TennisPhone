// Les brins d'herbe : des couches fines empilées au-dessus du sol. Chaque couche ne garde que les
// brins assez hauts pour l'atteindre (image « Brins » : une hauteur par brin), ce qui donne une
// herbe en relief, dont le haut ondule avec le vent. Les brins sont plus courts là où le gazon est
// usé, peints en blanc sur les lignes du court, et absents au-delà de la portée.
// Le premier jeu de coordonnées porte la hauteur de la couche, de 0 (sol) à 1 (pointes).
Shader "TennisPhone/GrassShell"
{
    Properties
    {
        _ColorA ("Bande claire", Color) = (0.42, 0.66, 0.24, 1)
        _ColorB ("Bande sombre", Color) = (0.30, 0.54, 0.18, 1)
        _StripeWidth ("Largeur d'une bande (m)", Float) = 1.37
        _Grain ("Grain", 2D) = "gray" {}
        _Fine ("Echelle du grain fin", Float) = 0.9
        _Coarse ("Echelle des taches", Float) = 0.07
        _Blades ("Brins", 2D) = "gray" {}
        _BladeScale ("Repetitions des brins par metre", Float) = 1.1
        _Range ("Portee des brins (m)", Float) = 34
        _Cutoff ("Seuil", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" }
        LOD 200
        Cull Back

        CGPROGRAM
        #pragma surface surf Lambert alphatest:_Cutoff vertex:vert
        #pragma target 3.0
        #include "Grass.cginc"

        sampler2D _Blades;
        float _BladeScale;
        float _Range;

        struct Input
        {
            float3 worldPos;
            float layer;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.layer = v.texcoord.x;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 p = IN.worldPos.xz;
            float h = IN.layer;
            float reach = saturate((_Range - distance(_WorldSpaceCameraPos, IN.worldPos)) / 8.0);

            // Le vent pousse le haut des brins, pas leur pied.
            float wind = GrassWind(p * 2.3);
            float2 sway = float2(0.012, 0.007) * wind * h * h;
            fixed4 blade = tex2D(_Blades, (p + sway) * _BladeScale);
            fixed4 clump = tex2D(_Blades, p * _BladeScale * 0.23 + 0.5);

            float wear;
            fixed3 c = GrassColor(p, wear);

            // Hauteur du brin : touffes inégales, herbe rase là où elle est usée.
            // Sur une ligne, l'herbe est peinte en blanc et roulée : brins un peu plus courts.
            float chalk = CourtLine(p);
            float tall = blade.r * (0.72 + 0.28 * clump.g) * (1.0 - 0.82 * wear) * (1.0 - 0.22 * chalk) * reach;
            o.Alpha = step(h, tall);

            // Pied du brin dans l'ombre, pointe claire et un peu plus jaune.
            c *= lerp(0.7, 1.16, h) * (0.9 + 0.22 * blade.g);
            c = lerp(c, c * fixed3(1.1, 1.05, 0.8), h * 0.35);
            c = lerp(c, fixed3(0.95, 0.95, 0.9) * lerp(0.74, 1.06, h) * (0.93 + 0.1 * blade.g), chalk);
            o.Albedo = c * NetShadow(IN.worldPos);
        }
        ENDCG
    }

    Fallback Off
}
