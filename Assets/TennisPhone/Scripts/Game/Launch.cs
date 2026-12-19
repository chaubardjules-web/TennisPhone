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

        /// <summary>Temps (s) laissé à chaque match avant son image.</summary>
        const float MatchSeconds = 9f;

        static string folder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ReadCommandLine()
        {
            folder = null;
            PhoneLink.Offline = false;
            if (Application.isEditor)
            {
                return;
            }

            string[] arguments = Environment.GetCommandLineArgs();
            for (int i = 0; i < arguments.Length - 1; i++)
            {
                if (arguments[i] == Option)
                {
                    folder = arguments[i + 1];
                }
            }

            if (folder == null)
            {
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

            yield return new WaitForSecondsRealtime(4f);
            yield return Capture("accueil");

            RallyController rally = FindFirstObjectByType<RallyController>();
            if (rally == null)
            {
                report.AppendLine("ERREUR : pas de match dans la scene.");
            }
            else
            {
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

        static IEnumerator Capture(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));
            yield return new WaitForSecondsRealtime(1f);
        }
    }
}
