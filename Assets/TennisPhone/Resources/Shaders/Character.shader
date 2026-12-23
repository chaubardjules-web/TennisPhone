// Personnage peint : la couleur vient d'une image dessinée, déjà ombrée. La lumière du stade
// l'enveloppe en douceur (pas de côté noir) et un liseré clair détache la silhouette du décor.
//
// Le visage vit : l'image est lue un peu à côté autour des sourcils, des yeux et de la bouche,
// ce qui les déplace (sourcils levés ou froncés, yeux plissés, coins de la bouche), les paupières
// se ferment, et la bouche s'ouvre sur les dents. Les repères sont ceux de la carte du visage
// (Design/modele/trellis/texture.py), en pixels d'une image de 3072 x 1936, y vers le bas ; ils
// valent pour toutes les variantes de couleurs, qui partagent la même carte.
//
// La couleur des sommets dit où le tissu blanc peut prendre la couleur de l'équipe (rouge = 1) :
// partout sauf sur le visage (blanc des yeux) et les chaussures.
Shader "TennisPhone/Character"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Wrap ("Enveloppe de la lumiere", Range(0, 1)) = 0.65
        _Rim ("Lisere", Range(0, 1)) = 0.18
        _Team ("Couleur d'equipe (tissus blancs)", Color) = (1, 1, 1, 1)
        _FaceA ("Sourcils leves, sourcils fronces, sourire, bouche ouverte", Vector) = (0, 0, 0, 0)
        _FaceB ("Paupieres fermees, yeux plisses", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Soft addshadow fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        half _Wrap;
        half _Rim;
        fixed4 _Team;
        float4 _FaceA;
        float4 _FaceB;

        static const float2 Atlas = float2(3072.0, 1936.0);
        static const float2 BrowLeft = float2(156.0, 1666.0);
        static const float2 BrowRight = float2(306.0, 1660.0);
        static const float2 EyeLeft = float2(168.0, 1707.0);
        static const float2 EyeRight = float2(300.0, 1702.0);
        static const float2 CornerLeft = float2(158.0, 1833.0);
        static const float2 CornerRight = float2(312.0, 1829.0);
        static const float MouthX = 234.0;
        static const float MouthHalf = 76.0;     // demi-largeur de la bouche
        static const float LipY = 1831.0;        // hauteur des coins de la bouche
        static const float LipDip = 10.0;        // la ligne des lèvres descend d'autant au milieu
        static const float ChinY = 1916.0;

        float Blob(float2 p, float2 center, float2 radius)
        {
            float2 d = (p - center) / radius;
            return exp(-dot(d, d));
        }

        float2 ToUv(float2 pixel)
        {
            return float2(pixel.x / Atlas.x, 1.0 - pixel.y / Atlas.y);
        }

        /// Hauteur de la ligne des lèvres à cette abscisse, coins relevés ou tombants compris.
        float LipLine(float x, float smile, out float across)
        {
            float dx = (x - MouthX) / MouthHalf;
            across = saturate(1.0 - dx * dx);
            float corners = smile * (smile > 0.0 ? 10.0 : 12.0);
            return (LipY - corners) + (LipDip + corners) * across;
        }

        struct Input
        {
            float2 uv_MainTex;
            float3 viewDir;
            fixed4 color : COLOR;
        };

        half4 LightingSoft(SurfaceOutput s, half3 lightDir, half atten)
        {
            half nl = dot(s.Normal, lightDir);
            half diffuse = saturate((nl + _Wrap) / (1.0 + _Wrap));
            half4 c;
            c.rgb = s.Albedo * _LightColor0.rgb * (diffuse * lerp(0.55, 1.0, atten));
            c.a = s.Alpha;
            return c;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            // Visage : où lire l'image pour ce point, en pixels de la carte.
            float2 p = float2(IN.uv_MainTex.x * Atlas.x, (1.0 - IN.uv_MainTex.y) * Atlas.y);
            float2 q = p;
            float raise = _FaceA.x;
            float frown = _FaceA.y;
            float smile = _FaceA.z;

            // Sourcils : ils montent, ou se froncent (le bout intérieur descend, l'extérieur monte).
            float browLeft = Blob(p, BrowLeft, float2(66.0, 20.0));
            float browRight = Blob(p, BrowRight, float2(66.0, 20.0));
            q.y += raise * 13.0 * (browLeft + browRight);
            q.y -= frown * 13.0 * ((p.x - BrowLeft.x) / 56.0 * browLeft - (p.x - BrowRight.x) / 56.0 * browRight);

            // Yeux plissés : l'œil se resserre autour de sa ligne médiane.
            float eyes = Blob(p, EyeLeft, float2(38.0, 15.0)) + Blob(p, EyeRight, float2(38.0, 15.0));
            q.y += (p.y - EyeLeft.y) * 1.7 * _FaceB.y * eyes;

            // Bouche : les coins montent et s'écartent (sourire), ou tombent (déception).
            float cornerLeft = Blob(p, CornerLeft, float2(36.0, 24.0));
            float cornerRight = Blob(p, CornerRight, float2(36.0, 24.0));
            q.y += smile * (smile > 0.0 ? 10.0 : 12.0) * (cornerLeft + cornerRight);
            q.x += max(smile, 0.0) * 10.0 * (cornerLeft - cornerRight);

            // Bouche ouverte : sous la lèvre du haut, la lèvre du bas et le menton descendent.
            float across;
            float lip = LipLine(p.x, smile, across);
            float gap = _FaceA.w * 34.0 * across;
            float jaw = saturate((ChinY - p.y) / max(ChinY - lip - gap, 1.0));
            q.y -= step(lip, p.y) * step(p.y, ChinY) * gap * jaw;

            fixed4 c = tex2D(_MainTex, ToUv(q)) * _Color;

            // Paupières : la peau du dessus et du dessous de l'œil vient le couvrir, avec la ligne des cils.
            float2 eye = p.x < MouthX ? EyeLeft : EyeRight;
            float lidMask = smoothstep(1.0, 0.55, length((p - eye) / float2(33.0, 13.0))) * _FaceB.x;
            float fromLine = p.y - eye.y - 1.5;
            float2 lid = float2(p.x, eye.y + (fromLine < 0.0 ? -17.0 : 15.0) + fromLine * 0.25);
            fixed3 lidColor = tex2D(_MainTex, ToUv(lid)).rgb * _Color.rgb;
            lidColor *= lerp(0.42, 1.0, smoothstep(0.5, 2.6, abs(fromLine)));
            c.rgb = lerp(c.rgb, lidColor, lidMask);
            // Les tissus blancs (polo, bandeau, chaussettes) prennent la couleur de l'équipe ;
            // la peau, les cheveux et le short gardent la leur.
            half lightest = max(c.r, max(c.g, c.b));
            half darkest = min(c.r, min(c.g, c.b));
            half white = saturate((darkest - 0.55) / 0.2) * saturate(1.0 - (lightest - darkest) / 0.16);
            // Les chaussures et le blanc des yeux restent blancs : la couleur des sommets le dit.
            white *= IN.color.r;
            c.rgb = lerp(c.rgb, c.rgb * _Team.rgb, white);

            // L'intérieur de la bouche : sombre, les dents du haut sous la lèvre, la langue en bas.
            float depth = p.y - lip;
            float inside = smoothstep(0.0, 1.5, depth) * smoothstep(0.0, 1.5, lip + gap - p.y) * saturate(gap - 0.5);
            fixed3 mouth = lerp(fixed3(0.2, 0.05, 0.06), fixed3(0.6, 0.23, 0.24), smoothstep(0.55, 1.0, depth / max(gap, 1.0)));
            float teeth = smoothstep(0.0, 1.0, depth) * (1.0 - smoothstep(0.0, 1.2, depth - min(8.0, gap * 0.4)));
            mouth = lerp(mouth, fixed3(0.96, 0.94, 0.9), teeth);
            c.rgb = lerp(c.rgb, mouth, inside);
            o.Albedo = c.rgb;
            half rim = 1.0 - saturate(dot(normalize(IN.viewDir), o.Normal));
            o.Emission = c.rgb * (_Rim * rim * rim * rim);
            o.Alpha = 1.0;
        }
        ENDCG
    }

    Fallback "Diffuse"
}
