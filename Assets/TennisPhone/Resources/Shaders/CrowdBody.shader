// Le public en volume : chaque spectateur est un petit corps en relief (buste bombé, tête
// arrondie, deux bras) qui porte son image peinte (voir Court/CrowdBodies.cs). Il est animé ici,
// sommet par sommet, selon son tempérament : il se balance, se lève quand le stade s'exclame,
// saute et lève vraiment les bras à sa cadence, puis se rassoit.
//
// Sommets : position = pied du spectateur ; normale = dans son repère ; uv = image ;
// uv2 = place du sommet dans le repère du spectateur (x droite, y haut, z avant) ;
// uv3 = graine du rythme, seuil d'enthousiasme, direction du regard (x, z) ;
// uv4 = épaule (pour les bras) ; couleur : r = éclairement de la place, g = partie du corps
// (0 buste, 0,5 tête, 1 bras).
// Valeurs communes : _CrowdCheer, _CrowdBounce, _CrowdLight (voir TennisPhone/Crowd).
Shader "TennisPhone/CrowdBody"
{
    Properties
    {
        _MainTex ("Public : assis en bas, bras leves en haut", 2D) = "white" {}
        _Tint ("Teinte", Color) = (1,1,1,1)
        _Cutoff ("Seuil de decoupe", Range(0, 1)) = 0.4
        _Turn ("Part tournee vers la camera", Range(0, 1)) = 0.45
        _Saturation ("Vivacite des couleurs", Range(0, 1.5)) = 1
        _HeadDrop ("Tete plus basse dans l'image bras leves", Float) = 0.0088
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
                float3 offset : TEXCOORD1;
                float4 temper : TEXCOORD2;
                float3 pivot : TEXCOORD3;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed3 light : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            sampler2D _MainTex;
            fixed4 _Tint;
            fixed _Cutoff;
            fixed _Turn;
            fixed _Saturation;
            float _HeadDrop;
            float _CrowdCheer;
            float _CrowdBounce;
            float3 _CrowdLight;

            v2f vert(appdata v)
            {
                v2f o;
                float seed = v.temper.x;
                float eager = v.temper.y;
                float part = v.color.g;
                float isArm = step(0.75, part);
                float isHead = step(0.25, part) * (1.0 - isArm);
                float time = _Time.y;

                // Debout dès que l'exclamation du stade dépasse son seuil ; il alterne alors bras
                // levés et applaudissements, à sa cadence.
                float standing = smoothstep(eager, eager + 0.12, _CrowdCheer * 1.12);
                float cadence = 1.3 + 1.1 * frac(seed * 7.31);
                float beat = time * cadence + seed * 9.7;
                float up = step(0.5, standing) * step(0.32, frac(beat));
                float hop = abs(sin(beat * 3.14159265));
                float lift = _CrowdBounce * hop * (0.035 + 0.13 * standing) + 0.07 * standing;
                float sway = sin(time * (0.7 + 0.9 * frac(seed * 3.17)) + seed * 21.0);
                float lean = (0.012 + 0.05 * _CrowdBounce * (0.4 + standing)) * sway;

                // Bras : rabattu le long du corps au repos ; devant lui quand il applaudit ; dressé
                // quand il lève les bras, avec un petit battement.
                float3 local = v.offset;
                float raise = standing * lerp(0.5 + 0.06 * hop, 1.0 - 0.1 * hop, up);
                float fold = (1.0 - raise) * 3.05;
                float3 arm = local - v.pivot;
                float c = cos(fold);
                float s = sin(fold);
                float3 swung = v.pivot + float3(arm.x, arm.y * c - arm.z * s, arm.y * s + arm.z * c + 0.012 * s);
                local = lerp(local, swung, isArm);
                float3 normal = lerp(v.normal, float3(0.0, s * 0.6, c * 0.6 + 0.4), isArm);

                // Il se tourne en partie vers la caméra, sans tourner le dos à sa tribune.
                float3 foot = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                float3 toCamera = _WorldSpaceCameraPos - foot;
                toCamera.y = 0.0;
                toCamera = normalize(toCamera);
                float3 facing = normalize(float3(v.temper.z, 0.0, v.temper.w) + float3(0.0, 0.0, 1e-5));
                facing = normalize(lerp(facing, toCamera, _Turn));
                float3 right = normalize(cross(float3(0.0, 1.0, 0.0), facing));

                float stretch = 1.0 + 0.035 * _CrowdBounce * hop * standing;
                float3 world = foot
                    + right * (local.x + lean * local.y)
                    + float3(0.0, local.y * stretch + lift, 0.0)
                    + facing * local.z;
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1.0));

                // Bras le long du corps : caché par le buste, il n'est pas dessiné du tout.
                if (isArm * step(raise, 0.02) > 0.5)
                {
                    o.pos = float4(0.0, 0.0, -10.0, 1.0);
                }

                // Debout, le buste et la tête prennent l'image « bras levés » (moitié haute).
                float cheerUv = up * (1.0 - isArm);
                o.uv = v.uv + float2(0.0, cheerUv * (0.5 - _HeadDrop * isHead));

                // Lumière des projecteurs sur le relief ; le bas du corps est dans l'ombre du rang de devant.
                float3 worldNormal = normalize(right * normal.x + float3(0.0, normal.y, 0.0) + facing * normal.z);
                float3 lightDir = normalize(_CrowdLight + float3(0.0, 1e-4, 0.0));
                float lit = 0.6 + 0.5 * saturate(dot(worldNormal, lightDir)) + 0.12 * saturate(worldNormal.y);
                float ground = lerp(0.36, 1.0, smoothstep(0.0, 0.22, local.y));
                o.light = v.color.r * _Tint.rgb * lit * ground * 1.12;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                clip(c.a - _Cutoff);
                fixed grey = dot(c.rgb, fixed3(0.299, 0.587, 0.114));
                c.rgb = lerp(fixed3(grey, grey, grey), c.rgb, _Saturation) * i.light;
                UNITY_APPLY_FOG(i.fogCoord, c);
                c.a = 1.0;
                return c;
            }
            ENDCG
        }
    }
}
