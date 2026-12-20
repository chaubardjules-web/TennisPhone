using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TennisPhone.EditorTools
{
    /// <summary>
    /// Construit le jeu pour Windows, à brancher sur une télé : menu
    /// « TennisPhone > Construire le jeu pour la tele ». Le résultat est dans Build/DigitalOpen.
    /// </summary>
    public static class BuildTool
    {
        const string CourtScene = "Assets/TennisPhone/Scenes/Court.unity";

        public static string BuildFolder => Path.Combine(Directory.GetCurrentDirectory(), "Build", "DigitalOpen");

        public static string ExecutablePath => Path.Combine(BuildFolder, "DigitalOpen.exe");

        /// <summary>Fichier où la construction écrit son résultat (réussite ou erreurs).</summary>
        public static string ResultPath => Path.Combine(Directory.GetCurrentDirectory(), "Build", "resultat.txt");

        [MenuItem("TennisPhone/Construire le jeu pour la tele")]
        public static void BuildForTv()
        {
            KeepRuntimeFog();

            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
            PlayerSettings.productName = "Digital Open";
            PlayerSettings.SplashScreen.showUnityLogo = false;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { CourtScene },
                locationPathName = ExecutablePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };

            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
            File.Delete(ResultPath);
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            var text = new System.Text.StringBuilder();
            text.AppendLine(summary.result + " : " + summary.totalErrors + " erreur(s), "
                + summary.totalWarnings + " avertissement(s), "
                + (summary.totalSize / (1024f * 1024f)).ToString("F0") + " Mo, "
                + summary.totalTime.TotalSeconds.ToString("F0") + " s");
            foreach (BuildStep step in report.steps)
            {
                foreach (BuildStepMessage message in step.messages)
                {
                    if (message.type == LogType.Error || message.type == LogType.Exception)
                    {
                        text.AppendLine(message.content);
                    }
                }
            }

            if (summary.result == BuildResult.Succeeded)
            {
                text.AppendLine(CopyCertificates());

                // Lancement de secours, à côté du jeu : le même jeu, public en silhouettes plates.
                File.WriteAllText(
                    Path.Combine(BuildFolder, "DigitalOpen - public leger.bat"),
                    "@echo off\r\nstart \"\" \"%~dp0DigitalOpen.exe\" " + Launch.LightCrowdOption + "\r\n");
            }

            File.WriteAllText(ResultPath, text.ToString());
            Debug.Log("[TennisPhone] Construction : " + text);
        }

        /// <summary>
        /// La brume est allumée par le code au lancement : sans ce réglage, la construction la croit
        /// inutilisée et retire ses variantes des shaders.
        /// </summary>
        static void KeepRuntimeFog()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0)
            {
                return;
            }

            var settings = new SerializedObject(assets[0]);
            settings.FindProperty("m_FogStripping").intValue = 1;
            settings.FindProperty("m_FogKeepLinear").boolValue = true;
            settings.FindProperty("m_FogKeepExp").boolValue = false;
            settings.FindProperty("m_FogKeepExp2").boolValue = false;
            settings.ApplyModifiedProperties();
        }

        /// <summary>
        /// Copie les certificats à côté de l'exécutable : l'autorité déjà installée sur les téléphones
        /// reste valable. Ce dossier contient des clés privées : il ne quitte pas ce PC.
        /// </summary>
        static string CopyCertificates()
        {
            string source = Path.Combine(Directory.GetCurrentDirectory(), "Certs");
            if (!Directory.Exists(source))
            {
                return "Certificats : aucun dossier Certs, le jeu en créera de nouveaux.";
            }

            string target = Path.Combine(BuildFolder, "Certs");
            Directory.CreateDirectory(target);
            int count = 0;
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
                count++;
            }

            return "Certificats : " + count + " fichier(s) copié(s).";
        }
    }
}
