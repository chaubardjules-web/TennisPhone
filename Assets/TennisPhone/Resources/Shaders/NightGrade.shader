// Finition de l'image du soir : éclat autour des lumières vives, coins assombris, ombres
// bleutées et lumières dorées. Sur les plans rapprochés, profondeur de champ : ce qui est derrière
// le sujet devient flou (_FocusDistance > 0).
Shader "Hidden/TennisPhone/NightGrade"
{
    Properties
    {
        _MainTex ("Image", 2D) = "white" {}
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"
        #pragma target 3.0

        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        sampler2D _BloomTex;
        sampler2D _SoftTex;
        sampler2D_float _CameraDepthTexture;
        float _FocusDistance;
        float _FocusRange;
        float _Threshold;
        float _Bloom;
        float _Vignette;
        float2 _Direction;

        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        v2f vert(appdata_img v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = v.texcoord;
            return o;
        }

        // Image réduite, telle quelle : départ de l'image floue.
        fixed4 fragCopy(v2f i) : SV_Target
        {
            float2 d = _MainTex_TexelSize.xy;
            float3 c = tex2D(_MainTex, i.uv + d * float2(-1, -1)).rgb + tex2D(_MainTex, i.uv + d * float2(1, -1)).rgb
                + tex2D(_MainTex, i.uv + d * float2(-1, 1)).rgb + tex2D(_MainTex, i.uv + d * float2(1, 1)).rgb;
            return fixed4(c * 0.25, 1.0);
        }

        // Ne garde que ce qui dépasse le seuil : les lampes, les ampoules, le blanc en pleine lumière.
        fixed4 fragBright(v2f i) : SV_Target
        {
            float2 d = _MainTex_TexelSize.xy;
            float3 c = tex2D(_MainTex, i.uv + d * float2(-1, -1)).rgb + tex2D(_MainTex, i.uv + d * float2(1, -1)).rgb
                + tex2D(_MainTex, i.uv + d * float2(-1, 1)).rgb + tex2D(_MainTex, i.uv + d * float2(1, 1)).rgb;
            c *= 0.25;
            float level = max(c.r, max(c.g, c.b));
            float keep = saturate((level - _Threshold) / max(level, 1e-4));
            return fixed4(min(c * keep, 4.0), 1.0);
        }

        fixed4 fragBlur(v2f i) : SV_Target
        {
            float2 d = _MainTex_TexelSize.xy * _Direction;
            float3 c = tex2D(_MainTex, i.uv).rgb * 0.227027;
            c += (tex2D(_MainTex, i.uv + d * 1.3846).rgb + tex2D(_MainTex, i.uv - d * 1.3846).rgb) * 0.316216;
            c += (tex2D(_MainTex, i.uv + d * 3.2308).rgb + tex2D(_MainTex, i.uv - d * 3.2308).rgb) * 0.070270;
            return fixed4(c, 1.0);
        }

        float Luma(float3 c)
        {
            return dot(min(c, 1.0), float3(0.299, 0.587, 0.114));
        }

        // Lissage des bords en escalier : là où le contraste est fort, l'image est adoucie le long du bord.
        float3 Smoothed(float2 uv)
        {
            float2 px = _MainTex_TexelSize.xy;
            float3 middle = tex2D(_MainTex, uv).rgb;
            float nw = Luma(tex2D(_MainTex, uv + px * float2(-1, -1)).rgb);
            float ne = Luma(tex2D(_MainTex, uv + px * float2(1, -1)).rgb);
            float sw = Luma(tex2D(_MainTex, uv + px * float2(-1, 1)).rgb);
            float se = Luma(tex2D(_MainTex, uv + px * float2(1, 1)).rgb);
            float m = Luma(middle);
            float lowest = min(m, min(min(nw, ne), min(sw, se)));
            float highest = max(m, max(max(nw, ne), max(sw, se)));
            if (highest - lowest < max(0.04, highest * 0.12))
            {
                return middle;
            }

            float2 dir = float2(-((nw + ne) - (sw + se)), (nw + sw) - (ne + se));
            float reduce = max((nw + ne + sw + se) * 0.03125, 0.0078125);
            dir = clamp(dir / (min(abs(dir.x), abs(dir.y)) + reduce), -8.0, 8.0) * px;
            float3 a = 0.5 * (tex2D(_MainTex, uv + dir * (1.0 / 3.0 - 0.5)).rgb + tex2D(_MainTex, uv + dir * (2.0 / 3.0 - 0.5)).rgb);
            float3 b = a * 0.5 + 0.25 * (tex2D(_MainTex, uv - dir * 0.5).rgb + tex2D(_MainTex, uv + dir * 0.5).rgb);
            float lb = Luma(b);
            return (lb < lowest || lb > highest) ? a : b;
        }

        fixed4 fragFinal(v2f i) : SV_Target
        {
            float3 c = Smoothed(i.uv);
            if (_FocusDistance > 0.0)
            {
                // Plus un point est loin derrière le sujet, plus il prend l'image floue.
                float depth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv));
                float blur = saturate((depth - _FocusDistance - 1.2) / _FocusRange);
                c = lerp(c, tex2D(_SoftTex, i.uv).rgb, blur);
            }

            c += tex2D(_BloomTex, i.uv).rgb * _Bloom;

            // Ombres légèrement bleues, lumières légèrement dorées, un peu de contraste.
            float level = dot(c, float3(0.299, 0.587, 0.114));
            c *= lerp(float3(0.93, 0.97, 1.08), float3(1.03, 1.01, 0.96), saturate(level * 1.4));
            c = saturate(c);
            c = c * c * (3.0 - 2.0 * c) * 0.22 + c * 0.78;

            float2 q = i.uv - 0.5;
            c *= 1.0 - _Vignette * smoothstep(0.25, 0.95, dot(q, q) * 2.2);
            return fixed4(c, 1.0);
        }
        ENDCG

        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBright
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBlur
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragFinal
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragCopy
            ENDCG }
    }
}
