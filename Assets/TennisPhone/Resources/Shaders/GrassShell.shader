// Les brins d'herbe : des couches fines empilées au-dessus du sol, découpées en dalles. Chaque
// couche ne garde que les brins assez hauts pour l'atteindre (image « Brins » : une hauteur par
// brin), ce qui donne une herbe en relief, dont le haut ondule avec le vent. Les brins sont plus
// courts là où le gazon est usé et peints en blanc sur les lignes du court. Seules les dalles
// proches de la caméra sont dessinées : les autres sont réduites à un point.
// Coordonnées : uv.x = hauteur de la couche, de 0 (sol) à 1 (pointes) ; uv2 = centre de la dalle.
Shader "TennisPhone/GrassShell"
{
    Properties
    {
        _Blades ("Brins", 2D) = "gray" {}
        _BladeScale ("Repetitions des brins par metre", Float) = 1.1
        _Range ("Portee des brins (m)", Float) = 24
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" }
        Cull Back

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "Grass.cginc"

            sampler2D _Blades;
            float _BladeScale;
            float _Range;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 texcoord : TEXCOORD0;
                float2 texcoord1 : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 layer : TEXCOORD1;
                fixed3 ambient : TEXCOORD2;
                SHADOW_COORDS(3)
                UNITY_FOG_COORDS(4)
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 centre = float3(v.texcoord1.x, world.y, v.texcoord1.y);
                float away = distance(_WorldSpaceCameraPos, centre);

                // Trop loin : la dalle entière se réduit à un point, elle ne coûte plus rien.
                float4 local = away > _Range + 4.0 ? float4(0.0, -10.0, 0.0, 1.0) : v.vertex;
                o.pos = UnityObjectToClipPos(local);
                o.world = world;
                o.layer = float2(v.texcoord.x, saturate((_Range - away) / 6.0));

                // Même lumière que le sol : ambiance, appoints par sommet ; le soleil vient au pixel, avec son ombre.
                fixed3 ambient = ShadeSH9(half4(0.0, 1.0, 0.0, 1.0));
                #ifdef VERTEXLIGHT_ON
                ambient += Shade4PointLights(unity_4LightPosX0, unity_4LightPosY0, unity_4LightPosZ0,
                    unity_LightColor[0].rgb, unity_LightColor[1].rgb, unity_LightColor[2].rgb, unity_LightColor[3].rgb,
                    unity_4LightAtten0, world, float3(0.0, 1.0, 0.0));
                #endif
                o.ambient = ambient;
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.world.xz;
                float h = i.layer.x;

                // Le vent pousse le haut des brins, pas leur pied.
                float2 sway = float2(0.012, 0.007) * GrassWind(p * 2.3) * h * h;
                fixed4 blade = tex2D(_Blades, (p + sway) * _BladeScale);

                float wear;
                fixed3 c = GrassColor(p, wear);

                // Hauteur du brin : herbe rase là où elle est usée ; sur une ligne, peinte et roulée.
                float chalk = CourtLine(p);
                float tall = blade.r * (1.0 - 0.82 * wear) * (1.0 - 0.22 * chalk) * i.layer.y;
                clip(tall - h);

                // Pied du brin dans l'ombre, pointe claire et un peu plus jaune.
                c *= lerp(0.7, 1.16, h) * (0.9 + 0.22 * blade.g);
                c = lerp(c, c * fixed3(1.1, 1.05, 0.8), h * 0.35);
                c = lerp(c, fixed3(0.95, 0.95, 0.9) * lerp(0.74, 1.06, h) * (0.93 + 0.1 * blade.g), chalk);
                c *= NetShadow(i.world);

                fixed3 light = i.ambient + _LightColor0.rgb * saturate(_WorldSpaceLightPos0.y) * SHADOW_ATTENUATION(i);
                fixed4 result = fixed4(c * light, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, result);
                return result;
            }
            ENDCG
        }
    }

    Fallback Off
}
