using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Essai automatique du jeu construit. Lancé avec « -essai &lt;dossier&gt; », le jeu joue seul
    /// l'accueil puis un match dans chaque mode, enregistre une image de chacun dans ce dossier,
    /// puis se ferme. Les téléphones restent coupés pendant l'essai. Sans cette option, rien ne change.
    /// </summary>
    public sealed class Launch : MonoBehaviour
    {
        const string Option = "-essai";

        /// <summary>
        /// Option de secours : le public en silhouettes plates, plus léger que le public en volume
        /// (environ un quart d'images par seconde en plus sur la puce intégrée du PC).
        /// </summary>
        public const string LightCrowdOption = "-public-leger";

        /// <summary>Option : le jeu ne touche pas au Wi-Fi du PC (ni allumage, ni code QR du Wi-Fi).</summary>
        public const string NoAccessPointOption = "-sans-wifi";

        /// <summary>Temps (s) laissé à chaque match avant son image.</summary>
        const float MatchSeconds = 9f;

        static string folder;

        /// <summary>Hauteur d'image la plus grande calculée par le jeu, en points.</summary>
        const int MaxHeight = 1080;

        static float nativeAspect = 16f / 9f;

        /// <summary>Règle la hauteur de l'image calculée ; elle est agrandie à la taille de l'écran.</summary>
        public static void SetHeight(int height)
        {
            Screen.SetResolution(Mathf.RoundToInt(height * nativeAspect / 2f) * 2, height, FullScreenMode.FullScreenWindow);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ReadCommandLine()
        {
            folder = null;
            PhoneLink.Offline = false;
            if (Application.isEditor)
            {
                return;
            }

            // Jamais plus que du 1080p : sur une télé 4K, l'image est calculée en 1080p puis agrandie.
            // La carte graphique du PC (une puce intégrée) ne tient pas 60 images par seconde au-delà.
            Resolution native = Screen.currentResolution;
            nativeAspect = native.height > 0 ? native.width / (float)native.height : 16f / 9f;
            if (native.height > MaxHeight)
            {
                SetHeight(MaxHeight);
            }

            string[] arguments = Environment.GetCommandLineArgs();
            if (Array.IndexOf(arguments, LightCrowdOption) >= 0)
            {
                DecorBuilder.CrowdInVolume = false;
            }

            AccessPoint.Disabled = Array.IndexOf(arguments, NoAccessPointOption) >= 0;

            for (int i = 0; i < arguments.Length - 1; i++)
            {
                if (arguments[i] == Option)
                {
                    folder = arguments[i + 1];
                }
            }

            if (folder == null)
            {
                // Partie normale : un garde-fou veille sur la fluidité.
                var guard = new GameObject("Garde-fou de fluidité");
                DontDestroyOnLoad(guard);
                guard.AddComponent<FrameGuard>();
                return;
            }

            PhoneLink.Offline = true;
            var host = new GameObject("Essai automatique");
            DontDestroyOnLoad(host);
            host.AddComponent<Launch>();
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            var report = new System.Text.StringBuilder();
            report.AppendLine("Ecran : " + Screen.width + " x " + Screen.height);
            report.AppendLine("Public : " + (DecorBuilder.CrowdInVolume ? "en volume" : "silhouettes plates"));

            // L'essai mesure ce que le PC peut donner : la limite de l'écran (60 images par seconde)
            // est levée, pour connaître la marge.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            report.AppendLine("Rythme mesure sans la limite de l'ecran (marge au-dessus de 60).");

            yield return new WaitForSecondsRealtime(4f);
            yield return Capture("accueil");
            SaveGrassMap();

            RallyController rally = FindAnyObjectByType<RallyController>();
            if (rally == null)
            {
                report.AppendLine("ERREUR : pas de match dans la scene.");
            }
            else
            {
                // Le survol d'ouverture : deux images (vue d'en haut, puis passage au-dessus du public).
                rally.SelectMode(MatchMode.Solo);
                rally.Demo = true;
                rally.StartMatch();
                yield return new WaitForSecondsRealtime(2.5f);
                yield return Capture("ouverture_haut");
                yield return new WaitForSecondsRealtime(3.6f);
                yield return Capture("ouverture_public");

                // Les matchs sont mesurés sans le survol : c'est le jeu qui doit tenir le rythme.
                RallyController.IntroEnabled = false;
                foreach (MatchMode mode in new[] { MatchMode.Solo, MatchMode.Duel, MatchMode.Doubles })
                {
                    rally.BackToMenu();
                    rally.SelectMode(mode);
                    rally.Demo = true;
                    rally.StartMatch();

                    int frames = Time.frameCount;
                    float start = Time.realtimeSinceStartup;
                    yield return new WaitForSecondsRealtime(MatchSeconds);
                    float rate = (Time.frameCount - frames) / Mathf.Max(0.01f, Time.realtimeSinceStartup - start);
                    report.AppendLine(mode + " : " + rally.ViewCount + " vue(s), "
                        + rate.ToString("F0", CultureInfo.InvariantCulture) + " images par seconde");
                    yield return Capture(mode.ToString().ToLowerInvariant());
                }
            }

            File.WriteAllText(Path.Combine(folder, "essai.txt"), report.ToString());
            Application.Quit();
        }

        /// <summary>
        /// Image de contrôle de la carte du gazon (« carte_gazon.png ») : elle doit être verte sur
        /// toute sa hauteur. Une carte à moitié noire donne un court à moitié noir.
        /// </summary>
        static void SaveGrassMap()
        {
            RenderTexture map = Palette.GrassMap;
            if (map == null)
            {
                return;
            }

            RenderTexture small = RenderTexture.GetTemporary(256, 512, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(map, small);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = small;
            var image = new Texture2D(256, 512, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0f, 0f, 256f, 512f), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(small);
            File.WriteAllBytes(Path.Combine(folder, "carte_gazon.png"), image.EncodeToPNG());
            Destroy(image);
        }

        static IEnumerator Capture(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return new WaitForSecondsRealtime(1f);
        }
    }

    /// <summary>
    /// Garde-fou de fluidité du jeu construit : si le PC n'arrive pas à tenir le rythme pendant
    /// plusieurs secondes (autre programme gourmand, mode économie d'énergie), l'image est calculée
    /// un cran plus petit (900 puis 720 points de haut) et agrandie. Mieux vaut une image un peu
    /// moins fine qu'un jeu qui saccade.
    /// </summary>
    public sealed class FrameGuard : MonoBehaviour
    {
        /// <summary>En dessous de ce rythme, le jeu est jugé trop lent.</summary>
        const float SlowRate = 51f;

        /// <summary>Durée de lenteur continue avant de réduire l'image.</summary>
        const float Patience = 5f;

        static readonly int[] Heights = { 900, 720 };

        float smoothed = 60f;
        float slowFor;
        int step;

        /// <summary>Hauteur d'image en cours après réduction ; 0 : aucune réduction.</summary>
        public static int ReducedTo { get; private set; }

        void Update()
        {
            // Le lancement (chargement, premières images) ne compte pas.
            if (Time.realtimeSinceStartup < 12f || step >= Heights.Length || Screen.height <= Heights[Heights.Length - 1])
            {
                return;
            }

            float delta = Time.unscaledDeltaTime;
            if (delta <= 0f || delta > 0.5f)
            {
                return;
            }

            smoothed = Mathf.Lerp(smoothed, 1f / delta, 0.05f);
            slowFor = smoothed < SlowRate ? slowFor + delta : Mathf.Max(0f, slowFor - delta * 2f);
            if (slowFor < Patience)
            {
                return;
            }

            while (step < Heights.Length && Heights[step] >= Screen.height)
            {
                step++;
            }

            if (step < Heights.Length)
            {
                ReducedTo = Heights[step];
                Launch.SetHeight(Heights[step]);
                step++;
                slowFor = 0f;
                smoothed = 60f;
            }
        }
    }
}
