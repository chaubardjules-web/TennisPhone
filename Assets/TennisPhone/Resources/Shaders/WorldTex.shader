// Matière mate dont le dessin (bois, toile) est posé dans le repère du monde : les caisses du
// décor, toutes de tailles différentes, gardent des planches de la même largeur.
Shader "TennisPhone/WorldTex"
{
    Properties
    {
        _Color ("Couleur", Color) = (1,1,1,1)
        _MainTex ("Dessin", 2D) = "white" {}
        _Scale ("Repetitions par metre", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Lambert
        #pragma target 3.0

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
        };

        fixed4 _Color;
        sampler2D _MainTex;
        float _Scale;

        void surf(Input IN, inout SurfaceOutput o)
        {
            float3 n = abs(IN.worldNormal);
            float3 p = IN.worldPos * _Scale;
            float2 uv = n.y > n.x && n.y > n.z ? p.xz : (n.x > n.z ? p.zy : p.xy);
            o.Albedo = tex2D(_MainTex, uv).rgb * _Color.rgb;
        }
        ENDCG
    }

    Fallback "Diffuse"
}
