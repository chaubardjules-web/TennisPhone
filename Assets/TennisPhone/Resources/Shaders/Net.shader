// Le filet : une maille carrée dessinée par le calcul, nette de près, fondue en un voile sombre de
// loin (aucun scintillement), avec sa bande blanche en haut, ses lisières et sa sangle centrale.
// Il vit : il ondule un peu dans le vent et encaisse la balle qui le touche (onde qui s'éteint).
// Coordonnées : uv = position le long du filet et hauteur, en mètres ; uv2.x = hauteur du haut du
// filet à cet endroit, uv2.y = demi-largeur du filet.
// _NetHit (commun) : x, y du dernier impact, instant (temps du niveau), force.
Shader "TennisPhone/Net"
{
    Properties
    {
        _Thread ("Fil", Color) = (0.05, 0.06, 0.07, 1)
        _Tape ("Bande", Color) = (0.94, 0.94, 0.92, 1)
        _Cell ("Cote d'une maille (m)", Float) = 0.045
    }

    SubShader
    {
        Tags { "Queue" = "Transparent-20" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 shape : TEXCOORD1;
                float bulge : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            fixed4 _Thread;
            fixed4 _Tape;
            float _Cell;
            float4 _NetHit;

            v2f vert(appdata v)
            {
                v2f o;
                float top = max(v.uv2.x, 0.01);
                float level = saturate(v.uv.y / top);
                float across = saturate(1.0 - pow(v.uv.x / max(v.uv2.y, 0.01), 2.0));

                // Tenu en haut par le câble et aux bouts par les poteaux : le ventre bouge le plus.
                float slack = (1.0 - level * level) * across;
                float t = _Time.y;
                float sway = (sin(t * 1.3 + v.uv.x * 0.9) * 0.6 + sin(t * 2.1 - v.uv.x * 1.7) * 0.4) * 0.014;

                // La balle : une onde part de l'impact et s'éteint en une seconde.
                float age = max(t - _NetHit.z, 0.0);
                float away = distance(v.uv, _NetHit.xy);
                float hit = _NetHit.w * exp(-age * 3.2) * exp(-away * 1.1) * sin(age * 24.0 - away * 8.0) * 0.085;
                float push = (sway + hit) * slack;

                float4 local = v.vertex;
                local.z += push;
                o.pos = UnityObjectToClipPos(local);
                o.uv = v.uv;
                o.shape = float2(top, v.uv2.y);
                o.bulge = push;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float top = i.shape.x;
                float halfWidth = i.shape.y;

                // Maille : fils de 4 mm tous les 4,5 cm, aux bords adoucis sur un pixel.
                float2 cell = i.uv / _Cell;
                float2 grid = abs(frac(cell) - 0.5);
                float2 width = fwidth(cell);
                float2 lines = smoothstep(0.5 - 0.085 - width, 0.5 - 0.085 + width, grid);
                float cover = max(lines.x, lines.y);

                // De loin, les fils sont plus fins qu'un pixel : on garde leur couverture moyenne.
                float far = saturate((max(width.x, width.y) - 0.3) / 0.45);
                cover = lerp(cover, 0.31, far);

                fixed3 color = _Thread.rgb * (1.0 + 2.0 * saturate(i.bulge * 30.0));
                float alpha = cover * 0.93;

                // Bande du haut, lisières des côtés et du bas, sangle centrale : toile blanche.
                float fromTop = top - i.uv.y;
                float soft = fwidth(i.uv.y) * 1.2;
                float band = smoothstep(0.08 + soft, 0.08 - soft, fromTop);
                float softX = fwidth(i.uv.x) * 1.2;
                float edge = smoothstep(0.045 + softX, 0.045 - softX, halfWidth - abs(i.uv.x));
                float foot = smoothstep(0.03 + soft, 0.03 - soft, i.uv.y);
                float strap = smoothstep(0.027 + softX, 0.027 - softX, abs(i.uv.x));
                float tape = saturate(band + edge + foot + strap);

                // La bande est une toile pliée sur le câble : bombée, avec ses coutures.
                float round = 0.84 + 0.16 * sin(saturate(fromTop / 0.08) * 3.14159);
                float seam = 1.0 - 0.1 * band * (smoothstep(0.012, 0.004, abs(fromTop - 0.012)) + smoothstep(0.012, 0.004, abs(fromTop - 0.068)));
                fixed3 white = _Tape.rgb * lerp(0.9, round * seam, band);
                color = lerp(color, white, tape);
                alpha = lerp(alpha, 1.0, tape);

                fixed4 c = fixed4(color, alpha);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
