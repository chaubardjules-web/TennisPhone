// Silhouettes découpées (public, rambardes, arbres) : une image, des bords nets, aucune ombre.
// Chaque sommet porte le pied de sa silhouette ; le second jeu de coordonnées donne l'écart du
// coin. La silhouette pivote sur son pied pour se présenter à la caméra de chaque vue, sans
// tourner tout à fait le dos à sa tribune (la normale dit vers où elle regarde).
Shader "TennisPhone/Sprite"
{
    Properties
    {
        _MainTex ("Image", 2D) = "white" {}
        _Tint ("Teinte", Color) = (1,1,1,1)
        _Cutoff ("Seuil de decoupe", Range(0, 1)) = 0.4
        _Turn ("Part tournee vers la camera", Range(0, 1)) = 0.7
        _Saturation ("Vivacite des couleurs", Range(0, 1.5)) = 1
        _Wind ("Balancement dans le vent (m par metre de hauteur)", Range(0, 0.1)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "DisableBatching" = "True" }
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 corner : TEXCOORD1;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_FOG_COORDS(1)
            };

            sampler2D _MainTex;
            fixed4 _Tint;
            fixed _Cutoff;
            fixed _Turn;
            fixed _Saturation;
            float _Wind;

            v2f vert(appdata v)
            {
                v2f o;
                float3 foot = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                float3 toCamera = _WorldSpaceCameraPos - foot;
                toCamera.y = 0.0;
                toCamera = normalize(toCamera);
                float3 facing = mul((float3x3)unity_ObjectToWorld, v.normal);
                facing.y = 0.0;
                facing = normalize(lerp(normalize(facing + float3(0.0, 0.0, 1e-5)), toCamera, _Turn));
                float3 right = normalize(cross(facing, float3(0.0, 1.0, 0.0)));
                // Le vent : le haut de la silhouette (un arbre) se balance, son pied ne bouge pas.
                float gust = sin(_Time.y * 0.7 + foot.x * 0.21 + foot.z * 0.17) * 0.65 + sin(_Time.y * 1.9 + foot.x * 0.53) * 0.35;
                float3 world = foot + right * (v.corner.x + gust * _Wind * v.corner.y) + float3(0.0, v.corner.y, 0.0);
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1.0));
                o.uv = v.uv;
                o.color = v.color * _Tint;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                clip(c.a - _Cutoff);
                fixed grey = dot(c.rgb, fixed3(0.299, 0.587, 0.114));
                c.rgb = lerp(fixed3(grey, grey, grey), c.rgb, _Saturation) * i.color.rgb;
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.a = 1.0;
                return c;
            }
            ENDCG
        }
    }
}
