using System;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>Format du match : un joueur contre l'ordinateur, deux joueurs face à face, ou un double.</summary>
    public enum MatchMode
    {
        Solo,
        Duel,
        Doubles,
    }

    /// <summary>
    /// Joueur automatique « à la manière d'un humain » : il sert et frappe avec un timing et une
    /// puissance tirés au hasard. Sert à la démonstration et aux parties simulées de réglage.
    /// </summary>
    public sealed class BotProfile
    {
        /// <summary>Étendue de l'erreur de timing, en part de la fenêtre (1 : jusqu'au bord).</summary>
        public float TimingSpread = 1.1f;

        public float PowerMin = 0.2f;
        public float PowerMax = 1f;

        /// <summary>Vrai s'il varie les effets (lift, slice).</summary>
        public bool UseSpin = true;

        /// <summary>
        /// Part des frappes où il vise le côté libre, en jouant tôt ou tard exprès (0 : jamais).
        /// </summary>
        public float AimAway;

        /// <summary>Décalage de timing voulu quand il vise, en part de la fenêtre.</summary>
        public float AimDepth = 0.4f;
    }

    /// <summary>Chiffres d'un camp sur le set en cours.</summary>
    public sealed class TeamStats
    {
        public int Points;
        public int Aces;
        public int DoubleFaults;

        /// <summary>Points gagnés sur une balle que l'adversaire n'a pas touchée.</summary>
        public int Winners;

        /// <summary>Balles envoyées dehors ou dans le filet.</summary>
        public int Errors;

        /// <summary>Frappe la plus rapide, en m/s.</summary>
        public float FastestShot;
    }

    /// <summary>Un personnage sur le court : piloté par un joueur (téléphone, clavier) ou par l'ordinateur.</summary>
    public sealed class Athlete
    {
        public int Index;

        /// <summary>Camp : 0 du côté z négatif, 1 du côté z positif.</summary>
        public int Team;

        /// <summary>Place dans l'équipe : 0 ou 1 (toujours 0 en simple).</summary>
        public int Seat;

        /// <summary>Vrai s'il est piloté par un joueur ; faux, l'ordinateur joue pour lui.</summary>
        public bool Human;

        public Handedness Handedness = Handedness.Right;

        /// <summary>S'il n'est pas nul, ce joueur automatique fait les gestes à la place du joueur.</summary>
        public BotProfile Bot;

        public Vector3 Position;

        /// <summary>Point vers lequel il court.</summary>
        public Vector3 Target;

        /// <summary>Côté (en x, dans le monde) où il tient sa raquette : +1 ou -1.</summary>
        public float HittingSide = 1f;

        /// <summary>Moitié du court (en x) qu'il couvre en double ; 0 en simple.</summary>
        public float HomeX;

        public OpponentAi Brain;

        // --- Dernier geste, pour l'animation ---

        /// <summary>Instant (temps du match) de son dernier geste de frappe, touché ou non.</summary>
        public double SwingTime = -100.0;

        public bool SwingWasServe;

        /// <summary>Vrai si ce dernier geste a touché la balle.</summary>
        public bool SwingHit;

        /// <summary>Côté (en x, dans le monde) de ce dernier geste.</summary>
        public float SwingSide = 1f;

        /// <summary>Instant de son dernier lancer de balle de service.</summary>
        public double TossTime = -100.0;

        // --- Dernière frappe réussie, pour les retours au joueur ---

        public bool HasLastHit;

        /// <summary>Écart de la dernière frappe réussie à l'instant idéal, en secondes (négatif : tôt).</summary>
        public float LastTimingSeconds;

        public float LastTimingWindow = 0.18f;
        public bool LastHitWasServe;

        /// <summary>Vitesse de sa dernière frappe, en m/s.</summary>
        public float LastShotSpeed;

        public SwingEvent LastSwing;

        internal int LastHitSwingId;
        internal double LastHitTime;
        internal float LastHitTimingNormalized;
        /// <summary>Instant à partir duquel ce joueur court vers la balle qui vient d'être frappée.</summary>
        internal double ReactTime;

        internal bool BotPlanned;

        /// <summary>Vrai quand le joueur automatique a déjà tenté sa chance sur la balle en cours.</summary>
        internal bool BotSwung;
        internal float BotOffset;

        /// <summary>Signe de sa coordonnée z : -1 pour le camp 0, +1 pour le camp 1.</summary>
        public int Sign => Team == 0 ? -1 : 1;
    }

    /// <summary>
    /// Déroulement d'un match, sans rien qui dépende de la scène : service en deux gestes, échange,
    /// fautes, points, jeux et set, pour deux joueurs (simple) ou quatre (double).
    /// Gère la balle (vol, rebonds, filet, limites), le placement automatique de chaque personnage,
    /// les frappes des joueurs (timing, direction, puissance, effet) et celles de l'ordinateur.
    /// Le camp 0 est du côté z négatif, le camp 1 du côté z positif.
    /// Ne dessine rien : l'affichage, le HUD, le son et les téléphones lisent son état et
    /// s'abonnent à ses événements. Sans scène, il se teste et se simule tel quel.
    /// </summary>
    public sealed class MatchEngine
    {
        public enum Phase
        {
            /// <summary>Les joueurs se placent ; le serveur n'a pas encore lancé la balle.</summary>
            PreServe,

            /// <summary>La balle de service est en l'air.</summary>
            Toss,
            Rally,
            PointOver,
            SetOver,
        }

        /// <summary>Écart au timing idéal (s) sous lequel une frappe est « parfaite ».</summary>
        public const float PerfectTiming = 0.025f;

        const float RefineWindow = 0.4f;
        const float FaultPause = 1.3f;
        const float MaxFlightTime = 9f;
        const float InPlaceDistance = 0.35f;
        const float GamePauseExtra = 3f;
        const float SkipRemaining = 0.25f;

        readonly GameplayConfig config;
        readonly System.Random random;
        readonly Athlete[] athletes;
        readonly Athlete[][] teams;
        readonly int[] serviceGames = new int[2];
        readonly TeamStats[] stats = { new TeamStats(), new TeamStats() };
        readonly Vector3[] opponentBuffer = new Vector3[2];

        CourtDimensions court;
        BallSettings ballSettings;
        MatchScore score;

        Phase phase;
        double phaseTime;
        double pause;
        BallState ball;
        bool ballActive;
        bool ballDead;
        Athlete lastHitter;
        int bounceCount;
        int rallyShots;
        double simTime;
        double launchTime;
        float accumulator;
        int botSwingId = -100000;

        // Service en cours.
        bool isServe;
        bool rallyStartedByServe;
        int serveBoxSide;
        int faultCount;
        double serveIdealTime;
        bool secondServePending;
        Athlete server;
        Athlete receiver;

        // Balle à jouer par le camp qui reçoit : où, quand, et par qui.
        bool hasContact;
        Vector3 contactPoint;
        double contactTime;
        Athlete striker;

        /// <summary>Vitesse de la balle à jouer, de 0 (la plus lente) à 1 (la plus rapide).</summary>
        float contactPressure;

        /// <summary>Fenêtre de timing (s) pour la balle à jouer : plus étroite sur une balle rapide.</summary>
        float contactWindow;

        // --- Événements ---

        /// <summary>Une frappe (service compris) vient de toucher la balle.</summary>
        public event Action<HitInfo> BallHit;

        /// <summary>L'effet de la dernière frappe vient d'être précisé (slice) : nouvel effet, de -1 à +1.</summary>
        public event Action<float> ShotRefined;

        public event Action<BounceInfo> Bounced;

        /// <summary>La balle vient de toucher le filet, à cette position.</summary>
        public event Action<Vector3> NetTouched;

        /// <summary>Ce personnage a fait un geste sans toucher de balle ; le texte dit pourquoi.</summary>
        public event Action<int, string> Whiffed;

        /// <summary>Ce personnage vient de lancer la balle de service.</summary>
        public event Action<int> TossStarted;

        /// <summary>Les joueurs se replacent pour un service : la balle précédente disparaît.</summary>
        public event Action ServePrepared;

        /// <summary>Première faute de service : une deuxième balle suit.</summary>
        public event Action ServiceFaulted;

        public event Action<PointInfo> PointEnded;

        /// <summary>Une annonce brève à afficher balle morte (faute, jeu, set).</summary>
        public event Action<Announcement> Announced;

        /// <summary>La pause après le point vient d'être écourtée par un joueur.</summary>
        public event Action PauseSkipped;

        public MatchEngine(GameplayConfig config, MatchMode mode, int seed)
        {
            this.config = config;
            Mode = mode;
            random = new System.Random(seed);
            Difficulty = config.aiDifficulty;

            int perTeam = mode == MatchMode.Doubles ? 2 : 1;
            athletes = new Athlete[perTeam * 2];
            teams = new[] { new Athlete[perTeam], new Athlete[perTeam] };
            for (int i = 0; i < athletes.Length; i++)
            {
                // Les numéros pairs sont dans le camp 0, les impairs dans le camp 1.
                var athlete = new Athlete { Index = i, Team = i % 2, Seat = i / 2 };
                athlete.Brain = new OpponentAi(seed + 31 * (i + 1), athlete.Sign);
                athletes[i] = athlete;
                teams[athlete.Team][athlete.Seat] = athlete;
            }

            RefreshSettings();
            foreach (Athlete athlete in athletes)
            {
                athlete.HomeX = HomeHalf(athlete.Seat == 0 ? -1f : 1f);
                athlete.Position = HomePosition(athlete);
                athlete.Target = athlete.Position;
            }

            StartSet();
        }

        // --- État lu par l'affichage ---

        public MatchMode Mode { get; }

        public GameplayConfig Config => config;

        public CourtDimensions Court => court;

        public Athlete[] Athletes => athletes;

        public Athlete[] Team(int team)
        {
            return teams[team];
        }

        public BallState Ball => ball;

        /// <summary>Vrai tant qu'une balle est en jeu ou roule encore.</summary>
        public bool BallActive => ballActive;

        /// <summary>Vrai quand le point est joué : la balle ne compte plus.</summary>
        public bool BallDead => ballDead;

        public MatchScore Score => score;

        public Phase CurrentPhase => phase;

        /// <summary>Temps écoulé dans le match, en secondes. Il s'arrête pendant une pause.</summary>
        public double SimTime => simTime;

        /// <summary>Le personnage qui sert le point en cours.</summary>
        public Athlete Server => server;

        /// <summary>Le personnage qui doit jouer la balle en vol, ou null.</summary>
        public Athlete Striker => hasContact && !ballDead ? striker : null;

        /// <summary>Nombre de fautes de service sur le point en cours (0 ou 1).</summary>
        public int FaultCount => faultCount;

        /// <summary>Nombre de frappes de l'échange en cours ou du dernier échange.</summary>
        public int RallyShots => rallyShots;

        public int LongestRally { get; private set; }

        public int SetsPlayed { get; private set; }

        public AiDifficulty Difficulty { get; set; }

        /// <summary>Noms des deux camps, pour les annonces.</summary>
        public readonly string[] TeamNames = { "Joueur", "Ordi" };

        public TeamStats Stats(int team)
        {
            return stats[team];
        }

        /// <summary>Hauteur (m) du sommet du lancer en cours, sinon celle d'un lancer moyen.</summary>
        public float TossApexHeight { get; private set; }

        /// <summary>Vrai si ce personnage est le serveur, en place, et peut lancer la balle.</summary>
        public bool ReadyToToss(Athlete athlete)
        {
            return phase == Phase.PreServe && athlete == server
                && Vector3.Distance(athlete.Position, athlete.Target) <= InPlaceDistance;
        }

        /// <summary>
        /// Temps restant avant l'instant idéal de frappe de ce personnage, en secondes
        /// (NaN s'il n'a rien à frapper).
        /// </summary>
        public float TimeToIdeal(Athlete athlete)
        {
            if (phase == Phase.Toss && athlete == server)
            {
                return (float)(serveIdealTime - simTime);
            }

            if (phase == Phase.Rally && hasContact && !ballDead && athlete == striker)
            {
                return (float)(contactTime - simTime);
            }

            return float.NaN;
        }

        /// <summary>Vrai si un camp gagne le set en marquant le prochain point.</summary>
        public bool IsMatchPoint => score != null && !score.IsOver && (score.IsSetPoint(0) || score.IsSetPoint(1));

        /// <summary>Temps (s) depuis le début de la phase en cours.</summary>
        public float PhaseElapsed => (float)(simTime - phaseTime);

        // ---------------------------------------------------------------- Réglages et temps

        /// <summary>Relit les réglages : un changement dans l'inspecteur s'applique tout de suite.</summary>
        public void RefreshSettings()
        {
            court = config.ToCourt(Mode == MatchMode.Doubles);
            ballSettings = config.ToBallSettings();
        }

        /// <summary>Fait avancer le match de « deltaTime » secondes, par pas fixes.</summary>
        public void Advance(float deltaTime)
        {
            accumulator += Mathf.Min(deltaTime, 0.1f);
            while (accumulator >= BallPhysics.TimeStep)
            {
                accumulator -= BallPhysics.TimeStep;
                Step();
            }
        }

        /// <summary>Un pas fixe du match (BallPhysics.TimeStep secondes).</summary>
        public void Step()
        {
            simTime += BallPhysics.TimeStep;
            StepBall();
            StepAthletes(BallPhysics.TimeStep);
            StepComputerShots();
            StepBots();
            StepPhase();
        }

        float Range(float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        Athlete[] Opponents(Athlete athlete)
        {
            return teams[1 - athlete.Team];
        }

        float HomeHalf(float side)
        {
            return Mode == MatchMode.Doubles ? side * court.HalfWidth * 0.5f : 0f;
        }

        Vector3 HomePosition(Athlete athlete)
        {
            return new Vector3(athlete.HomeX, 0f, athlete.Sign * (court.HalfLength + config.playerHomeDepth));
        }

        // ---------------------------------------------------------------- Déroulement

        /// <summary>Nombre de jeux à gagner pour ce match ; 0 : la valeur de la configuration.</summary>
        public int GamesToWin;

        /// <summary>Commence un nouveau set.</summary>
        public void StartSet()
        {
            score = new MatchScore(GamesToWin > 0 ? GamesToWin : config.gamesToWinSet, config.setRequiresTwoGameLead, config.playerServesFirst ? 0 : 1);
            LongestRally = 0;
            faultCount = 0;
            serviceGames[0] = 0;
            serviceGames[1] = 0;
            for (int team = 0; team < 2; team++)
            {
                stats[team] = new TeamStats();
            }

            BeginServe();
        }

        /// <summary>Place tous les joueurs pour le service du point en cours.</summary>
        void BeginServe()
        {
            phase = Phase.PreServe;
            phaseTime = simTime;
            ballActive = false;
            ballDead = false;
            isServe = false;
            hasContact = false;
            striker = null;
            secondServePending = false;
            rallyShots = 0;

            // Avant le lancer, la jauge montre un lancer moyen.
            float tossSpeed = Mathf.Lerp(config.tossSpeedMin, config.tossSpeedMax, config.tossDefaultStrength);
            TossApexHeight = config.tossReleaseHeight + tossSpeed * tossSpeed / (2f * Mathf.Max(config.gravity, 0.1f));
            ServePrepared?.Invoke();

            int serverTeam = score.Server;
            Athlete[] serving = teams[serverTeam];
            Athlete[] receiving = teams[1 - serverTeam];
            server = serving[serviceGames[serverTeam] % serving.Length];

            // La droite d'un joueur qui regarde vers z positif est x positif ; pour celui d'en face, l'inverse.
            float serverRight = -server.Sign;
            float courtSign = score.ServeCourt == 0 ? 1f : -1f;
            float offset = Mode == MatchMode.Doubles ? config.serverOffset + 1f : config.serverOffset;
            float serverX = serverRight * courtSign * offset;

            // Le service part en diagonale : le carré visé est du côté opposé en x.
            serveBoxSide = serverX > 0f ? -1 : 1;

            // En double, chaque relanceur garde son côté : la place 0 reçoit sur la diagonale des égalités.
            receiver = receiving[receiving.Length > 1 ? score.ServeCourt : 0];

            float serviceHalf = court.ServiceHalfWidth > 0f ? court.ServiceHalfWidth : court.HalfWidth;
            server.HomeX = HomeHalf(Mathf.Sign(serverX));
            server.Target = new Vector3(serverX, 0f, server.Sign * (court.HalfLength + 0.3f));
            server.HittingSide = serverRight * (server.Handedness == Handedness.Right ? 1f : -1f);

            receiver.HomeX = HomeHalf(serveBoxSide);
            receiver.Target = new Vector3(serveBoxSide * serviceHalf * 0.6f, 0f,
                receiver.Sign * (court.HalfLength + config.playerHomeDepth));

            foreach (Athlete athlete in athletes)
            {
                athlete.Brain.StopTracking();
                if (athlete == server || athlete == receiver)
                {
                    continue;
                }

                // Le partenaire couvre l'autre moitié du court, au fond.
                Athlete partner = athlete.Team == server.Team ? server : receiver;
                athlete.HomeX = -partner.HomeX;
                athlete.Target = HomePosition(athlete);
            }

            if (IsMatchPoint && faultCount == 0)
            {
                Announce(MessageTone.Accent, "BALLE DE MATCH", string.Empty, 1.4f);
            }
        }

        void StepPhase()
        {
            double elapsed = simTime - phaseTime;
            switch (phase)
            {
                case Phase.PreServe:
                    // L'ordinateur sert tout seul, une fois en place.
                    if (!server.Human && elapsed >= config.aiServeDelay && ReadyToToss(server))
                    {
                        StartToss(server, config.tossDefaultStrength);
                    }

                    break;

                case Phase.Toss:
                    if (!server.Human && simTime >= serveIdealTime)
                    {
                        ComputerServe();
                    }
                    else if (ball.Velocity.y < 0f && ball.Position.y < config.tossMinHeight)
                    {
                        // Lancer non frappé : ce n'est pas une faute, on recommence.
                        ballActive = false;
                        phase = Phase.PreServe;
                        phaseTime = simTime;
                        if (server.Human)
                        {
                            Whiffed?.Invoke(server.Index, "Lancer à refaire : frappe quand la balle redescend.");
                        }
                    }

                    break;

                case Phase.Rally:
                    if (ballDead && secondServePending && elapsed >= FaultPause)
                    {
                        BeginServe();
                    }

                    break;

                case Phase.PointOver:
                    if (elapsed >= pause)
                    {
                        if (score.IsOver)
                        {
                            phase = Phase.SetOver;
                            phaseTime = simTime;
                            ballActive = false;
                            SetsPlayed++;
                        }
                        else
                        {
                            BeginServe();
                        }
                    }

                    break;
            }
        }

        /// <summary>
        /// Écourte la pause après un point (annonce, célébration) : un joueur veut passer à la suite.
        /// Renvoie vrai si la pause a été écourtée.
        /// </summary>
        public bool SkipPause()
        {
            if (phase != Phase.PointOver || score.IsOver)
            {
                return false;
            }

            double elapsed = simTime - phaseTime;
            if (elapsed < 0.6 || pause - elapsed <= SkipRemaining)
            {
                return false;
            }

            pause = elapsed + SkipRemaining;
            PauseSkipped?.Invoke();
            return true;
        }

        // ---------------------------------------------------------------- Service

        /// <summary>
        /// Lance la balle de service de ce personnage s'il est le serveur et en place : geste,
        /// bouton du téléphone ou clavier.
        /// </summary>
        /// <param name="strength">Vigueur du lancer, de 0 (bas) à 1 (haut).</param>
        public void RequestToss(int athleteIndex, float strength)
        {
            Athlete athlete = athletes[athleteIndex];
            if (athlete.Human && ReadyToToss(athlete))
            {
                StartToss(athlete, strength);
            }
        }

        /// <param name="strength">Vigueur du lancer, de 0 (bas) à 1 (haut) : elle règle la hauteur de la balle.</param>
        void StartToss(Athlete athlete, float strength)
        {
            strength = Mathf.Clamp01(strength);
            float towardNet = -athlete.Sign;

            ball = new BallState
            {
                Position = athlete.Position + new Vector3(0.25f * towardNet, config.tossReleaseHeight, 0.35f * towardNet),
                Velocity = new Vector3(0f, Mathf.Lerp(config.tossSpeedMin, config.tossSpeedMax, strength), 0f),
            };

            ballActive = true;
            ballDead = false;
            lastHitter = athlete;
            bounceCount = 0;
            launchTime = simTime;
            serveIdealTime = simTime + TimeToServeHeight(ball, out float apex);
            TossApexHeight = apex;
            athlete.TossTime = simTime;

            phase = Phase.Toss;
            phaseTime = simTime;
            TossStarted?.Invoke(athlete.Index);
        }

        /// <summary>
        /// Temps (s) que met la balle lancée pour redescendre à la hauteur de frappe du service :
        /// c'est l'instant idéal pour la frapper. Un lancer plus haut laisse donc plus de temps.
        /// Si elle ne monte pas jusque-là, l'instant idéal est son sommet.
        /// </summary>
        double TimeToServeHeight(BallState state, out float apex)
        {
            float time = 0f;
            apex = state.Position.y;
            while (time < 4f)
            {
                BallPhysics.Step(ref state, BallPhysics.TimeStep, ballSettings, court);
                time += BallPhysics.TimeStep;
                apex = Mathf.Max(apex, state.Position.y);
                if (state.Velocity.y <= 0f && state.Position.y <= config.serveContactHeight)
                {
                    break;
                }
            }

            return time;
        }

        /// <summary>Le serveur frappe la balle lancée vers le carré de service opposé.</summary>
        /// <param name="timing">Écart au timing idéal, de -1 à +1.</param>
        /// <param name="aimErrorDegrees">Erreur de visée aléatoire, en degrés (ordinateur).</param>
        void ServeBall(Athlete athlete, float speed, float power, float timing, float aimErrorDegrees, bool perfect)
        {
            int receiverSign = -athlete.Sign;
            float serviceHalf = court.ServiceHalfWidth > 0f ? court.ServiceHalfWidth : court.HalfWidth;

            // Un mauvais timing décale le service sur le côté et l'allonge.
            float depth = court.ServiceLine - config.serveDepthMargin + timing * timing * config.serveLongError;
            var target = new Vector3(
                serveBoxSide * serviceHalf * 0.5f + timing * config.serveAimSpread,
                0f,
                receiverSign * depth);

            float topspin = 600f * 2f * Mathf.PI / 60f;
            ShotSolution solution = ShotSolver.Solve(ball.Position, target, speed, topspin, config.serveNetMargin, ballSettings, court);

            if (aimErrorDegrees > 0f)
            {
                Vector3 horizontal = new Vector3(solution.Velocity.x, 0f, solution.Velocity.z);
                Vector3 pitchAxis = Vector3.Cross(Vector3.up, horizontal.normalized);
                float yaw = Range(-aimErrorDegrees, aimErrorDegrees);
                float pitch = Range(-aimErrorDegrees, aimErrorDegrees) * 0.7f;
                solution.Velocity = VectorMath.Rotate(VectorMath.Rotate(solution.Velocity, pitchAxis, pitch), Vector3.up, yaw);
                solution.Spin = VectorMath.Rotate(VectorMath.Rotate(solution.Spin, pitchAxis, pitch), Vector3.up, yaw);
            }

            ball.Velocity = solution.Velocity;
            ball.Spin = solution.Spin;
            athlete.LastShotSpeed = solution.Speed;
            athlete.SwingTime = simTime;
            athlete.SwingWasServe = true;
            athlete.SwingHit = true;
            athlete.SwingSide = athlete.HittingSide;

            isServe = true;
            rallyStartedByServe = true;
            phase = Phase.Rally;
            phaseTime = simTime;
            NoteSpeed(athlete, solution.Speed);
            OnBallHit(athlete);

            BallHit?.Invoke(new HitInfo
            {
                Athlete = athlete.Index,
                Team = athlete.Team,
                Human = athlete.Human,
                IsServe = true,
                Power = Mathf.Clamp01(power),
                Spin = 0f,
                Speed = solution.Speed,
                Point = ball.Position,
                Perfect = perfect,
            });
        }

        void ComputerServe()
        {
            AiLevel level = config.GetAiLevel(Difficulty);

            // Deuxième balle : plus lente et plus sûre.
            bool second = faultCount > 0;
            float speed = level.serveSpeed * (second ? 0.8f : 1f);
            float error = level.aimErrorDegrees * (second ? 0.12f : 0.4f);
            float power = Mathf.InverseLerp(config.serveSpeedMin, config.serveSpeedMax, speed);
            ServeBall(server, speed, power, Range(-0.3f, 0.3f), error, false);
        }

        void ServiceFault()
        {
            Athlete faulty = lastHitter;
            isServe = false;
            faultCount++;

            if (faultCount >= 2)
            {
                stats[faulty.Team].DoubleFaults++;
                AwardPoint(1 - faulty.Team, PointReason.DoubleFault);
                return;
            }

            Announce(MessageTone.Bad, "FAUTE", string.Empty, 1.1f);
            ServiceFaulted?.Invoke();
            ballDead = true;
            hasContact = false;
            secondServePending = true;
            phaseTime = simTime;
            StopTracking();
        }

        void StopTracking()
        {
            foreach (Athlete athlete in athletes)
            {
                athlete.Brain.StopTracking();
            }
        }

        // ---------------------------------------------------------------- Balle

        void StepBall()
        {
            if (!ballActive)
            {
                return;
            }

            float impactSpeed = Mathf.Max(0f, -ball.Velocity.y);
            BallEvent ballEvent = BallPhysics.Step(ref ball, BallPhysics.TimeStep, ballSettings, court);
            if (phase == Phase.Toss || ballDead)
            {
                // Balle déjà jouée : ses rebonds ne comptent plus, mais ils s'entendent encore.
                if (ballDead && ballEvent == BallEvent.Bounce && impactSpeed > 0.8f)
                {
                    Bounced?.Invoke(new BounceInfo { Point = ball.Position, ImpactSpeed = impactSpeed });
                }

                return;
            }

            if (ballEvent == BallEvent.Bounce)
            {
                OnBounce(impactSpeed);
            }
            else if (ballEvent == BallEvent.Net)
            {
                NetTouched?.Invoke(ball.Position);
                if (isServe)
                {
                    ServiceFault();
                }
                else
                {
                    stats[lastHitter.Team].Errors++;
                    AwardPoint(1 - lastHitter.Team, PointReason.Net);
                }
            }

            bool lost = Mathf.Abs(ball.Position.x) > 25f || Mathf.Abs(ball.Position.z) > 35f
                || simTime - launchTime > MaxFlightTime;
            if (lost && !ballDead)
            {
                if (isServe)
                {
                    ServiceFault();
                }
                else
                {
                    AwardPoint(1 - lastHitter.Team, PointReason.Other);
                }
            }
        }

        void OnBounce(float impactSpeed)
        {
            bounceCount++;
            int receiverTeam = 1 - lastHitter.Team;
            int receiverSign = receiverTeam == 0 ? -1 : 1;
            var bounce = new BounceInfo
            {
                Point = ball.Position,
                ImpactSpeed = impactSpeed,
                Live = true,
                First = bounceCount == 1,
                IsServe = isServe,
                Team = lastHitter.Team,
            };

            if (bounceCount == 1)
            {
                bool wasServe = isServe;
                bool inside = wasServe
                    ? court.IsInServiceBox(ball.Position.x, ball.Position.z, receiverSign, serveBoxSide)
                    : ball.Position.z * receiverSign > 0f && court.IsInside(ball.Position.x, ball.Position.z);

                bounce.Inside = inside;
                Bounced?.Invoke(bounce);

                if (inside)
                {
                    isServe = false;
                    return;
                }

                if (wasServe)
                {
                    ServiceFault();
                    return;
                }

                stats[lastHitter.Team].Errors++;
                AwardPoint(receiverTeam, PointReason.Out);
            }
            else
            {
                // Deuxième rebond : le camp qui devait jouer la balle perd le point.
                Bounced?.Invoke(bounce);
                AwardPoint(lastHitter.Team, PointReason.DoubleBounce);
            }
        }

        void AwardPoint(int winner, PointReason reason)
        {
            int serverTeam = score.Server;
            bool untouched = reason == PointReason.DoubleBounce;
            bool ace = untouched && rallyShots == 1 && rallyStartedByServe;

            stats[winner].Points++;
            if (ace)
            {
                stats[winner].Aces++;
            }
            else if (untouched)
            {
                stats[winner].Winners++;
            }

            ScoreEvent scoreEvent = score.PointWonBy(winner);
            if (scoreEvent != ScoreEvent.Point)
            {
                // Le jeu de service de ce camp est fini : son prochain serveur sera l'autre partenaire.
                serviceGames[serverTeam]++;
            }

            LongestRally = Mathf.Max(LongestRally, rallyShots);
            faultCount = 0;
            isServe = false;
            ballDead = true;
            hasContact = false;
            striker = null;
            secondServePending = false;
            phase = Phase.PointOver;
            phaseTime = simTime;
            pause = scoreEvent == ScoreEvent.Point ? config.pointPause
                : (scoreEvent == ScoreEvent.Game ? config.pointPause + GamePauseExtra : 1.6f);

            foreach (Athlete athlete in athletes)
            {
                athlete.Brain.StopTracking();
                athlete.Target = HomePosition(athlete);
            }

            AnnouncePoint(winner, reason, scoreEvent, ace);
            PointEnded?.Invoke(new PointInfo
            {
                WinnerTeam = winner,
                Result = scoreEvent,
                Reason = reason,
                RallyShots = rallyShots,
                Ace = ace,
                Winner = untouched && !ace,
                ServerTeam = serverTeam,
            });
        }

        /// <summary>
        /// Annonces de fin de point, les plus courtes possible : ce qui s'est passé si ce n'est pas
        /// évident (dehors, filet, double faute, ace), puis le jeu, le set, l'égalité ou l'avantage.
        /// </summary>
        void AnnouncePoint(int winner, PointReason reason, ScoreEvent scoreEvent, bool ace)
        {
            switch (reason)
            {
                case PointReason.Out:
                    Announce(MessageTone.Bad, "DEHORS", string.Empty, 1f);
                    break;
                case PointReason.Net:
                    Announce(MessageTone.Bad, "FILET", string.Empty, 1f);
                    break;
                case PointReason.DoubleFault:
                    Announce(MessageTone.Bad, "DOUBLE FAUTE", string.Empty, 1.1f);
                    break;
                default:
                    if (ace)
                    {
                        Announce(MessageTone.Good, "ACE", string.Empty, 1.1f, winner);
                    }

                    break;
            }

            if (scoreEvent == ScoreEvent.Set)
            {
                Announce(MessageTone.Accent, "JEU, SET ET MATCH", TeamNames[winner], 4f, winner, true);
            }
            else if (scoreEvent == ScoreEvent.Game)
            {
                Announce(MessageTone.Accent, "JEU", TeamNames[winner], 1.8f, winner);
            }
            else if (score.IsDeuce)
            {
                Announce(MessageTone.Neutral, "ÉGALITÉ", string.Empty, 1.2f);
            }
            else if (score.Advantage >= 0)
            {
                Announce(MessageTone.Neutral, "AVANTAGE", TeamNames[score.Advantage], 1.3f, score.Advantage);
            }
        }

        void NoteSpeed(Athlete athlete, float speed)
        {
            TeamStats team = stats[athlete.Team];
            team.FastestShot = Mathf.Max(team.FastestShot, speed);
        }

        /// <summary>La balle vient d'être frappée par ce personnage : le camp d'en face se prépare à la jouer.</summary>
        void OnBallHit(Athlete hitter)
        {
            lastHitter = hitter;
            bounceCount = 0;
            launchTime = simTime;
            rallyShots++;
            if (!isServe && rallyShots == 1)
            {
                rallyStartedByServe = false;
            }

            int receiverTeam = 1 - hitter.Team;
            hasContact = PredictContact(receiverTeam, out contactPoint, out double delay);
            contactTime = simTime + delay;

            // Une balle rapide laisse moins de marge à celui qui la reçoit.
            float launchSpeed = ball.Velocity.magnitude;
            contactPressure = isServe
                ? Mathf.InverseLerp(config.serveSpeedMin, config.serveSpeedMax, launchSpeed)
                : Mathf.InverseLerp(config.shotSpeedMin, config.shotSpeedMax, launchSpeed);
            contactWindow = config.timingWindow * Mathf.Lerp(1f, config.fastBallWindowFactor, contactPressure);

            // Le camp qui vient de frapper se replace.
            foreach (Athlete athlete in teams[hitter.Team])
            {
                athlete.Brain.StopTracking();
                athlete.Target = HomePosition(athlete);
            }

            Athlete[] receiving = teams[receiverTeam];
            if (!hasContact)
            {
                // Balle annoncée dans le filet ou dehors : on la laisse passer.
                striker = null;
                foreach (Athlete athlete in receiving)
                {
                    athlete.Brain.StopTracking();
                    if (!isServe)
                    {
                        athlete.Target = HomePosition(athlete);
                    }
                }

                return;
            }

            striker = ChooseStriker(receiving);
            foreach (Athlete athlete in receiving)
            {
                if (athlete != striker)
                {
                    // Le partenaire couvre l'autre moitié.
                    athlete.Brain.StopTracking();
                    if (Mathf.Abs(contactPoint.x) > 0.5f)
                    {
                        athlete.HomeX = HomeHalf(-Mathf.Sign(contactPoint.x));
                    }

                    athlete.Target = HomePosition(athlete);
                }
            }

            // Il se place à côté de la balle, du côté le plus proche de lui, un peu derrière elle.
            striker.HittingSide = contactPoint.x >= striker.Position.x ? 1f : -1f;
            striker.HomeX = HomeHalf(Mathf.Abs(contactPoint.x) > 0.5f ? Mathf.Sign(contactPoint.x) : Mathf.Sign(striker.HomeX));
            striker.Target = new Vector3(
                contactPoint.x - striker.HittingSide * config.playerSideOffset,
                0f,
                striker.Sign * Mathf.Max(striker.Sign * contactPoint.z + 0.25f, 1.5f));
            striker.ReactTime = simTime + (isServe ? 0.0 : config.playerReactionDelay);
            striker.Brain.SetPosition(striker.Position);
            striker.Brain.OnIncoming(contactPoint, contactTime, simTime, config.GetAiLevel(Difficulty));
        }

        /// <summary>En double, la balle revient au relanceur désigné sur un service, sinon au plus proche.</summary>
        Athlete ChooseStriker(Athlete[] receiving)
        {
            if (receiving.Length == 1)
            {
                return receiving[0];
            }

            if (isServe && receiver != null && receiver.Team == receiving[0].Team)
            {
                return receiver;
            }

            Athlete best = receiving[0];
            float bestDistance = float.MaxValue;
            foreach (Athlete athlete in receiving)
            {
                float dx = contactPoint.x - athlete.Position.x;
                float dz = contactPoint.z - athlete.Position.z;
                float distance = dx * dx + 0.25f * dz * dz;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = athlete;
                }
            }

            return best;
        }

        /// <summary>
        /// Prédit où et quand le camp qui reçoit doit frapper : après un premier rebond valable dans
        /// son camp (dans le carré de service s'il s'agit d'un service), quand la balle redescend à
        /// la hauteur de frappe. Renvoie false si la balle n'est pas jouable.
        /// </summary>
        bool PredictContact(int receiverTeam, out Vector3 point, out double delay)
        {
            point = default;
            delay = 0.0;
            BallState state = ball;
            float time = 0f;
            bool bounced = false;
            int sign = receiverTeam == 0 ? -1 : 1;

            while (time < MaxFlightTime)
            {
                BallEvent ballEvent = BallPhysics.Step(ref state, BallPhysics.TimeStep, ballSettings, court);
                time += BallPhysics.TimeStep;

                if (ballEvent == BallEvent.Net)
                {
                    return false;
                }

                if (ballEvent == BallEvent.Bounce)
                {
                    bool inside = isServe
                        ? court.IsInServiceBox(state.Position.x, state.Position.z, sign, serveBoxSide)
                        : state.Position.z * sign > 0f && court.IsInside(state.Position.x, state.Position.z);
                    if (bounced || !inside)
                    {
                        return false;
                    }

                    bounced = true;
                }
                else if (bounced)
                {
                    // La balle redescend sous la hauteur de frappe. Si son sommet était déjà plus bas,
                    // cette condition est vraie dès le sommet.
                    bool comfortable = state.Velocity.y <= 0f && state.Position.y <= config.contactHeight;

                    // Balle longue : on la prend plus tôt plutôt que de reculer trop loin. Si elle est
                    // encore au-dessus de la tête, il recule un peu plus et la laisse redescendre.
                    float depth = Mathf.Abs(state.Position.z) - court.HalfLength;
                    bool tooDeep = depth >= config.contactMaxDepth
                        && (state.Position.y <= config.contactMaxHeight || depth >= config.contactRetreatDepth);

                    if (comfortable || tooDeep)
                    {
                        point = state.Position;
                        delay = time;
                        return true;
                    }
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- Déplacements

        void StepAthletes(float deltaTime)
        {
            AiLevel level = config.GetAiLevel(Difficulty);
            foreach (Athlete athlete in athletes)
            {
                // Pendant l'échange, on court vers la balle à pleine vitesse mais on se replace moins vite.
                bool chasing = hasContact && !ballDead && athlete == striker;
                float pace = phase == Phase.Rally && !chasing ? config.playerRecoverFactor : 1f;
                if (chasing && isServe)
                {
                    pace = config.returnSpeedFactor;
                }
                if (athlete.Human)
                {
                    // Le placement du joueur est automatique : il ne gère que son geste. Il lui faut
                    // un court instant pour lire la balle avant de partir.
                    if (simTime >= athlete.ReactTime)
                    {
                        athlete.Position = Vector3.MoveTowards(athlete.Position, athlete.Target,
                            config.playerMoveSpeed * pace * deltaTime);
                    }

                    continue;
                }

                OpponentAi brain = athlete.Brain;
                brain.SetPosition(athlete.Position);
                brain.Move(simTime, deltaTime, athlete.Target, config.playerMoveSpeed * pace, config.playerSideOffset, level);
                athlete.Position = brain.Position;
                if (brain.IsTracking)
                {
                    athlete.HittingSide = brain.HittingSide;
                }
            }
        }

        /// <summary>Vrai si ce personnage est assez près du point de frappe pour jouer la balle.</summary>
        bool CanReach(Athlete athlete)
        {
            Vector3 hand = athlete.Position + new Vector3(athlete.HittingSide * config.playerSideOffset, 0f, 0f);
            float dx = hand.x - contactPoint.x;
            float dz = hand.z - contactPoint.z;
            return dx * dx + dz * dz <= config.playerReach * config.playerReach;
        }

        /// <summary>
        /// Vrai si la balle est encore assez près du point de frappe : sur une balle rapide, un geste
        /// trop en avance ou trop en retard la trouve déjà loin.
        /// </summary>
        bool BallWithinSwing()
        {
            float dx = ball.Position.x - contactPoint.x;
            float dz = ball.Position.z - contactPoint.z;
            return dx * dx + dz * dz <= config.swingBallTolerance * config.swingBallTolerance;
        }

        // ---------------------------------------------------------------- Gestes des joueurs

        /// <summary>Un joueur vient de faire un geste de frappe.</summary>
        public void Swing(int athleteIndex, SwingEvent swing)
        {
            Athlete athlete = athletes[athleteIndex];
            if (!athlete.Human)
            {
                return;
            }

            switch (phase)
            {
                case Phase.PointOver:
                    // Seul un vrai joueur passe la célébration : en démonstration, elle va au bout.
                    if (athlete.Bot == null)
                    {
                        SkipPause();
                    }

                    return;

                case Phase.Toss:
                    if (athlete == server)
                    {
                        HumanServe(athlete, swing);
                    }

                    return;

                case Phase.PreServe:
                    if (athlete == server && simTime - phaseTime > 0.5)
                    {
                        MarkSwing(athlete, swing, false);
                        Whiffed?.Invoke(athlete.Index, "Lance d'abord la balle : bouton du téléphone, ou lève-le d'un coup.");
                    }

                    return;

                case Phase.Rally:
                    HumanRallyShot(athlete, swing);
                    return;
            }
        }

        /// <summary>Côté (en x, dans le monde) d'un geste : la droite d'un joueur dépend du camp où il joue.</summary>
        static float WorldSide(Athlete athlete, SwingEvent swing)
        {
            float local = (swing.Side == SwingSide.Forehand ? 1f : -1f) * (athlete.Handedness == Handedness.Right ? 1f : -1f);
            return local * -athlete.Sign;
        }

        void MarkSwing(Athlete athlete, SwingEvent swing, bool hit)
        {
            athlete.SwingTime = simTime;
            athlete.SwingWasServe = false;
            athlete.SwingHit = hit;
            athlete.SwingSide = WorldSide(athlete, swing);
        }

        void HumanServe(Athlete athlete, SwingEvent swing)
        {
            double swingTime = simTime - swing.AgeSeconds;
            float timing = (float)(swingTime - serveIdealTime);
            if (Mathf.Abs(timing) > config.serveTimingWindow)
            {
                Whiff(athlete, swing, timing);
                return;
            }

            RecordHit(athlete, swing, timing, config.serveTimingWindow, true);
            float power = Mathf.Clamp01(swing.Power);
            float speed = Mathf.Lerp(config.serveSpeedMin, config.serveSpeedMax, power);
            ServeBall(athlete, speed, power, athlete.LastHitTimingNormalized, 0f, Mathf.Abs(timing) < PerfectTiming);
        }

        void HumanRallyShot(Athlete athlete, SwingEvent swing)
        {
            if (!ballActive || ballDead || lastHitter.Team == athlete.Team || !hasContact)
            {
                MarkSwing(athlete, swing, false);
                Whiffed?.Invoke(athlete.Index, "Pas de balle à jouer.");
                return;
            }

            if (athlete != striker)
            {
                MarkSwing(athlete, swing, false);
                Whiffed?.Invoke(athlete.Index, "Cette balle est pour ton partenaire.");
                return;
            }

            double swingTime = simTime - swing.AgeSeconds;
            float timing = (float)(swingTime - contactTime);
            if (Mathf.Abs(timing) > contactWindow || !BallWithinSwing())
            {
                Whiff(athlete, swing, timing);
                return;
            }

            if (!CanReach(athlete))
            {
                MarkSwing(athlete, swing, false);
                Whiffed?.Invoke(athlete.Index, "Balle hors de portée.");
                return;
            }

            RecordHit(athlete, swing, timing, config.timingWindow, false);
            isServe = false;
            ApplyHumanShot(athlete, swing);
            MarkSwing(athlete, swing, true);
            athlete.SwingSide = athlete.HittingSide;
            NoteSpeed(athlete, athlete.LastShotSpeed);
            OnBallHit(athlete);
            BallHit?.Invoke(new HitInfo
            {
                Athlete = athlete.Index,
                Team = athlete.Team,
                Human = true,
                Power = Mathf.Clamp01(swing.Power),
                Spin = swing.Spin,
                Speed = athlete.LastShotSpeed,
                Point = ball.Position,
                Perfect = Mathf.Abs(timing) < PerfectTiming,
            });
        }

        void Whiff(Athlete athlete, SwingEvent swing, float timing)
        {
            MarkSwing(athlete, swing, false);
            Whiffed?.Invoke(athlete.Index, (timing < 0f ? "Trop tôt de " : "Trop tard de ")
                + Mathf.RoundToInt(Mathf.Abs(timing) * 1000f) + " ms.");
        }

        void RecordHit(Athlete athlete, SwingEvent swing, float timing, float window, bool serve)
        {
            athlete.LastSwing = swing;
            athlete.LastHitSwingId = swing.Id;
            athlete.LastHitTime = simTime;
            athlete.LastHitTimingNormalized = Mathf.Clamp(timing / window, -1f, 1f);
            athlete.LastTimingSeconds = timing;
            athlete.LastTimingWindow = window;
            athlete.LastHitWasServe = serve;
            athlete.HasLastHit = true;
        }

        /// <summary>La fin du geste a précisé l'effet (slice) : la trajectoire est recalculée en vol.</summary>
        public void RefineSwing(int athleteIndex, SwingEvent swing)
        {
            Athlete athlete = athletes[athleteIndex];
            bool stillFlying = phase == Phase.Rally && ballActive && !ballDead && lastHitter == athlete
                && bounceCount == 0 && !athlete.LastHitWasServe;
            if (!athlete.Human || !stillFlying || swing.Id != athlete.LastHitSwingId
                || simTime - athlete.LastHitTime > RefineWindow || ball.Position.z * athlete.Sign < 0.5f)
            {
                return;
            }

            athlete.LastSwing = swing;
            ApplyHumanShot(athlete, swing);

            // La trajectoire a changé : le camp d'en face relit la balle, sans compter une frappe de plus.
            rallyShots--;
            OnBallHit(athlete);
            ShotRefined?.Invoke(swing.Spin);
        }

        void ApplyHumanShot(Athlete athlete, SwingEvent swing)
        {
            float widthScale = court.HalfWidth / Mathf.Max(config.courtWidth * 0.5f, 0.1f);
            ShotPlanner.Plan plan = ShotPlanner.Build(swing, athlete.LastHitTimingNormalized, -athlete.Sign, config,
                athlete.Handedness, widthScale);
            ShotSolution solution = ShotSolver.Solve(ball.Position, plan.Target, plan.Speed, plan.SpinRate,
                plan.NetMargin, ballSettings, court, plan.MaxApex);
            ball.Velocity = solution.Velocity;
            ball.Spin = solution.Spin;
            athlete.LastShotSpeed = solution.Speed;
        }

        // ---------------------------------------------------------------- Joueur automatique

        /// <summary>
        /// Joueurs automatiques : ils servent et frappent tout seuls, avec un timing, une puissance et
        /// un effet tirés au hasard. Servent à la démonstration et aux parties simulées.
        /// </summary>
        void StepBots()
        {
            foreach (Athlete athlete in athletes)
            {
                BotProfile bot = athlete.Bot;
                if (bot == null || !athlete.Human)
                {
                    continue;
                }

                if (ReadyToToss(athlete) && simTime - phaseTime >= 1.0)
                {
                    StartToss(athlete, Range(0f, 1f));
                    athlete.BotPlanned = false;
                    athlete.BotSwung = false;
                    continue;
                }

                bool serving = phase == Phase.Toss && athlete == server;
                bool rallying = phase == Phase.Rally && ballActive && !ballDead && hasContact && athlete == striker;
                if (!serving && !rallying)
                {
                    athlete.BotPlanned = false;
                    athlete.BotSwung = false;
                    continue;
                }

                if (athlete.BotSwung)
                {
                    // Un seul geste par balle, comme un joueur : raté, c'est raté.
                    continue;
                }

                double ideal = serving ? serveIdealTime : contactTime;
                float window = serving ? config.serveTimingWindow : config.timingWindow;
                if (!athlete.BotPlanned)
                {
                    // Timing le plus souvent bon, parfois franchement décalé, comme un vrai joueur.
                    athlete.BotPlanned = true;
                    athlete.BotOffset = (Range(-1f, 1f) + Range(-1f, 1f)) * 0.5f * bot.TimingSpread * window;
                    if (!serving && bot.AimAway > 0f && Range(0f, 1f) < bot.AimAway)
                    {
                        // Il vise le côté libre : tôt pour croiser, tard pour jouer long de ligne.
                        // La balle part du côté (en x) « signe du timing × côté où il tient sa raquette ».
                        float away = 0f;
                        foreach (Athlete opponent in Opponents(athlete))
                        {
                            away -= opponent.Position.x;
                        }

                        if (Mathf.Abs(away) > 0.3f)
                        {
                            float direction = Mathf.Sign(away) * athlete.HittingSide;
                            athlete.BotOffset = direction * bot.AimDepth * window + athlete.BotOffset * 0.6f;
                        }
                    }
                }

                if (simTime < ideal + athlete.BotOffset)
                {
                    continue;
                }

                athlete.BotPlanned = false;
                athlete.BotSwung = true;
                bool rightHanded = athlete.Handedness == Handedness.Right;
                float localSide = athlete.HittingSide * -athlete.Sign;
                float spin = 0f;
                if (!serving && bot.UseSpin)
                {
                    int pick = random.Next(4);
                    spin = pick == 0 ? -0.9f : (pick == 3 ? 0.9f : 0f);
                }

                Swing(athlete.Index, new SwingEvent
                {
                    Id = botSwingId--,
                    Source = SwingSource.KeyboardMouse,
                    Side = (localSide > 0f) == rightHanded ? SwingSide.Forehand : SwingSide.Backhand,
                    Power = Range(bot.PowerMin, bot.PowerMax),
                    Spin = spin,
                    PeakTimeSeconds = simTime,
                    AgeSeconds = 0f,
                });
            }
        }

        // ---------------------------------------------------------------- Ordinateur

        void StepComputerShots()
        {
            bool ballToPlay = phase == Phase.Rally && ballActive && !ballDead && hasContact && bounceCount == 1
                && striker != null && !striker.Human;
            if (!ballToPlay || simTime < contactTime)
            {
                return;
            }

            // Une seule tentative par balle : s'il n'y arrive pas, la balle rebondit une seconde fois.
            hasContact = false;
            Athlete athlete = striker;
            if (!CanReach(athlete))
            {
                return;
            }

            AiLevel level = config.GetAiLevel(Difficulty);
            if (Range(0f, 1f) < level.fastBallMissRate * contactPressure * contactPressure)
            {
                // Débordé par la vitesse de la balle : il fait le geste et la manque.
                athlete.SwingTime = simTime;
                athlete.SwingWasServe = false;
                athlete.SwingHit = false;
                athlete.SwingSide = athlete.HittingSide;
                Whiffed?.Invoke(athlete.Index, string.Empty);
                return;
            }

            Athlete[] opponents = Opponents(athlete);
            for (int i = 0; i < opponents.Length; i++)
            {
                opponentBuffer[i] = opponents[i].Position;
            }

            bool stretched = athlete.Brain.IsStretched(simTime, config.playerSideOffset, level);
            AiShot shot = athlete.Brain.ChooseShot(ball.Position, opponentBuffer, opponents.Length, stretched, level,
                config, ballSettings, court);
            ball.Velocity = shot.Solution.Velocity;
            ball.Spin = shot.Solution.Spin;
            athlete.LastShotSpeed = shot.Solution.Speed;
            athlete.SwingTime = simTime;
            athlete.SwingWasServe = false;
            athlete.SwingHit = true;
            athlete.SwingSide = athlete.HittingSide;
            isServe = false;
            NoteSpeed(athlete, shot.Solution.Speed);
            OnBallHit(athlete);
            BallHit?.Invoke(new HitInfo
            {
                Athlete = athlete.Index,
                Team = athlete.Team,
                Human = false,
                Power = Mathf.InverseLerp(config.shotSpeedMin, config.shotSpeedMax, shot.Solution.Speed),
                Spin = SpinSign(shot.Solution),
                Speed = shot.Solution.Speed,
                Point = ball.Position,
            });
        }

        /// <summary>Effet d'une trajectoire, de -1 (slice) à +1 (lift), d'après le sens de rotation de la balle.</summary>
        float SpinSign(ShotSolution solution)
        {
            var horizontal = new Vector3(solution.Velocity.x, 0f, solution.Velocity.z);
            if (horizontal.sqrMagnitude < 1e-4f)
            {
                return 0f;
            }

            // Une balle liftée tourne autour de l'axe « haut × direction ».
            float rate = Vector3.Dot(solution.Spin, Vector3.Cross(Vector3.up, horizontal.normalized));
            float full = Mathf.Max(config.liftRpmMax, 1f) * 2f * Mathf.PI / 60f;
            return Mathf.Clamp(rate / full, -1f, 1f);
        }

        // ---------------------------------------------------------------- Annonces

        void Announce(MessageTone tone, string title, string subtitle, float duration, int side = -1, bool persistent = false)
        {
            Announced?.Invoke(new Announcement
            {
                Title = title,
                Subtitle = subtitle,
                Tone = tone,
                Duration = duration,
                Side = side,
                Persistent = persistent,
            });
        }
    }
}
