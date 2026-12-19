// Personnage peint : la couleur vient d'une image dessinée, déjà ombrée. La lumière du stade
// l'enveloppe en douceur (pas de côté noir) et un liseré clair détache la silhouette du décor.
Shader "TennisPhone/Character"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Wrap ("Enveloppe de la lumiere", Range(0, 1)) = 0.65
        _Rim ("Lisere", Range(0, 1)) = 0.18
        _Team ("Couleur d'equipe (tissus blancs)", Color) = (1, 1, 1, 1)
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

        struct Input
        {
            float2 uv_MainTex;
            float3 viewDir;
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
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            // Les tissus blancs (polo, bandeau, chaussettes) prennent la couleur de l'équipe ;
            // la peau, les cheveux et le short gardent la leur.
            half lightest = max(c.r, max(c.g, c.b));
            half darkest = min(c.r, min(c.g, c.b));
            half white = saturate((darkest - 0.55) / 0.2) * saturate(1.0 - (lightest - darkest) / 0.16);
            // Les chaussures, en bas de l'image des couleurs, restent blanches.
            white *= smoothstep(0.082, 0.094, IN.uv_MainTex.y);
            c.rgb = lerp(c.rgb, c.rgb * _Team.rgb, white);
            o.Albedo = c.rgb;
            half rim = 1.0 - saturate(dot(normalize(IN.viewDir), o.Normal));
            o.Emission = c.rgb * (_Rim * rim * rim * rim);
            o.Alpha = 1.0;
        }
        ENDCG
    }

    Fallback "Diffuse"
}
