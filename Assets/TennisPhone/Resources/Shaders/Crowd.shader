// Le public : une silhouette par spectateur, animée ici même, sommet par sommet.
// Chaque spectateur a son tempérament (troisième jeu de coordonnées) : il se balance sur sa place,
// se lève plus ou moins vite quand le stade s'exclame, saute et lève les bras à son rythme, puis se
// rassoit. Une seule image : les spectateurs assis en bas, les mêmes bras levés en haut, rangés
// dans la même grille ; la pose est choisie au sommet, un pixel ne lit donc l'image qu'une fois.
// Un ombrage en demi-cylindre lui donne du volume ; le bas du corps s'assombrit derrière le rang
// de devant.
//
// Valeurs communes à tout le stade (Shader.SetGlobal…) :
//   _CrowdCheer  : part du public debout, de 0 à 1 ;
//   _CrowdBounce : vigueur des sauts et des balancements, de 0 à 1 ;
//   _CrowdLight  : direction d'où vient la lumière des projecteurs.
Shader "TennisPhone/Crowd"
{
    Properties
    {
        _MainTex ("Public : assis en bas, bras leves en haut", 2D) = "white" {}
        _Tint ("Teinte", Color) = (1,1,1,1)
        _Cutoff ("Seuil de decoupe", Range(0, 1)) = 0.4
        _Turn ("Part tournee vers la camera", Range(0, 1)) = 0.7
        _Saturation ("Vivacite des couleurs", Range(0, 1.5)) = 1
        _SeatedPart ("Part de la case occupee par un spectateur assis", Range(0, 1)) = 0.79
        _CellHeight ("Hauteur d'une case dans une pose", Range(0, 1)) = 0.5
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

                // x : graine du rythme ; y : seuil d'enthousiasme ; z : hauteur ; w : demi-largeur.
                float4 temper : TEXCOORD2;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;

                // x : -1 à gauche, +1 à droite ; y : 0 aux pieds, 1 en haut ; z : debout (0 ou 1) ; w : lumière.
                float4 shape : TEXCOORD1;
                fixed4 color : COLOR;
                UNITY_FOG_COORDS(2)
            };

            sampler2D _MainTex;
            fixed4 _Tint;
            fixed _Cutoff;
            fixed _Turn;
            fixed _Saturation;
            fixed _SeatedPart;
            fixed _CellHeight;
            float _CrowdCheer;
            float _CrowdBounce;
            float3 _CrowdLight;

            v2f vert(appdata v)
            {
                v2f o;
                float seed = v.temper.x;
                float eager = v.temper.y;
                float height = max(v.temper.z, 1e-3);
                float halfWidth = max(v.temper.w, 1e-3);
                float time = _Time.y;

                // Debout dès que l'exclamation du stade dépasse son seuil ; il alterne alors bras
                // levés et applaudissements, à sa cadence.
                float standing = smoothstep(eager, eager + 0.12, _CrowdCheer * 1.12);
                float cadence = 1.3 + 1.1 * frac(seed * 7.31);
                float beat = time * cadence + seed * 9.7;
                float up = step(0.5, standing) * step(0.32, frac(beat));

                // Saut : un rebond par battement, plus haut pour ceux qui sont debout.
                float hop = abs(sin(beat * 3.14159265));
                float lift = _CrowdBounce * hop * (0.035 + 0.13 * standing) + 0.07 * standing;

                // Balancement : le haut du corps va de gauche à droite ; au repos, à peine.
                float sway = sin(time * (0.7 + 0.9 * frac(seed * 3.17)) + seed * 21.0);
                float lean = (0.012 + 0.05 * _CrowdBounce * (0.4 + standing)) * sway;

                float3 foot = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                float3 toCamera = _WorldSpaceCameraPos - foot;
                toCamera.y = 0.0;
                toCamera = normalize(toCamera);
                float3 facing = mul((float3x3)unity_ObjectToWorld, v.normal);
                facing.y = 0.0;
                facing = normalize(lerp(normalize(facing + float3(0.0, 0.0, 1e-5)), toCamera, _Turn));
                float3 right = normalize(cross(facing, float3(0.0, 1.0, 0.0)));

                // Assis, il n'occupe que le bas de sa case : la silhouette est raccourcie d'autant,
                // et lit la moitié basse de l'image ; bras levés, la moitié haute.
                float side = v.corner.x / halfWidth;
                float level = v.corner.y / height;
                float part = lerp(_SeatedPart, 1.0, up);
                float tall = v.corner.y * part;
                float stretch = 1.0 + 0.035 * _CrowdBounce * hop * standing;
                float3 world = foot
                    + right * (v.corner.x + lean * tall)
                    + float3(0.0, tall * stretch + lift, 0.0);
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1.0));
                float cellBottom = v.uv.y - level * _CellHeight;
                o.uv = float2(v.uv.x, (cellBottom + level * _CellHeight * part) * 0.5 + 0.5 * up);
                level *= part;

                // Volume : la silhouette est éclairée comme un demi-cylindre tourné vers la caméra.
                float3 lightDir = normalize(_CrowdLight + float3(0.0, 1e-4, 0.0));
                float across = dot(lightDir, right);
                float toward = saturate(dot(lightDir, facing));
                o.shape = float4(side, level, up, 0.0);
                o.shape.w = across;
                o.color = v.color * _Tint;
                o.color.a = 0.78 + 0.22 * toward;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                clip(c.a - _Cutoff);

                fixed grey = dot(c.rgb, fixed3(0.299, 0.587, 0.114));
                c.rgb = lerp(fixed3(grey, grey, grey), c.rgb, _Saturation);

                // Demi-cylindre : le flanc tourné vers les projecteurs est clair, l'autre dans l'ombre.
                float side = clamp(i.shape.x, -1.0, 1.0);
                float round = sqrt(saturate(1.0 - side * side * 0.85));
                float lit = saturate(0.62 + 0.34 * side * i.shape.w + 0.2 * round) * i.color.a;

                // Le bas du corps est dans l'ombre du rang de devant.
                float ground = lerp(0.3, 1.0, smoothstep(0.02, 0.5, i.shape.y));
                c.rgb *= i.color.rgb * lit * ground * 1.28;
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.a = 1.0;
                return c;
            }
            ENDCG
        }
    }
}
