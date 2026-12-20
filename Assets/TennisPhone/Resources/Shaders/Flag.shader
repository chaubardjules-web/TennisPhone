// Drapeau : un rectangle de tissu tenu par sa hampe (bord gauche, uv.x = 0), qui ondule dans le
// vent. Éclairé simplement, des deux côtés ; les plis se voient à leur ombre.
Shader "TennisPhone/Flag"
{
    Properties
    {
        _Color ("Couleur", Color) = (1,1,1,1)
        _Stripe ("Couleur de la bande", Color) = (1,1,1,1)
        _Phase ("Decalage", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fold : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            fixed4 _Color;
            fixed4 _Stripe;
            float _Phase;

            v2f vert(appdata_base v)
            {
                v2f o;
                float along = v.texcoord.x;
                float t = _Time.y * 4.2 + _Phase;
                float wave = sin(along * 7.0 - t) * 0.6 + sin(along * 13.0 - t * 1.7 + v.texcoord.y * 3.0) * 0.4;
                float slope = cos(along * 7.0 - t) * 0.6 + cos(along * 13.0 - t * 1.7 + v.texcoord.y * 3.0) * 0.4;
                float4 local = v.vertex;
                local.z += wave * 0.11 * along;
                local.y -= along * along * 0.07 + abs(wave) * 0.02 * along;
                o.pos = UnityObjectToClipPos(local);
                o.uv = v.texcoord.xy;
                o.fold = slope * along;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 c = lerp(_Color.rgb, _Stripe.rgb, step(0.36, i.uv.y) * step(i.uv.y, 0.64));
                c *= 0.78 + 0.26 * i.fold;
                fixed4 result = fixed4(c, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, result);
                return result;
            }
            ENDCG
        }
    }
}
