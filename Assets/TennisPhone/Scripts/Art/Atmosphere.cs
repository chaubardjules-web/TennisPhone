using UnityEngine;
using UnityEngine.Rendering;

namespace TennisPhone
{
    /// <summary>
    /// Lumière, ciel de repli et brume d'une ambiance. Appliqué par SceneBuilder quand la scène
    /// est créée, puis au lancement selon l'ambiance choisie.
    /// </summary>
    public static class Atmosphere
    {
        public static void Apply(Ambiance ambiance, Camera view, Light sun)
        {
            bool day = ambiance == Ambiance.Jour;

            if (view != null)
            {
                // Le cadrage ne change pas : seuls le fond et la profondeur de vue sont réglés.
                view.clearFlags = CameraClearFlags.SolidColor;
                view.backgroundColor = day ? Palette.CielJourHorizon : Palette.CrepusculeHaut;
                view.farClipPlane = 180f;
            }

            if (sun != null)
            {
                // Le soleil vient du côté, en travers du court : les deux camps, qui se font face,
                // sont éclairés de la même façon, chacun dans sa vue.
                sun.type = LightType.Directional;
                // Le soir, la lumière vient des projecteurs : plus haute, blanche et froide.
                sun.transform.rotation = Quaternion.Euler(day ? 52f : 41f, day ? 82f : 64f, 0f);

                // Le gazon s'en sert pour l'ombre du filet.
                Shader.SetGlobalVector("_SunDir", -sun.transform.forward);
                sun.color = day ? Palette.SoleilJour : Palette.Projecteur;
                // Soleil et lumière d'ambiance s'additionnent : leur somme sur le sol reste proche
                // de 1, pour que les couleurs de la palette arrivent telles quelles à l'écran.
                sun.intensity = day ? 0.9f : 1f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.6f;
                sun.shadowBias = 0.05f;
                sun.shadowNormalBias = 0.4f;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = day ? Palette.AmbianceJourCiel : Palette.CrepusculeAmbianceCiel;
            RenderSettings.ambientEquatorColor = day ? Palette.AmbianceJourHorizon : Palette.CrepusculeAmbianceHorizon;
            RenderSettings.ambientGroundColor = day ? Palette.AmbianceJourSol : Palette.CrepusculeAmbianceSol;
            RenderSettings.reflectionIntensity = 0f;

            // La brume commence derrière le fond du court : elle ne touche ni le court ni les joueurs.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = day ? Palette.BrumeJour : Palette.CrepusculeBrume;
            RenderSettings.fogStartDistance = day ? 45f : 34f;
            RenderSettings.fogEndDistance = day ? 160f : 120f;
        }

        /// <summary>Portée des ombres, réglée au lancement pour tous les niveaux de qualité.</summary>
        public static void ApplyShadowQuality()
        {
            QualitySettings.shadowDistance = Palette.Evening ? 52f : 70f;
            QualitySettings.shadowCascades = 2;
        }
    }
}
