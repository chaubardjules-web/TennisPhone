// Matière mate dont la couleur vient des sommets : tout le public d'une tribune tient dans
// quelques maillages, chacun dessiné en une fois.
Shader "TennisPhone/VertexColor"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Lambert

        struct Input
        {
            float4 color : COLOR;
        };

        fixed4 _Color;

        void surf(Input IN, inout SurfaceOutput o)
        {
            o.Albedo = IN.color.rgb * _Color.rgb;
        }
        ENDCG
    }

    Fallback "Diffuse"
}
