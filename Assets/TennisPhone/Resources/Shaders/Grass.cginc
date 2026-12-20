// Ce que le sol du stade et ses brins d'herbe partagent : couleur du gazon (bandes de tonte,
// taches, usure près des lignes de fond, vagues de vent), tracé des lignes et ombre du filet.
// Valeurs communes posées par le code (Shader.SetGlobal…) :
//   _CourtDims : demi-largeur du court, demi-longueur, distance de la ligne de service au filet,
//                demi-largeur du simple ;
//   _NetDims   : demi-largeur du filet, hauteur au centre, hauteur aux poteaux ;
//   _SunDir    : direction d'où vient la lumière principale.
#ifndef TENNISPHONE_GRASS_INCLUDED
#define TENNISPHONE_GRASS_INCLUDED

fixed4 _ColorA;
fixed4 _ColorB;
float _StripeWidth;
sampler2D _Grain;
float _Fine;
float _Coarse;
float4 _CourtDims;
float4 _NetDims;
float3 _SunDir;

// Usure du gazon, de 0 à 1 : derrière chaque ligne de fond, là où les joueurs piétinent, un peu
// autour du « T » du service ; le bord en est mangé par les taches du grain.
float GrassWear(float2 p, fixed3 large)
{
    float halfLength = _CourtDims.y;
    float back = abs(p.y) - halfLength;
    float baseline = exp(-pow(p.x / 3.4, 2.0)) * exp(-pow((back - 0.25) / 1.25, 2.0));
    float service = exp(-pow(p.x / 1.6, 2.0)) * exp(-pow((abs(p.y) - _CourtDims.z) / 1.1, 2.0)) * 0.35;
    float wear = max(baseline, service);
    return saturate((wear - 0.22 + (large.g - 0.5) * 0.55) * 1.6);
}

// Vagues de vent qui courent sur le gazon : de -1 à +1.
float GrassWind(float2 p)
{
    float t = _Time.y;
    return sin(dot(p, float2(0.42, 0.21)) + t * 0.9) * 0.6 + sin(dot(p, float2(-0.23, 0.61)) * 1.7 + t * 1.5) * 0.4;
}

// Couleur du gazon en ce point du sol, sans le vent : bandes de tonte, plages de teintes, usure.
// Calculée une seule fois, dans la carte du gazon (shader « Hidden/TennisPhone/GrassBake »).
fixed3 GrassPaint(float2 p, out float wear)
{
    fixed3 large = tex2D(_Grain, p * _Coarse).rgb;
    fixed3 patch = tex2D(_Grain, p * _Coarse * 0.31 + 0.37).rgb;
    float band = abs(frac(p.x / (2.0 * _StripeWidth)) * 2.0 - 1.0);
    // Bord de bande adouci : la tondeuse ne trace pas au cordeau.
    band = smoothstep(0.44, 0.56, band + (large.r - 0.5) * 0.05);
    fixed3 c = lerp(_ColorA.rgb, _ColorB.rgb, band);

    // Un gazon n'est jamais d'une seule teinte : plages plus jaunes, plages plus sombres.
    fixed3 fine = tex2D(_Grain, p * _Fine).rgb;
    c *= 0.78 + 0.2 * fine.r + 0.1 * fine.g + 0.2 * large.b + 0.16 * (patch.r - 0.5);
    c = lerp(c, c * fixed3(1.12, 1.04, 0.72), saturate((patch.g - 0.45) * 2.2) * 0.55);

    // Usure : l'herbe couchée et sèche tire sur la paille.
    wear = GrassWear(p, large);
    c = lerp(c, fixed3(0.56, 0.5, 0.27) * (0.8 + 0.4 * fine.r), wear * 0.8);
    return c;
}

// Carte du gazon : couleur (rgb) et usure (a) de tout le sol du stade.
// _GrassMapRect : x et z du coin du sol couvert, puis sa largeur et sa longueur.
sampler2D _GrassMap;
float4 _GrassMapRect;

// Couleur du gazon en ce point du sol ; « wear » reçoit son usure. Le vent couche l'herbe par
// vagues : elle renvoie alors un peu plus de lumière.
fixed3 GrassColor(float2 p, out float wear)
{
    fixed4 paint = tex2D(_GrassMap, (p - _GrassMapRect.xy) / _GrassMapRect.zw);
    wear = paint.a;
    return paint.rgb * (1.0 + 0.055 * GrassWind(p) * (1.0 - wear));
}

// Part d'une bande de demi-largeur « halfSize » couverte à la distance « d » de son axe, lissée sur « aa ».
float Stripe(float d, float halfSize, float aa)
{
    return saturate((halfSize - d) / aa + 0.5);
}

// De 0 à 1 : à quel point ce point du sol est sur une ligne du court. Les bords sont lissés à
// l'échelle du pixel, pour qu'une ligne lointaine reste un trait continu.
float CourtLine(float2 p)
{
    float halfWidth = _CourtDims.x;
    float halfLength = _CourtDims.y;
    float service = _CourtDims.z;
    float singles = _CourtDims.w;
    float ax = abs(p.x);
    float az = abs(p.y);
    float aaX = max(fwidth(p.x), 0.002);
    float aaZ = max(fwidth(p.y), 0.002);
    float inLength = Stripe(az, halfLength, aaZ);
    float inWidth = Stripe(ax, halfWidth, aaX);
    float inSingles = Stripe(ax, singles, aaX);
    float baseline = Stripe(abs(az - (halfLength - 0.05)), 0.05, aaZ) * inWidth;
    float side = Stripe(abs(ax - (singles - 0.025)), 0.025, aaX) * inLength;
    float alley = step(0.2, halfWidth - singles) * Stripe(abs(ax - (halfWidth - 0.025)), 0.025, aaX) * inLength;
    float serviceLine = Stripe(abs(az - service), 0.025, aaZ) * inSingles;
    float centre = Stripe(ax, 0.025, aaX) * Stripe(az, service, aaZ);
    float mark = Stripe(ax, 0.025, aaX) * Stripe(abs(az - (halfLength - 0.15)), 0.15, aaZ);
    return saturate(max(max(max(baseline, side), max(alley, serviceLine)), max(centre, mark)));
}

// Ombre du filet sur le sol : 1 en pleine lumière. La bande blanche fait une ombre franche, la
// maille une ombre légère.
float NetShadow(float3 world)
{
    float3 sun = normalize(_SunDir + float3(0.0, 1e-4, 0.0));
    float t = -world.z / (abs(sun.z) < 1e-4 ? 1e-4 : sun.z);
    float3 hit = world + sun * t;
    float ratio = saturate(abs(hit.x) / max(_NetDims.x, 0.01));
    float top = lerp(_NetDims.y, _NetDims.z, ratio);
    float within = step(0.0, t) * smoothstep(_NetDims.x + 0.06, _NetDims.x - 0.02, abs(hit.x));
    float soft = 0.012 + 0.02 * t;
    float mesh = smoothstep(top + soft, top - soft, hit.y) * step(0.0, hit.y);
    float band = mesh * smoothstep(top - 0.09 - soft, top - 0.09 + soft, hit.y);
    return 1.0 - within * (0.2 * mesh + 0.42 * band);
}

#endif
