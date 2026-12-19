// Gazon : bandes de tonte dans le sens du court et grain d'herbe, calculés dans le repère du
// monde. Une seule matière couvre le court et ses abords : les bandes se suivent partout.
Shader "TennisPhone/Ground"
{
    Properties
    {
        _ColorA ("Bande claire", Color) = (0.42, 0.66, 0.24, 1)
        _ColorB ("Bande sombre", Color) = (0.30, 0.54, 0.18, 1)
        _StripeWidth ("Largeur d'une bande (m)", Float) = 1.37
        _Grain ("Grain", 2D) = "gray" {}
        _Fine ("Echelle du grain fin", Float) = 0.9
        _Coarse ("Echelle des taches", Float) = 0.07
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
        };

        fixed4 _ColorA;
        fixed4 _ColorB;
        float _StripeWidth;
        sampler2D _Grain;
        float _Fine;
        float _Coarse;

        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 p = IN.worldPos.xz;
            float band = abs(frac(p.x / (2.0 * _StripeWidth)) * 2.0 - 1.0);
            // Bord de bande adouci : la tondeuse ne trace pas au cordeau.
            fixed3 large = tex2D(_Grain, p * _Coarse).rgb;
            band = smoothstep(0.455, 0.545, band + (large.r - 0.5) * 0.03);
            fixed3 c = lerp(_ColorA.rgb, _ColorB.rgb, band);
            fixed3 fine = tex2D(_Grain, p * _Fine).rgb;
            c *= 0.80 + 0.22 * fine.r + 0.12 * fine.g + 0.16 * large.b;
            o.Albedo = c;
        }
        ENDCG
    }

    Fallback "Diffuse"
}
