// Halos de lumière (ampoules, projecteurs) : des disques qui s'ajoutent à l'image et font
// toujours face à la caméra. Le sommet porte le centre, le second jeu de coordonnées l'écart du coin.
Shader "TennisPhone/Glow"
{
    Properties
    {
        _MainTex ("Halo", 2D) = "white" {}
        _Intensity ("Force", Float) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "DisableBatching" = "True" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        Blend One One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 corner : TEXCOORD1;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            sampler2D _MainTex;
            float _Intensity;

            v2f vert(appdata v)
            {
                v2f o;
                float4 view = mul(UNITY_MATRIX_MV, float4(v.vertex.xyz, 1.0));
                view.xy += v.corner;
                o.pos = mul(UNITY_MATRIX_P, view);
                o.uv = v.uv;
                o.color = v.color * _Intensity;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                return fixed4(c.rgb * i.color.rgb, 1.0);
            }
            ENDCG
        }
    }
}
