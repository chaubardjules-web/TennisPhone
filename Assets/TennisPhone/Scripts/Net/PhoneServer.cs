using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace TennisPhone
{
    /// <summary>
    /// Serveur local du jeu, sans dépendance externe :
    /// - en HTTPS : la page manette et le WebSocket qui reçoit les capteurs ;
    /// - en HTTP simple : la page d'installation du certificat sur le téléphone.
    /// Tout tourne sur des threads d'arrière-plan. Le jeu lit les files Samples, Commands et
    /// Messages depuis le thread principal.
    /// Jusqu'à quatre téléphones jouent en même temps : chacun reçoit une place (0 à 3), dans
    /// l'ordre d'arrivée. Un téléphone qui se reconnecte retrouve sa place.
    /// </summary>
    public sealed class PhoneServer : IDisposable
    {
        /// <summary>Nombre de téléphones qui peuvent jouer en même temps.</summary>
        public const int MaxSlots = 4;

        const int MaxQueuedSamples = 2400;
        const double SlotRetryMs = 1000.0;
        const int MaxRequestHeadBytes = 8192;
        const int RequestTimeoutMs = 10000;
        const int WebSocketTimeoutMs = 15000;

        /// <summary>Une mesure des capteurs et la place du téléphone qui l'envoie.</summary>
        public struct SlotSample
        {
            public int Slot;
            public SensorSample Sample;
        }

        /// <summary>Un bouton de la page manette et la place du téléphone qui l'a utilisé.</summary>
        public struct SlotCommand
        {
            public int Slot;
            public string Text;
        }

        public readonly ConcurrentQueue<SlotSample> Samples = new ConcurrentQueue<SlotSample>();
        public readonly ConcurrentQueue<string> Messages = new ConcurrentQueue<string>();

        /// <summary>Boutons utilisés sur les pages manette (« toss », « pause »…), à lire depuis le thread principal.</summary>
        public readonly ConcurrentQueue<SlotCommand> Commands = new ConcurrentQueue<SlotCommand>();

        readonly int httpsPort;
        readonly int httpPort;
        readonly X509Certificate2 certificate;
        readonly byte[] authorityCertificateDer;
        readonly byte[] controllerPage;
        readonly byte[] onboardingPage;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly object clientsLock = new object();
        readonly List<Client> clients = new List<Client>();

        TcpListener httpsListener;
        TcpListener httpListener;
        // Qui occupe quelle place (voir SeatBook) ; lu et modifié sous « clientsLock ».
        readonly SeatBook<Client> seats = new SeatBook<Client>(MaxSlots);

        /// <summary>Une page qui n'a rien dit depuis ce temps est tenue pour endormie (onglet en arrière-plan), en millisecondes.</summary>
        const double SilentMs = 1500.0;
        readonly float[] roundTripMs = { -1f, -1f, -1f, -1f };
        readonly float[] clockOffsetMs = new float[MaxSlots];
        volatile bool running;
        long totalSamples;
        long tlsFailures;

        sealed class Client
        {
            public TcpClient Tcp;
            public Stream Stream;
            public readonly object SendLock = new object();

            /// <summary>Place du téléphone (0 à 3), ou -1 s'il n'en a pas.</summary>
            public volatile int Slot = -1;

            public string Id = string.Empty;
            public double LastSlotTry = -1e9;

            /// <summary>Adresse du téléphone sur le réseau ; null pour une connexion venue du PC lui-même.</summary>
            public string Address;

            /// <summary>Heure du dernier message reçu de ce téléphone.</summary>
            public double LastHeard;

            /// <summary>Vrai quand un autre téléphone a repris sa place : il ne la redemande plus tout seul.</summary>
            public volatile bool Evicted;

            /// <summary>Vrai quand le jeu le fait revenir pour prendre une place plus basse.</summary>
            public volatile bool Moving;
        }

        public PhoneServer(int httpsPort, int httpPort, X509Certificate2 certificate,
            byte[] authorityCertificateDer, string controllerHtml, string onboardingHtml)
        {
            this.httpsPort = httpsPort;
            this.httpPort = httpPort;
            this.certificate = certificate;
            this.authorityCertificateDer = authorityCertificateDer;
            controllerPage = Encoding.UTF8.GetBytes(controllerHtml ?? string.Empty);
            onboardingPage = Encoding.UTF8.GetBytes(onboardingHtml ?? string.Empty);
        }

        public bool IsRunning => running;

        public int ClientCount
        {
            get
            {
                lock (clientsLock)
                {
                    return clients.Count;
                }
            }
        }

        /// <summary>Aller-retour réseau mesuré par le premier téléphone, en millisecondes (-1 si inconnu).</summary>
        public float RoundTripMs => RoundTripOf(0);

        /// <summary>Écart « horloge serveur moins horloge téléphone », estimé par le premier téléphone.</summary>
        public float ClockOffsetMs => ClockOffsetOf(0);

        /// <summary>Aller-retour réseau mesuré par le téléphone de cette place, en millisecondes (-1 si inconnu).</summary>
        public float RoundTripOf(int slot)
        {
            return slot >= 0 && slot < MaxSlots ? Volatile.Read(ref roundTripMs[slot]) : -1f;
        }

        /// <summary>Écart « horloge serveur moins horloge téléphone » du téléphone de cette place.</summary>
        public float ClockOffsetOf(int slot)
        {
            return slot >= 0 && slot < MaxSlots ? Volatile.Read(ref clockOffsetMs[slot]) : 0f;
        }

        /// <summary>Vrai si un téléphone occupe cette place.</summary>
        public bool IsSlotConnected(int slot)
        {
            if (slot < 0 || slot >= MaxSlots)
            {
                return false;
            }

            lock (clientsLock)
            {
                return seats.Holder(slot) != null;
            }
        }

        public long TotalSamples => Interlocked.Read(ref totalSamples);

        public long TlsFailures => Interlocked.Read(ref tlsFailures);

        /// <summary>Horloge du serveur, en millisecondes depuis sa création.</summary>
        public double NowMs => clock.Elapsed.TotalMilliseconds;

        public void Start()
        {
            if (running)
            {
                return;
            }

            httpsListener = CreateListener(httpsPort);
            httpListener = CreateListener(httpPort);
            running = true;

            StartThread(() => AcceptLoop(httpsListener, true), "TennisPhone HTTPS");
            StartThread(() => AcceptLoop(httpListener, false), "TennisPhone HTTP");
        }

        public void Dispose()
        {
            running = false;
            StopListener(httpsListener);
            StopListener(httpListener);

            Client[] snapshot;
            lock (clientsLock)
            {
                snapshot = clients.ToArray();
                clients.Clear();
            }

            foreach (Client client in snapshot)
            {
                try
                {
                    client.Tcp.Close();
                }
                catch
                {
                    // Déjà fermé.
                }
            }
        }

        /// <summary>Envoie une ligne de texte à tous les téléphones connectés.</summary>
        public void Broadcast(string text)
        {
            Client[] snapshot;
            lock (clientsLock)
            {
                snapshot = clients.ToArray();
            }

            foreach (Client client in snapshot)
            {
                TrySend(client, text);
            }
        }

        /// <summary>Envoie une ligne de texte au téléphone de cette place.</summary>
        public void SendTo(int slot, string text)
        {
            if (slot < 0 || slot >= MaxSlots)
            {
                return;
            }

            Client client;
            lock (clientsLock)
            {
                client = seats.Holder(slot);
            }

            if (client != null)
            {
                TrySend(client, text);
            }
        }

        /// <summary>
        /// Donne une place à ce téléphone : celle qu'il avait s'il se reconnecte, sinon la première
        /// libre (voir <see cref="SeatBook{T}"/>). Renvoie -1 si les quatre places sont prises.
        /// </summary>
        int AssignSlot(Client client, string id)
        {
            Client replaced;
            int slot;
            lock (clientsLock)
            {
                if (!clients.Contains(client))
                {
                    return -1;
                }

                client.Id = id ?? string.Empty;
                double now = NowMs;
                slot = seats.Assign(client, client.Id, client.Address, now,
                    other => now - other.LastHeard > SilentMs, out replaced);
                if (slot < 0)
                {
                    return -1;
                }

                if (replaced != null && replaced != client)
                {
                    replaced.Slot = -1;
                    replaced.Evicted = true;
                }

                if (client.Slot != slot)
                {
                    client.Slot = slot;
                    client.Evicted = false;
                    Volatile.Write(ref roundTripMs[slot], -1f);
                }
            }

            return slot;
        }

        static TcpListener CreateListener(int port)
        {
            var listener = new TcpListener(IPAddress.Any, port);
            listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Start();
            return listener;
        }

        static void StopListener(TcpListener listener)
        {
            try
            {
                listener?.Stop();
            }
            catch
            {
                // Déjà arrêté.
            }
        }

        static void StartThread(ThreadStart work, string name)
        {
            var thread = new Thread(work) { IsBackground = true, Name = name };
            thread.Start();
        }

        void AcceptLoop(TcpListener listener, bool tls)
        {
            while (running)
            {
                TcpClient tcp;
                try
                {
                    tcp = listener.AcceptTcpClient();
                }
                catch
                {
                    if (!running)
                    {
                        return;
                    }

                    Thread.Sleep(50);
                    continue;
                }

                StartThread(() => HandleConnection(tcp, tls), "TennisPhone client");
            }
        }

        void HandleConnection(TcpClient tcp, bool tls)
        {
            try
            {
                tcp.NoDelay = true;
                tcp.ReceiveTimeout = RequestTimeoutMs;
                tcp.SendTimeout = RequestTimeoutMs;

                Stream stream = tcp.GetStream();
                if (tls)
                {
                    var ssl = new SslStream(stream, false);
                    try
                    {
                        ssl.AuthenticateAsServer(certificate, false, SslProtocols.Tls12, false);
                    }
                    catch (Exception exception) when (IsConnectionLoss(exception))
                    {
                        // Cas habituel tant que le certificat n'est pas approuvé sur le téléphone.
                        Interlocked.Increment(ref tlsFailures);
                        return;
                    }

                    stream = ssl;
                }

                if (!TryReadRequest(stream, out string path, out Dictionary<string, string> headers))
                {
                    return;
                }

                if (tls)
                {
                    HandleSecureRequest(tcp, stream, path, headers);
                }
                else
                {
                    HandlePlainRequest(stream, path);
                }
            }
            catch (Exception exception)
            {
                if (running && !IsConnectionLoss(exception))
                {
                    Messages.Enqueue("Connexion fermée : " + exception.GetType().Name + " : " + exception.Message);
                }
            }
            finally
            {
                try
                {
                    tcp.Close();
                }
                catch
                {
                    // Déjà fermé.
                }
            }
        }

        /// <summary>
        /// Vrai pour les erreurs normales d'une connexion qui se ferme ou d'une poignée de main TLS
        /// refusée, y compris quand le runtime les enveloppe dans une autre exception.
        /// </summary>
        static bool IsConnectionLoss(Exception exception)
        {
            for (int depth = 0; exception != null && depth < 8; depth++)
            {
                if (exception is IOException || exception is SocketException
                    || exception is ObjectDisposedException || exception is AuthenticationException)
                {
                    return true;
                }

                exception = exception is AggregateException aggregate && aggregate.InnerExceptions.Count > 0
                    ? aggregate.InnerExceptions[0]
                    : exception.InnerException;
            }

            return false;
        }

        void HandleSecureRequest(TcpClient tcp, Stream stream, string path, Dictionary<string, string> headers)
        {
            bool upgrade = headers.TryGetValue("upgrade", out string upgradeValue)
                && upgradeValue.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0;

            if (path == "/ws" && upgrade && headers.TryGetValue("sec-websocket-key", out string key))
            {
                RunWebSocket(tcp, stream, key);
            }
            else if (path == "/" || path == "/index.html")
            {
                WriteResponse(stream, "200 OK", "text/html; charset=utf-8", controllerPage);
            }
            else if (path == "/tennisphone-ca.crt")
            {
                WriteResponse(stream, "200 OK", "application/x-x509-ca-cert", authorityCertificateDer);
            }
            else
            {
                WriteResponse(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Introuvable"));
            }
        }

        void HandlePlainRequest(Stream stream, string path)
        {
            if (path == "/" || path == "/index.html")
            {
                WriteResponse(stream, "200 OK", "text/html; charset=utf-8", onboardingPage);
            }
            else if (path == "/tennisphone-ca.crt")
            {
                WriteResponse(stream, "200 OK", "application/x-x509-ca-cert", authorityCertificateDer);
            }
            else
            {
                WriteResponse(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Introuvable"));
            }
        }

        void RunWebSocket(TcpClient tcp, Stream stream, string key)
        {
            string handshake =
                "HTTP/1.1 101 Switching Protocols\r\n" +
                "Upgrade: websocket\r\n" +
                "Connection: Upgrade\r\n" +
                "Sec-WebSocket-Accept: " + WebSocketFrames.ComputeAcceptKey(key) + "\r\n\r\n";
            byte[] handshakeBytes = Encoding.ASCII.GetBytes(handshake);
            stream.Write(handshakeBytes, 0, handshakeBytes.Length);
            stream.Flush();

            tcp.ReceiveTimeout = WebSocketTimeoutMs;
            var client = new Client { Tcp = tcp, Stream = stream, Address = RemoteAddress(tcp), LastHeard = NowMs };
            lock (clientsLock)
            {
                clients.Add(client);
            }

            try
            {
                while (running && WebSocketFrames.TryReadFrame(stream, out byte opcode, out bool _, out byte[] payload))
                {
                    if (opcode == WebSocketFrames.OpcodeText)
                    {
                        HandleText(client, Encoding.UTF8.GetString(payload));
                    }
                    else if (opcode == WebSocketFrames.OpcodePing)
                    {
                        TrySendFrame(client, WebSocketFrames.EncodeFrame(WebSocketFrames.OpcodePong, payload));
                    }
                    else if (opcode == WebSocketFrames.OpcodeClose)
                    {
                        TrySendFrame(client, WebSocketFrames.EncodeFrame(WebSocketFrames.OpcodeClose, new byte[0]));
                        break;
                    }
                }
            }
            finally
            {
                bool removed;
                lock (clientsLock)
                {
                    removed = clients.Remove(client);
                    // La place reste réservée un moment à ce téléphone : il la retrouvera en revenant.
                    seats.Leave(client, NowMs, client.Moving);
                }

                if (removed && running)
                {
                    Messages.Enqueue("Téléphone déconnecté" + (client.Slot >= 0 ? " (joueur " + (client.Slot + 1) + ")." : "."));
                }
            }
        }

        // Adresse du téléphone, pour le reconnaître s'il revient avec un autre identifiant. Null
        // pour une connexion venue du PC lui-même (outils d'essai : plusieurs faux téléphones y
        // partagent la même adresse).
        static string RemoteAddress(TcpClient tcp)
        {
            try
            {
                if (tcp.Client.RemoteEndPoint is IPEndPoint endPoint && !IPAddress.IsLoopback(endPoint.Address))
                {
                    return endPoint.Address.ToString();
                }
            }
            catch
            {
                // Connexion déjà fermée.
            }

            return null;
        }

        /// <summary>Durée pendant laquelle une place vide reste réservée à son joueur, en millisecondes.</summary>
        public void SetSeatReserve(double milliseconds)
        {
            lock (clientsLock)
            {
                seats.ReserveMs = milliseconds;
            }
        }

        /// <summary>
        /// Resserre les places vers la place 1 : si une place plus basse est libre, le téléphone le
        /// plus bas placé au-dessus est déconnecté ; sa page revient d'elle-même dans la seconde et
        /// prend la place libre, en redonnant son prénom et son personnage. Un seul à la fois.
        /// À appeler à l'accueil, pas pendant un match.
        /// </summary>
        public void CompactSeats()
        {
            Client mover = null;
            int from = -1;
            lock (clientsLock)
            {
                from = seats.NextToMoveDown(NowMs);
                if (from >= 0)
                {
                    mover = seats.Holder(from);
                    mover.Moving = true;
                }
            }

            if (mover == null)
            {
                return;
            }

            Messages.Enqueue("Une place plus basse est libre : le joueur " + (from + 1) + " descend.");
            try
            {
                mover.Tcp.Close();
            }
            catch
            {
                // Déjà parti.
            }
        }

        void HandleText(Client client, string text)
        {
            client.LastHeard = NowMs;
            if (text.StartsWith(SensorSample.Prefix))
            {
                int slot = SlotOf(client);
                if (slot >= 0 && SensorSample.TryParse(text, NowMs, out SensorSample sample))
                {
                    Interlocked.Increment(ref totalSamples);
                    if (Samples.Count < MaxQueuedSamples)
                    {
                        Samples.Enqueue(new SlotSample { Slot = slot, Sample = sample });
                    }
                }
            }
            else if (text.StartsWith("p,"))
            {
                // Synchronisation d'horloge : on renvoie l'heure du téléphone et la nôtre.
                TrySend(client, "q," + text.Substring(2) + ","
                    + NowMs.ToString("F1", CultureInfo.InvariantCulture));
            }
            else if (text.StartsWith("s,"))
            {
                string[] parts = text.Split(',');
                int slot = client.Slot;
                if (slot >= 0 && parts.Length >= 3
                    && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float rtt)
                    && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float offset))
                {
                    Volatile.Write(ref roundTripMs[slot], rtt);
                    Volatile.Write(ref clockOffsetMs[slot], offset);
                }
            }
            else if (text.StartsWith("b,"))
            {
                // Bouton de la page manette.
                int slot = SlotOf(client);
                if (slot >= 0 && text.Length <= 34)
                {
                    Commands.Enqueue(new SlotCommand { Slot = slot, Text = text.Substring(2) });
                }
            }
            else if (text.StartsWith("j,"))
            {
                // Arrivée d'un téléphone : son identifiant lui rend sa place s'il en avait une.
                string id = text.Length <= 66 ? text.Substring(2) : text.Substring(2, 64);
                int slot = AssignSlot(client, id);
                TrySend(client, "a," + slot.ToString(CultureInfo.InvariantCulture));
                Messages.Enqueue(slot >= 0
                    ? "Téléphone connecté : joueur " + (slot + 1) + "."
                    : "Téléphone refusé : les " + MaxSlots + " places sont prises.");
            }
            else if (text.StartsWith("h,"))
            {
                Messages.Enqueue("Téléphone : " + text.Substring(2));
            }
        }

        /// <summary>
        /// Place de ce téléphone. Une page qui ne s'est pas annoncée (ancienne version, outil de test)
        /// en reçoit une à sa première mesure ; si tout est pris, on réessaie une fois par seconde.
        /// </summary>
        int SlotOf(Client client)
        {
            int slot = client.Slot;
            if (slot >= 0)
            {
                return slot;
            }

            if (client.Evicted)
            {
                // Un autre onglet du même téléphone a pris sa place : celui-ci attend.
                return -1;
            }

            double now = NowMs;
            if (now - client.LastSlotTry < SlotRetryMs)
            {
                return -1;
            }

            client.LastSlotTry = now;
            slot = AssignSlot(client, client.Id);
            if (slot >= 0)
            {
                TrySend(client, "a," + slot.ToString(CultureInfo.InvariantCulture));
            }

            return slot;
        }

        void TrySend(Client client, string text)
        {
            TrySendFrame(client, WebSocketFrames.EncodeText(text));
        }

        static void TrySendFrame(Client client, byte[] frame)
        {
            try
            {
                lock (client.SendLock)
                {
                    client.Stream.Write(frame, 0, frame.Length);
                    client.Stream.Flush();
                }
            }
            catch
            {
                // Le client est parti : la boucle de lecture s'en apercevra.
            }
        }

        static bool TryReadRequest(Stream stream, out string path, out Dictionary<string, string> headers)
        {
            path = null;
            headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var head = new MemoryStream();
            int matched = 0;
            byte[] one = new byte[1];
            while (matched < 4)
            {
                if (head.Length >= MaxRequestHeadBytes || stream.Read(one, 0, 1) <= 0)
                {
                    return false;
                }

                head.WriteByte(one[0]);
                bool expectCarriageReturn = matched == 0 || matched == 2;
                if (one[0] == (expectCarriageReturn ? (byte)'\r' : (byte)'\n'))
                {
                    matched++;
                }
                else
                {
                    matched = one[0] == (byte)'\r' ? 1 : 0;
                }
            }

            string[] lines = Encoding.ASCII.GetString(head.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] requestLine = lines[0].Split(' ');
            if (requestLine.Length < 2 || requestLine[0] != "GET")
            {
                return false;
            }

            path = requestLine[1];
            int query = path.IndexOf('?');
            if (query >= 0)
            {
                path = path.Substring(0, query);
            }

            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0)
                {
                    headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
                }
            }

            return true;
        }

        static void WriteResponse(Stream stream, string status, string contentType, byte[] body)
        {
            string head =
                "HTTP/1.1 " + status + "\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Cache-Control: no-store\r\n" +
                "Connection: close\r\n\r\n";
            byte[] headBytes = Encoding.ASCII.GetBytes(head);
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }
    }
}
