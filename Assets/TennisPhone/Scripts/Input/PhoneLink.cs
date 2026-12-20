using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Fait le lien entre le serveur des téléphones et le jeu : démarre le serveur,
    /// puis redistribue les mesures des capteurs et les boutons sur le thread principal.
    /// Chaque téléphone a une place (0 à 3) : celle du joueur qu'il pilote.
    /// </summary>
    public sealed class PhoneLink : MonoBehaviour
    {
        [Header("Réseau")]
        [Tooltip("Port HTTPS : page manette et WebSocket.")]
        [SerializeField] int httpsPort = 8443;

        [Tooltip("Port HTTP : page d'installation du certificat sur le téléphone.")]
        [SerializeField] int httpPort = 8081;

        public const int MaxSlots = PhoneServer.MaxSlots;

        PhoneServer server;
        readonly List<string> addresses = new List<string>();
        int samplesThisWindow;
        float windowStart;
        readonly SensorSample[] latest = new SensorSample[MaxSlots];
        readonly float[] lastSampleTime = { -100f, -100f, -100f, -100f };

        /// <summary>Appelé sur le thread principal pour chaque mesure du premier téléphone.</summary>
        public event Action<SensorSample> SampleReceived;

        /// <summary>Appelé sur le thread principal pour chaque mesure : place du téléphone, puis mesure.</summary>
        public event Action<int, SensorSample> SlotSampleReceived;

        /// <summary>Appelé sur le thread principal quand un bouton du premier téléphone est utilisé (« toss », « pause »…).</summary>
        public event Action<string> CommandReceived;

        /// <summary>Appelé sur le thread principal quand un bouton d'une page manette est utilisé : place, puis bouton.</summary>
        public event Action<int, string> SlotCommandReceived;

        public bool IsServerRunning => server != null && server.IsRunning;

        /// <summary>Message d'erreur à afficher si le serveur n'a pas pu démarrer.</summary>
        public string Error { get; private set; }

        public IReadOnlyList<string> Addresses => addresses;

        /// <summary>Adresse de la page manette (HTTPS).</summary>
        public string ControllerUrl { get; private set; }

        /// <summary>Adresse de la page d'installation du certificat (HTTP).</summary>
        public string OnboardingUrl { get; private set; }

        public int ClientCount => server != null ? server.ClientCount : 0;

        /// <summary>Vrai quand le premier téléphone envoie des mesures.</summary>
        public bool HasSample => HasSampleOf(0);

        /// <summary>Dernière mesure du premier téléphone.</summary>
        public SensorSample Latest => latest[0];

        /// <summary>Vrai si un téléphone occupe cette place.</summary>
        public bool IsConnected(int slot)
        {
            return server != null && server.IsSlotConnected(slot);
        }

        /// <summary>Vrai si le téléphone de cette place a envoyé des mesures dans la dernière seconde.</summary>
        public bool HasSampleOf(int slot)
        {
            return slot >= 0 && slot < MaxSlots && Time.unscaledTime - lastSampleTime[slot] < 1f;
        }

        /// <summary>Dernière mesure du téléphone de cette place.</summary>
        public SensorSample LatestOf(int slot)
        {
            return slot >= 0 && slot < MaxSlots ? latest[slot] : default;
        }

        /// <summary>Aller-retour réseau du téléphone de cette place, en millisecondes (-1 si inconnu).</summary>
        public float RoundTripOf(int slot)
        {
            return server != null ? server.RoundTripOf(slot) : -1f;
        }

        /// <summary>Écart « horloge serveur moins horloge téléphone » pour cette place, en millisecondes.</summary>
        public float ClockOffsetOf(int slot)
        {
            return server != null ? server.ClockOffsetOf(slot) : 0f;
        }

        /// <summary>Nombre de mesures reçues par seconde, sur la dernière seconde.</summary>
        public float SampleRateHz { get; private set; }

        public float RoundTripMs => server != null ? server.RoundTripMs : -1f;

        /// <summary>Écart « horloge serveur moins horloge téléphone », en millisecondes.</summary>
        public float ClockOffsetMs => server != null ? server.ClockOffsetMs : 0f;

        /// <summary>Horloge du serveur, en millisecondes.</summary>
        public double ServerNowMs => server != null ? server.NowMs : 0.0;

        public long TlsFailures => server != null ? server.TlsFailures : 0;

        public long TotalSamples => server != null ? server.TotalSamples : 0;

        /// <summary>Dernier message du serveur (connexion, déconnexion, erreur).</summary>
        public string LastMessage { get; private set; }

        /// <summary>
        /// Resserre les places des téléphones vers la place 1 (voir <see cref="PhoneServer.CompactSeats"/>).
        /// À l'accueil seulement : une place vide n'y reste réservée que quelques secondes.
        /// </summary>
        public void CompactSeats()
        {
            server?.CompactSeats();
        }

        /// <summary>Durée pendant laquelle une place vide reste réservée à son joueur, en secondes.</summary>
        public void SetSeatReserve(float seconds)
        {
            server?.SetSeatReserve(seconds * 1000.0);
        }

        void OnEnable()
        {
            StartServer();
            seenAccessPoint = AccessPoint.Version;
            EnsureAccessPoint();
        }

        int seenAccessPoint;

        /// <summary>
        /// Allume le Wi-Fi du PC s'il est éteint et relit son nom (voir <see cref="AccessPoint"/>).
        /// Dans l'éditeur, il est seulement lu : lancer la scène ne change pas le réseau du PC.
        /// </summary>
        public static void EnsureAccessPoint()
        {
            if (!Offline)
            {
                AccessPoint.Ensure(!Application.isEditor);
            }
        }

        // Le Wi-Fi du PC vient d'être lu : s'il a changé les adresses du PC (il vient de s'allumer),
        // le serveur repart sur la nouvelle liste, l'adresse de ce Wi-Fi en tête.
        void OnAccessPointRead()
        {
            string problem = AccessPoint.Error;
            Debug.Log("[TennisPhone] Wi-Fi du PC : " + (AccessPoint.On ? "allumé (" + AccessPoint.Name + ")" : "éteint")
                + (problem != null ? " | " + problem : string.Empty));

            if (Offline)
            {
                return;
            }

            List<string> current = LanAddress.GetLanIPv4();
            bool same = current.Count == addresses.Count;
            for (int i = 0; same && i < current.Count; i++)
            {
                same = current[i] == addresses[i];
            }

            if (!same)
            {
                addressIndex = 0;
                StopServer();
                StartServer();
            }
        }

        void OnDisable()
        {
            StopServer();
        }

        /// <summary>Vrai pour ne pas ouvrir le serveur des téléphones (essai automatique du jeu construit).</summary>
        public static bool Offline;

        int addressIndex;

        /// <summary>Rang (à partir de 0) de l'adresse du PC donnée aux téléphones, parmi <see cref="Addresses"/>.</summary>
        public int AddressIndex => addresses.Count == 0 ? 0 : addressIndex % addresses.Count;

        /// <summary>
        /// Passe à l'adresse suivante du PC (autre réseau : Wi-Fi, câble, partage de connexion) et
        /// relance le serveur. Les téléphones déjà connectés doivent rescanner le code.
        /// </summary>
        public void NextAddress()
        {
            if (addresses.Count < 2)
            {
                return;
            }

            addressIndex = (addressIndex + 1) % addresses.Count;
            StopServer();
            StartServer();
        }

        void StartServer()
        {
            Error = null;
            addresses.Clear();
            if (Offline)
            {
                Error = "Téléphones coupés pour cet essai.";
                return;
            }

            addresses.AddRange(LanAddress.GetLanIPv4());

            if (addresses.Count == 0)
            {
                Error = "Aucune adresse réseau locale trouvée. Connecte le PC au Wi-Fi.";
                return;
            }

            CertificateManager.Result certificate = CertificateManager.Ensure(CertificateFolder(), addresses);
            if (!certificate.Success)
            {
                Error = certificate.Error;
                return;
            }

            string host = addresses[addressIndex % addresses.Count];
            ControllerUrl = "https://" + host + ":" + httpsPort.ToString(CultureInfo.InvariantCulture) + "/";
            OnboardingUrl = "http://" + host + ":" + httpPort.ToString(CultureInfo.InvariantCulture) + "/";

            TextAsset controller = Resources.Load<TextAsset>("controller");
            TextAsset onboarding = Resources.Load<TextAsset>("onboarding");
            if (controller == null || onboarding == null)
            {
                Error = "Pages web introuvables dans Resources (controller, onboarding).";
                return;
            }

            string onboardingHtml = onboarding.text
                .Replace("{{CONTROLLER_URL}}", ControllerUrl)
                .Replace("{{AUTHORITY_NAME}}", CertificateManager.AuthorityName);

            try
            {
                server = new PhoneServer(httpsPort, httpPort, certificate.ServerCertificate,
                    certificate.AuthorityCertificateDer, controller.text, onboardingHtml);
                server.Start();
                Debug.Log("[TennisPhone] Serveur démarré. Manette : " + ControllerUrl
                    + " | Certificat : " + OnboardingUrl
                    + (certificate.Regenerated ? " | certificat serveur régénéré" : string.Empty));
            }
            catch (Exception exception)
            {
                server?.Dispose();
                server = null;
                Error = "Le serveur n'a pas pu démarrer (ports " + httpsPort + " et " + httpPort + ") : "
                    + exception.Message;
            }

            if (Error != null)
            {
                Debug.LogError("[TennisPhone] " + Error);
            }
        }

        /// <summary>
        /// Dossier des certificats. Dans l'éditeur : « Certs » à la racine du projet. Dans le jeu
        /// construit : « Certs » à côté de l'exécutable s'il existe (copié à la construction, pour
        /// garder l'autorité déjà installée sur les téléphones), sinon dans les données de l'utilisateur.
        /// </summary>
        static string CertificateFolder()
        {
            string beside = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Certs");
            if (Application.isEditor || Directory.Exists(beside))
            {
                return beside;
            }

            return Path.Combine(Application.persistentDataPath, "Certs");
        }

        void StopServer()
        {
            if (server != null)
            {
                server.Dispose();
                server = null;
            }

            for (int i = 0; i < MaxSlots; i++)
            {
                lastSampleTime[i] = -100f;
            }

            SampleRateHz = 0f;
        }

        void Update()
        {
            int accessPoint = AccessPoint.Version;
            if (accessPoint != seenAccessPoint)
            {
                seenAccessPoint = accessPoint;
                OnAccessPointRead();
            }

            if (server == null)
            {
                return;
            }

            while (server.Messages.TryDequeue(out string message))
            {
                LastMessage = message;
                Debug.Log("[TennisPhone] " + message);
            }

            while (server.Commands.TryDequeue(out PhoneServer.SlotCommand command))
            {
                if (command.Slot == 0)
                {
                    CommandReceived?.Invoke(command.Text);
                }

                SlotCommandReceived?.Invoke(command.Slot, command.Text);
            }

            float now = Time.unscaledTime;
            while (server.Samples.TryDequeue(out PhoneServer.SlotSample entry))
            {
                latest[entry.Slot] = entry.Sample;
                lastSampleTime[entry.Slot] = now;
                if (entry.Slot == 0)
                {
                    samplesThisWindow++;
                    SampleReceived?.Invoke(entry.Sample);
                }

                SlotSampleReceived?.Invoke(entry.Slot, entry.Sample);
            }

            if (now - windowStart >= 1f)
            {
                SampleRateHz = samplesThisWindow / (now - windowStart);
                samplesThisWindow = 0;
                windowStart = now;
            }
        }

        /// <summary>Envoie une ligne de texte à toutes les pages manette (état du match, annonce).</summary>
        public void Send(string line)
        {
            server?.Broadcast(line);
        }

        /// <summary>Envoie une ligne de texte à la page manette de cette place.</summary>
        public void SendTo(int slot, string line)
        {
            server?.SendTo(slot, line);
        }

        /// <summary>Demande à tous les téléphones un retour haptique.</summary>
        public void SendVibration(int milliseconds)
        {
            server?.Broadcast("v," + Mathf.Clamp(milliseconds, 1, 1000).ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Demande au téléphone de cette place un retour haptique (son et flash sur iPhone).</summary>
        public void SendVibration(int slot, int milliseconds)
        {
            server?.SendTo(slot, "v," + Mathf.Clamp(milliseconds, 1, 1000).ToString(CultureInfo.InvariantCulture));
        }
    }
}
