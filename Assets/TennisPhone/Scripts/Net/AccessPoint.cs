using System;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace TennisPhone
{
    /// <summary>
    /// Le Wi-Fi que le PC crée lui-même (« Point d'accès sans fil mobile » de Windows). Les
    /// téléphones le rejoignent pour parler au jeu : un Wi-Fi partagé (bureau, résidence) interdit
    /// souvent aux appareils de se parler.
    ///
    /// Le jeu l'allume au lancement et quand on ouvre le panneau « Inviter », puis lit son nom et
    /// son mot de passe pour en faire un code QR. Windows n'offre ces réglages qu'à ses propres
    /// programmes : le jeu passe par PowerShell, dans un fil à part, sans jamais bloquer l'image.
    /// Si quoi que ce soit échoue (pas Windows, pas de connexion à partager), le jeu continue comme
    /// avant, sans code QR du Wi-Fi.
    /// </summary>
    public static class AccessPoint
    {
        /// <summary>Vrai pour ne jamais toucher au Wi-Fi du PC (option « -sans-wifi » du jeu construit).</summary>
        public static bool Disabled;

        static readonly object Gate = new object();
        static bool running;
        static bool on;
        static string name;
        static string key;
        static string error;
        static int version;

        /// <summary>Vrai quand le Wi-Fi du PC est allumé (d'après la dernière lecture).</summary>
        public static bool On
        {
            get
            {
                lock (Gate)
                {
                    return on;
                }
            }
        }

        /// <summary>Nom du Wi-Fi du PC ; null tant qu'il n'a pas été lu.</summary>
        public static string Name
        {
            get
            {
                lock (Gate)
                {
                    return name;
                }
            }
        }

        /// <summary>Raison du dernier échec, pour le journal ; null si tout va bien.</summary>
        public static string Error
        {
            get
            {
                lock (Gate)
                {
                    return error;
                }
            }
        }

        /// <summary>Augmente à chaque lecture terminée : sert à savoir qu'il y a du nouveau.</summary>
        public static int Version
        {
            get
            {
                lock (Gate)
                {
                    return version;
                }
            }
        }

        /// <summary>
        /// Texte du code QR qui fait rejoindre le Wi-Fi du PC à un téléphone (format reconnu par
        /// l'appareil photo des iPhone et des Android). Null si le Wi-Fi est éteint ou inconnu.
        /// </summary>
        public static string JoinCode
        {
            get
            {
                lock (Gate)
                {
                    return on ? BuildJoinCode(name, key) : null;
                }
            }
        }

        /// <summary>Texte du code QR d'un Wi-Fi. Null si le nom ou le mot de passe manque.</summary>
        public static string BuildJoinCode(string network, string password)
        {
            if (string.IsNullOrEmpty(network) || string.IsNullOrEmpty(password))
            {
                return null;
            }

            return "WIFI:T:WPA;S:" + Escape(network) + ";P:" + Escape(password) + ";;";
        }

        // Dans ce format, ces caractères se font précéder d'une barre oblique inverse.
        static string Escape(string text)
        {
            var escaped = new StringBuilder(text.Length + 4);
            foreach (char c in text)
            {
                if (c == '\\' || c == ';' || c == ',' || c == ':' || c == '"')
                {
                    escaped.Append('\\');
                }

                escaped.Append(c);
            }

            return escaped.ToString();
        }

        /// <summary>
        /// Lit l'état du Wi-Fi du PC, dans un fil à part ; l'allume d'abord si « start » est vrai.
        /// Sans effet si une lecture est déjà en cours ou si <see cref="Disabled"/> est vrai.
        /// </summary>
        public static void Ensure(bool start)
        {
            if (Disabled || Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return;
            }

            lock (Gate)
            {
                if (running)
                {
                    return;
                }

                running = true;
            }

            var thread = new Thread(() => Run(start)) { IsBackground = true, Name = "Wi-Fi du PC" };
            thread.Start();
        }

        // Aucun guillemet double dans ce script : il est passé tel quel, entre guillemets, à PowerShell.
        const string Script =
            "$ErrorActionPreference='Stop';"
            + "[Console]::OutputEncoding=[Text.Encoding]::UTF8;"
            + "Add-Type -AssemblyName System.Runtime.WindowsRuntime;"
            + "[void][Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime];"
            + "[void][Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime];"
            + "$p=[Windows.Networking.Connectivity.NetworkInformation]::GetInternetConnectionProfile();"
            + "if($p -eq $null){'ERR=Le PC n''est connecte a aucun reseau a partager.';exit};"
            + "$m=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($p);"
            + "if(__ALLUMER__ -and $m.TetheringOperationalState -ne 'On'){"
            + "$g=([System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0];"
            + "$t=$g.MakeGenericMethod([Windows.Networking.NetworkOperators.NetworkOperatorTetheringOperationResult]).Invoke($null,@($m.StartTetheringAsync()));"
            + "[void]$t.Wait(20000);"
            + "'DEMARRAGE='+$t.Result.Status;"
            // L'adresse du PC sur son propre Wi-Fi arrive un peu après l'allumage.
            + "for($i=0;$i -lt 16;$i++){if(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue|Where-Object{$_.IPAddress -like '192.168.137.*'}){break};Start-Sleep -Milliseconds 500}"
            + "};"
            + "$c=$m.GetCurrentAccessPointConfiguration();"
            + "'STATE='+$m.TetheringOperationalState;"
            + "'SSID='+$c.Ssid;"
            + "'KEY='+$c.Passphrase;";

        static void Run(bool start)
        {
            bool nowOn = false;
            string nowName = null;
            string nowKey = null;
            string nowError = null;

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -NonInteractive -Command \"" + Script.Replace("__ALLUMER__", start ? "$true" : "$false") + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };

                using (Process process = Process.Start(startInfo))
                {
                    // Les erreurs sont lues à part, pour que le programme ne reste pas bloqué dessus.
                    var errors = new StringBuilder();
                    process.ErrorDataReceived += (sender, e) =>
                    {
                        if (e.Data != null)
                        {
                            errors.AppendLine(e.Data);
                        }
                    };
                    process.BeginErrorReadLine();

                    string output = process.StandardOutput.ReadToEnd();
                    if (!process.WaitForExit(40000))
                    {
                        process.Kill();
                        nowError = "PowerShell n'a pas répondu.";
                    }

                    foreach (string raw in output.Split('\n'))
                    {
                        string line = raw.Trim('\r', ' ', '\uFEFF');
                        if (line.StartsWith("STATE="))
                        {
                            nowOn = line.Substring(6) == "On";
                        }
                        else if (line.StartsWith("SSID="))
                        {
                            nowName = line.Substring(5);
                        }
                        else if (line.StartsWith("KEY="))
                        {
                            nowKey = line.Substring(4);
                        }
                        else if (line.StartsWith("ERR="))
                        {
                            nowError = line.Substring(4);
                        }
                    }

                    if (nowName == null && nowError == null)
                    {
                        string detail = errors.ToString().Trim();
                        nowError = detail.Length > 0
                            ? detail.Substring(0, Math.Min(detail.Length, 200))
                            : "Windows n'a pas donné l'état de son point d'accès.";
                    }
                }
            }
            catch (Exception exception)
            {
                nowError = exception.Message;
            }

            lock (Gate)
            {
                on = nowOn;
                name = nowName;
                key = nowKey;
                error = nowError;
                version++;
                running = false;
            }
        }
    }
}
