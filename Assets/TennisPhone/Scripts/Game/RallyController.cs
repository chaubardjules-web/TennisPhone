using UnityEngine;

namespace TennisPhone
{
    /// <summary>Écran du jeu.</summary>
    public enum GameScreen
    {
        /// <summary>Accueil : choix du nombre de joueurs, connexion des téléphones.</summary>
        Menu,

        /// <summary>Le match se joue.</summary>
        Match,

        /// <summary>Le set est fini : résultat et chiffres du match.</summary>
        Results,
    }

    /// <summary>
    /// Chef d'orchestre du jeu : accueil, match, résultat. Crée le match (MatchEngine) selon le mode
    /// choisi, lui transmet les gestes de chaque joueur (téléphone ou clavier), gère la pause, le
    /// niveau de l'ordinateur et le retour à l'accueil.
    /// Ne dessine rien : l'affichage (MatchVisuals), les écrans (RallyHud), le son (SoundPlayer) et
    /// les téléphones (PhoneRemote) lisent son état et s'abonnent à ses événements.
    /// Derrière l'accueil, l'ordinateur joue contre lui-même.
    /// </summary>
    [RequireComponent(typeof(RacketInput))]
    public sealed class RallyController : MonoBehaviour
    {
        public const int MaxPlayers = PhoneLink.MaxSlots;

        /// <summary>Un téléphone qui ne donne plus de nouvelles depuis ce délai (s) laisse sa place à l'ordinateur.</summary>
        const float SeatGraceSeconds = 4f;

        /// <summary>Durée (s) d'appui sur Échap, à l'accueil, pour quitter le jeu.</summary>
        const float QuitHoldSeconds = 1f;

        float quitHold;

        const float ResultsDelay = 2.4f;

        PhoneLink link;
        GameplayConfig config;
        MatchEngine engine;
        readonly RacketInput[] inputs = new RacketInput[MaxPlayers];
        readonly float[] lastSeen = { -100f, -100f, -100f, -100f };
        readonly string[] playerNames = new string[MaxPlayers];
        readonly System.Action<SwingEvent>[] swingHandlers = new System.Action<SwingEvent>[MaxPlayers];
        readonly System.Action<SwingEvent>[] refineHandlers = new System.Action<SwingEvent>[MaxPlayers];
        readonly System.Action<float>[] tossHandlers = new System.Action<float>[MaxPlayers];

        GameScreen screen = GameScreen.Menu;
        MatchMode mode = MatchMode.Solo;
        AiDifficulty difficulty;
        int gamesToWin;
        bool paused;
        bool demo;
        float setOverTime = -1f;
        int viewCount = 1;
        float hitStop;

        // --- Événements pour l'affichage, le son et les téléphones ---

        /// <summary>Un nouveau match vient d'être créé (accueil compris) : personnages et vues sont à refaire.</summary>
        public event System.Action MatchCreated;

        /// <summary>L'écran vient de changer (accueil, match, résultat).</summary>
        public event System.Action ScreenChanged;

        /// <summary>Le nombre de vues à l'écran vient de changer (écran entier ou scindé).</summary>
        public event System.Action ViewsChanged;

        /// <summary>Une frappe (service compris) vient de toucher la balle.</summary>
        public event System.Action<HitInfo> BallHit;

        /// <summary>L'effet de la dernière frappe vient d'être précisé (slice) : nouvel effet, de -1 à +1.</summary>
        public event System.Action<float> ShotRefined;

        public event System.Action<BounceInfo> Bounced;

        /// <summary>La balle vient de toucher le filet, à cette position.</summary>
        public event System.Action<Vector3> NetTouched;

        /// <summary>Ce personnage a fait un geste sans toucher de balle ; le texte dit pourquoi.</summary>
        public event System.Action<int, string> Whiffed;

        /// <summary>Ce personnage vient de lancer la balle de service.</summary>
        public event System.Action<int> TossStarted;

        /// <summary>Les joueurs se replacent pour un service : la balle précédente disparaît.</summary>
        public event System.Action ServePrepared;

        /// <summary>Première faute de service : une deuxième balle suit.</summary>
        public event System.Action ServiceFaulted;

        public event System.Action<PointInfo> PointEnded;

        /// <summary>Une annonce brève à afficher balle morte (faute, jeu, set).</summary>
        public event System.Action<Announcement> Announced;

        /// <summary>La pause après le point vient d'être écourtée par un joueur.</summary>
        public event System.Action PauseSkipped;

        // --- État lu par l'affichage ---

        public GameplayConfig Config => config;

        /// <summary>Le match en cours (derrière l'accueil : la démonstration).</summary>
        public MatchEngine Engine => engine;

        public GameScreen Screen => screen;

        /// <summary>Mode choisi à l'accueil.</summary>
        public MatchMode Mode => mode;

        public PhoneLink Link => link;

        /// <summary>Nombre de joueurs du mode choisi : 1, 2 ou 4.</summary>
        public int PlayerCount => PlayersOf(mode);

        /// <summary>Nombre de vues à l'écran : 1 (écran entier) ou 2 (écran scindé, une par camp).</summary>
        public int ViewCount => viewCount;

        /// <summary>Niveau de l'ordinateur.</summary>
        public AiDifficulty Difficulty
        {
            get => difficulty;
            set
            {
                difficulty = value;
                if (engine != null)
                {
                    engine.Difficulty = value;
                }
            }
        }

        /// <summary>Longueurs de match proposées à l'accueil : nombre de jeux à gagner.</summary>
        public static readonly int[] MatchLengths = { 1, 2, 3, 6 };

        /// <summary>Nombre de jeux à gagner pour remporter le match (choisi à l'accueil).</summary>
        public int GamesToWin
        {
            get => gamesToWin;
            set
            {
                gamesToWin = Mathf.Max(1, value);
                if (engine != null)
                {
                    engine.GamesToWin = gamesToWin;
                }

                PlayerPrefs.SetInt("match.jeux", gamesToWin);
            }
        }

        /// <summary>Passe à la longueur de match suivante : 1, 2, 3 ou 6 jeux gagnants.</summary>
        public void CycleGames()
        {
            int index = System.Array.IndexOf(MatchLengths, gamesToWin);
            GamesToWin = MatchLengths[(index + 1) % MatchLengths.Length];
        }

        /// <summary>
        /// Vrai tant que l'accueil montre les codes à scanner. Ils restent rangés tant que personne
        /// ne les demande (touche Q, clic sur « Inviter », bouton d'un téléphone).
        /// </summary>
        public bool JoinVisible { get; private set; }

        /// <summary>Montre ou range les codes à scanner de l'accueil.</summary>
        float compactTimer;

        /// <summary>À l'accueil, une place vide reste réservée ce temps à son joueur, en secondes.</summary>
        const float LobbySeatReserve = 4f;

        /// <summary>Pendant un match, une place vide reste réservée ce temps à son joueur, en secondes.</summary>
        const float MatchSeatReserve = 20f;

        public void ToggleJoin()
        {
            JoinVisible = !JoinVisible && screen == GameScreen.Menu;
            if (JoinVisible)
            {
                // Windows éteint son point d'accès quand personne n'y est connecté : on le rallume
                // au moment où quelqu'un veut rejoindre la partie.
                PhoneLink.EnsureAccessPoint();
            }
        }

        /// <summary>Mode démonstration : le jeu fait les gestes à la place des joueurs (touche T).</summary>
        public bool Demo
        {
            get => demo;
            set
            {
                demo = value;
                RefreshSeats();
            }
        }

        /// <summary>Match en pause : la balle et les joueurs sont figés, les gestes ignorés (touche P).</summary>
        public bool Paused
        {
            get => paused;
            set => paused = value && screen == GameScreen.Match;
        }

        /// <summary>Vrai tant que les annonces et les sons du match doivent rester discrets (accueil).</summary>
        public bool Attract => screen == GameScreen.Menu;

        // ---------------------------------------------------------------- Ouverture du match

        /// <summary>Durée du survol d'ouverture, en secondes.</summary>
        public const float IntroDuration = 12.2f;

        /// <summary>Faux pour lancer les matchs sans survol d'ouverture (essai automatique).</summary>
        public static bool IntroEnabled = true;

        float introTime = -1f;

        /// <summary>Vrai pendant le survol d'ouverture : le match attend, la caméra vole au-dessus du stade.</summary>
        public bool IntroActive => introTime >= 0f;

        /// <summary>Secondes écoulées depuis le début du survol d'ouverture.</summary>
        public float IntroTime => Mathf.Max(0f, introTime);

        /// <summary>Le survol d'ouverture vient de finir (ou d'être passé) : le match commence.</summary>
        public event System.Action IntroEnded;

        void EndIntro()
        {
            if (introTime < 0f)
            {
                return;
            }

            introTime = -1f;
            IntroEnded?.Invoke();
        }

        public static int PlayersOf(MatchMode mode)
        {
            return mode == MatchMode.Doubles ? 4 : (mode == MatchMode.Duel ? 2 : 1);
        }

        /// <summary>Personnage piloté par le téléphone de cette place dans ce mode, ou -1.</summary>
        public static int AthleteOfSlot(MatchMode mode, int slot)
        {
            if (slot < 0 || slot >= PlayersOf(mode))
            {
                return -1;
            }

            // En double, les joueurs 1 et 2 font équipe contre les joueurs 3 et 4.
            return mode == MatchMode.Doubles ? (slot % 2) * 2 + slot / 2 : slot;
        }

        /// <summary>Place du téléphone qui pilote ce personnage dans ce mode, ou -1.</summary>
        public static int SlotOfAthlete(MatchMode mode, int athlete)
        {
            int players = PlayersOf(mode);
            for (int slot = 0; slot < players; slot++)
            {
                if (AthleteOfSlot(mode, slot) == athlete)
                {
                    return slot;
                }
            }

            return -1;
        }

        /// <summary>Camp (0 ou 1) du joueur de cette place dans ce mode.</summary>
        public static int TeamOfSlot(MatchMode mode, int slot)
        {
            int athlete = AthleteOfSlot(mode, slot);
            return athlete < 0 ? -1 : athlete % 2;
        }

        /// <summary>Personnage de cette place dans le match en cours, ou null.</summary>
        public Athlete AthleteOf(int slot)
        {
            if (engine == null || screen == GameScreen.Menu)
            {
                return null;
            }

            int index = AthleteOfSlot(engine.Mode, slot);
            return index >= 0 && index < engine.Athletes.Length ? engine.Athletes[index] : null;
        }

        /// <summary>Entrée « raquette » du joueur de cette place.</summary>
        public RacketInput InputOf(int slot)
        {
            return slot >= 0 && slot < MaxPlayers ? inputs[slot] : null;
        }

        /// <summary>Vrai si le téléphone de cette place est connecté.</summary>
        public bool PhoneConnected(int slot)
        {
            return link != null && link.IsConnected(slot);
        }

        /// <summary>Vrai si quelqu'un pilote cette place : un téléphone, ou le clavier pour le joueur 1.</summary>
        public bool SeatTaken(int slot)
        {
            // En démonstration, toutes les places du mode sont prises : le jeu fait les gestes de chacun.
            return slot == 0 || demo || Time.unscaledTime - lastSeen[slot] < SeatGraceSeconds;
        }

        /// <summary>Un joueur a choisi un autre personnage.</summary>
        public event System.Action LooksChanged;

        readonly int[] slotSkins = { 0, 1, 2, 3 };

        /// <summary>Rang, dans la bibliothèque, du personnage choisi par le joueur de cette place.</summary>
        public int SkinOfSlot(int slot)
        {
            return slot >= 0 && slot < MaxPlayers ? slotSkins[slot] : 0;
        }

        /// <summary>Choisit le personnage du joueur de cette place.</summary>
        public void SetSkin(int slot, int skin)
        {
            if (slot < 0 || slot >= MaxPlayers)
            {
                return;
            }

            skin = ((skin % SkinLibrary.Count) + SkinLibrary.Count) % SkinLibrary.Count;
            if (slotSkins[slot] != skin)
            {
                slotSkins[slot] = skin;
                LooksChanged?.Invoke();
                RefreshSeats();
            }
        }

        /// <summary>
        /// Personnage d'un joueur du match : celui choisi par son joueur ; pour l'ordinateur, un
        /// personnage de la bibliothèque qu'aucun joueur n'a pris.
        /// </summary>
        public int SkinOfAthlete(Athlete athlete)
        {
            return SkinFor(athlete.Index, athlete.Human);
        }

        /// <summary>Vrai si quelqu'un (téléphone, clavier) tient la place de ce personnage, dans le mode choisi.</summary>
        public bool SeatHuman(int athleteIndex)
        {
            int slot = SlotOfAthlete(CurrentMode, athleteIndex);
            return slot >= 0 && SeatTaken(slot);
        }

        /// <summary>Personnage de ce joueur à l'accueil, avant le match.</summary>
        public int LobbySkin(int athleteIndex)
        {
            return SkinFor(athleteIndex, SeatHuman(athleteIndex));
        }

        /// <summary>Nom de ce joueur à l'accueil : son prénom, « J1 », ou « Ordi ».</summary>
        public string LobbyName(int athleteIndex)
        {
            return SeatHuman(athleteIndex) ? PlayerName(SlotOfAthlete(CurrentMode, athleteIndex)) : "Ordi";
        }

        /// <summary>Main du joueur qui tient la place de ce personnage.</summary>
        public Handedness LobbyHand(int athleteIndex)
        {
            int slot = SlotOfAthlete(CurrentMode, athleteIndex);
            return slot >= 0 && SeatTaken(slot) ? inputs[slot].Handedness : Handedness.Right;
        }

        MatchMode CurrentMode => engine != null ? engine.Mode : mode;

        int SkinFor(int athleteIndex, bool human)
        {
            MatchMode current = CurrentMode;
            int slot = SlotOfAthlete(current, athleteIndex);
            if (human && slot >= 0)
            {
                return slotSkins[slot];
            }

            // L'ordinateur prend un personnage qu'aucun joueur présent n'a choisi.
            int players = PlayersOf(current);
            int candidate = 6 + athleteIndex * 2;
            for (int tries = 0; tries < SkinLibrary.Count; tries++)
            {
                int skin = (candidate + tries) % SkinLibrary.Count;
                bool taken = false;
                for (int other = 0; other < players; other++)
                {
                    taken |= SeatTaken(other) && slotSkins[other] == skin;
                }

                if (!taken)
                {
                    return skin;
                }
            }

            return candidate % SkinLibrary.Count;
        }

        /// <summary>Nom affiché du joueur de cette place : celui saisi sur son téléphone, sinon « J1 »…</summary>
        public string PlayerName(int slot)
        {
            string custom = slot >= 0 && slot < MaxPlayers ? playerNames[slot] : null;
            return string.IsNullOrEmpty(custom) ? "J" + (slot + 1) : custom;
        }

        /// <summary>Nom d'un personnage du match en cours : son joueur, ou « Ordi ».</summary>
        public string AthleteName(Athlete athlete)
        {
            if (athlete == null || !athlete.Human || engine == null)
            {
                return "Ordi";
            }

            int slot = SlotOfAthlete(engine.Mode, athlete.Index);
            return slot >= 0 ? PlayerName(slot) : "Ordi";
        }

        /// <summary>Nom d'un camp du match en cours : « Léa », « Léa · Tom », « Ordi ».</summary>
        public string TeamName(int team)
        {
            if (engine == null)
            {
                return string.Empty;
            }

            Athlete[] members = engine.Team(team);
            if (members.Length == 1)
            {
                return AthleteName(members[0]);
            }

            bool anyHuman = members[0].Human || members[1].Human;
            return anyHuman ? AthleteName(members[0]) + " · " + AthleteName(members[1]) : "Ordis";
        }

        // ---------------------------------------------------------------- Cycle de vie

        void Awake()
        {
            link = GetComponent<PhoneLink>();
            inputs[0] = GetComponent<RacketInput>();
            config = inputs[0].Config;
            inputs[0].Slot = 0;
            inputs[0].Keyboard = true;
            for (int slot = 1; slot < MaxPlayers; slot++)
            {
                inputs[slot] = RacketInput.Create(gameObject, config, slot);
            }

            for (int slot = 0; slot < MaxPlayers; slot++)
            {
                int captured = slot;
                swingHandlers[slot] = swing => OnSwing(captured, swing);
                refineHandlers[slot] = swing => OnSwingRefined(captured, swing);
                tossHandlers[slot] = strength => OnToss(captured, strength);
            }

            difficulty = config.aiDifficulty;
            gamesToWin = Mathf.Max(1, PlayerPrefs.GetInt("match.jeux", config.gamesToWinSet));
            CreateEngine();
        }

        void OnEnable()
        {
            for (int slot = 0; slot < MaxPlayers; slot++)
            {
                inputs[slot].Swung += swingHandlers[slot];
                inputs[slot].SwingRefined += refineHandlers[slot];
                inputs[slot].Tossed += tossHandlers[slot];
            }

            if (link != null)
            {
                link.SlotCommandReceived += OnCommand;
            }
        }

        void OnDisable()
        {
            for (int slot = 0; slot < MaxPlayers; slot++)
            {
                inputs[slot].Swung -= swingHandlers[slot];
                inputs[slot].SwingRefined -= refineHandlers[slot];
                inputs[slot].Tossed -= tossHandlers[slot];
            }

            if (link != null)
            {
                link.SlotCommandReceived -= OnCommand;
            }
        }

        /// <summary>Crée le match de l'écran en cours : la démonstration derrière l'accueil, sinon le mode choisi.</summary>
        void CreateEngine()
        {
            if (engine != null)
            {
                Unsubscribe(engine);
            }

            MatchMode engineMode = screen == GameScreen.Menu ? MatchMode.Solo : mode;
            engine = new MatchEngine(config, engineMode, System.Environment.TickCount);
            engine.Difficulty = screen == GameScreen.Menu ? AiDifficulty.Hard : difficulty;
            engine.GamesToWin = gamesToWin;

            // Le moteur a déjà ouvert son set avec la longueur par défaut : on le rouvre à la bonne.
            engine.StartSet();
            Subscribe(engine);
            setOverTime = -1f;
            paused = false;
            RefreshSeats();
            MatchCreated?.Invoke();
        }

        void Subscribe(MatchEngine target)
        {
            target.BallHit += OnBallHit;
            target.ShotRefined += OnShotRefined;
            target.Bounced += OnBounced;
            target.NetTouched += OnNetTouched;
            target.Whiffed += OnWhiffed;
            target.TossStarted += OnTossStarted;
            target.ServePrepared += OnServePrepared;
            target.ServiceFaulted += OnServiceFaulted;
            target.PointEnded += OnPointEnded;
            target.Announced += OnAnnounced;
            target.PauseSkipped += OnPauseSkipped;
        }

        void Unsubscribe(MatchEngine target)
        {
            target.BallHit -= OnBallHit;
            target.ShotRefined -= OnShotRefined;
            target.Bounced -= OnBounced;
            target.NetTouched -= OnNetTouched;
            target.Whiffed -= OnWhiffed;
            target.TossStarted -= OnTossStarted;
            target.ServePrepared -= OnServePrepared;
            target.ServiceFaulted -= OnServiceFaulted;
            target.PointEnded -= OnPointEnded;
            target.Announced -= OnAnnounced;
            target.PauseSkipped -= OnPauseSkipped;
        }

        void OnBallHit(HitInfo hit)
        {
            if (hit.Human && link != null && screen == GameScreen.Match)
            {
                // Retour dans la main du joueur : plus la frappe est forte, plus il est long.
                int slot = SlotOfAthlete(engine.Mode, hit.Athlete);
                if (slot >= 0)
                {
                    link.SendVibration(slot, Mathf.RoundToInt(Mathf.Lerp(25f, 90f, hit.Power)));
                }

                // Frappe très forte : l'image se fige un bref instant à l'impact, la puissance se sent.
                if (hit.Power >= config.hitStopMinPower && config.hitStopSeconds > 0f)
                {
                    hitStop = config.hitStopSeconds * Mathf.InverseLerp(config.hitStopMinPower, 1f, hit.Power);
                }
            }

            BallHit?.Invoke(hit);
        }

        void OnShotRefined(float spin) => ShotRefined?.Invoke(spin);

        void OnBounced(BounceInfo bounce) => Bounced?.Invoke(bounce);

        void OnNetTouched(Vector3 position) => NetTouched?.Invoke(position);

        void OnWhiffed(int athlete, string detail) => Whiffed?.Invoke(athlete, detail);

        void OnTossStarted(int athlete) => TossStarted?.Invoke(athlete);

        void OnServePrepared()
        {
            RefreshSeats();
            ServePrepared?.Invoke();
        }

        void OnServiceFaulted() => ServiceFaulted?.Invoke();

        void OnPointEnded(PointInfo point) => PointEnded?.Invoke(point);

        void OnAnnounced(Announcement announcement) => Announced?.Invoke(announcement);

        void OnPauseSkipped() => PauseSkipped?.Invoke();

        // ---------------------------------------------------------------- Places des joueurs

        /// <summary>
        /// Dit au match qui pilote chaque personnage : un joueur si son téléphone est là (ou le clavier
        /// pour le joueur 1), sinon l'ordinateur. Un téléphone qui arrive ou repart en cours de match
        /// prend ou rend sa place au service suivant.
        /// </summary>
        void RefreshSeats()
        {
            if (engine == null)
            {
                return;
            }

            bool[] humanTeam = new bool[2];
            foreach (Athlete athlete in engine.Athletes)
            {
                int slot = screen == GameScreen.Menu ? -1 : SlotOfAthlete(engine.Mode, athlete.Index);
                bool human = slot >= 0 && SeatTaken(slot);
                athlete.Human = human;
                athlete.Handedness = human ? inputs[slot].Handedness : Handedness.Right;
                athlete.Bot = human && demo ? DemoBot : null;
                humanTeam[athlete.Team] |= human;
            }

            for (int team = 0; team < 2; team++)
            {
                engine.TeamNames[team] = TeamName(team);
            }

            // Une vue par camp où quelqu'un joue ; une seule si l'autre camp est à l'ordinateur.
            int views = humanTeam[0] && humanTeam[1] ? 2 : 1;
            if (views != viewCount)
            {
                viewCount = views;
                ViewsChanged?.Invoke();
            }
        }

        static readonly BotProfile DemoBot = new BotProfile();

        /// <summary>Camp que montre la vue unique : celui où quelqu'un joue, sinon le camp 0.</summary>
        public int MainViewTeam
        {
            get
            {
                if (engine == null || screen == GameScreen.Menu)
                {
                    return 0;
                }

                foreach (Athlete athlete in engine.Team(0))
                {
                    if (athlete.Human)
                    {
                        return 0;
                    }
                }

                foreach (Athlete athlete in engine.Team(1))
                {
                    if (athlete.Human)
                    {
                        return 1;
                    }
                }

                return 0;
            }
        }

        /// <summary>Camp que montre cette vue (0 ou 1) : en écran scindé, la vue de gauche est celle du camp 0.</summary>
        public int ViewTeam(int view)
        {
            return viewCount == 2 ? Mathf.Clamp(view, 0, 1) : MainViewTeam;
        }

        // ---------------------------------------------------------------- Écrans

        /// <summary>Choisit le mode à l'accueil.</summary>
        public void SelectMode(MatchMode value)
        {
            if (screen == GameScreen.Menu)
            {
                mode = value;
            }
        }

        /// <summary>Lance le match dans le mode choisi.</summary>
        public void StartMatch()
        {
            JoinVisible = false;
            screen = GameScreen.Match;
            if (link != null)
            {
                link.SetSeatReserve(MatchSeatReserve);
            }

            CreateEngine();
            introTime = IntroEnabled ? 0f : -1f;
            ScreenChanged?.Invoke();
        }

        /// <summary>Rejoue un set dans le même mode.</summary>
        public void Rematch()
        {
            StartMatch();
        }

        /// <summary>Revient à l'accueil.</summary>
        public void BackToMenu()
        {
            screen = GameScreen.Menu;
            introTime = -1f;
            CreateEngine();
            ScreenChanged?.Invoke();
        }

        /// <summary>Passe au niveau suivant de l'ordinateur.</summary>
        public void CycleDifficulty()
        {
            Difficulty = (AiDifficulty)(((int)difficulty + 1) % 3);
        }

        /// <summary>Change la main (droitier, gaucher) du joueur de cette place.</summary>
        public void ToggleHandedness(int slot)
        {
            RacketInput input = InputOf(slot);
            if (input == null)
            {
                return;
            }

            input.Handedness = input.Handedness == Handedness.Right ? Handedness.Left : Handedness.Right;
            RefreshSeats();
        }

        /// <summary>Écourte l'annonce ou la célébration en cours (geste, bouton, touche).</summary>
        public void Skip()
        {
            if (screen == GameScreen.Match && !paused)
            {
                if (IntroActive)
                {
                    // Le survol se passe comme une annonce, une fois ses premières images montrées.
                    if (introTime > 1.2f)
                    {
                        EndIntro();
                    }

                    return;
                }

                engine.SkipPause();
            }
        }

        // ---------------------------------------------------------------- Gestes et boutons

        void OnSwing(int slot, SwingEvent swing)
        {
            lastSeen[slot] = Time.unscaledTime;
            Athlete athlete = AthleteOf(slot);
            if (athlete == null || paused || screen != GameScreen.Match || (demo && athlete.Bot != null))
            {
                return;
            }

            if (IntroActive)
            {
                Skip();
                return;
            }

            engine.Swing(athlete.Index, swing);
        }

        void OnSwingRefined(int slot, SwingEvent swing)
        {
            Athlete athlete = AthleteOf(slot);
            if (athlete == null || paused || screen != GameScreen.Match)
            {
                return;
            }

            engine.RefineSwing(athlete.Index, swing);
        }

        void OnToss(int slot, float strength)
        {
            Athlete athlete = AthleteOf(slot);
            if (athlete == null || paused || screen != GameScreen.Match)
            {
                return;
            }

            if (IntroActive)
            {
                Skip();
                return;
            }

            engine.RequestToss(athlete.Index, strength);
        }

        /// <summary>Bouton d'une page manette, ou son équivalent au clavier.</summary>
        public void OnCommand(int slot, string command)
        {
            if (slot < 0 || slot >= MaxPlayers || string.IsNullOrEmpty(command))
            {
                return;
            }

            lastSeen[slot] = Time.unscaledTime;
            if (command.StartsWith("name:"))
            {
                playerNames[slot] = CleanName(command.Substring(5));
                RefreshSeats();
                return;
            }

            if (command.StartsWith("skin:"))
            {
                if (int.TryParse(command.Substring(5), out int skin))
                {
                    SetSkin(slot, skin);
                }

                return;
            }

            switch (command)
            {
                case "toss":
                    OnToss(slot, config.tossDefaultStrength);
                    break;
                case "recenter":
                    inputs[slot].Recenter();
                    break;
                case "hand":
                    ToggleHandedness(slot);
                    break;
                case "pause":
                    Paused = !paused;
                    break;
                case "level":
                    CycleDifficulty();
                    break;
                case "games":
                    if (screen == GameScreen.Menu)
                    {
                        CycleGames();
                    }

                    break;
                case "qr":
                    // Un joueur invite ses voisins : la télé montre les codes à scanner.
                    ToggleJoin();
                    break;
                case "skip":
                    Skip();
                    break;
                case "mode1":
                    SelectMode(MatchMode.Solo);
                    break;
                case "mode2":
                    SelectMode(MatchMode.Duel);
                    break;
                case "mode4":
                    SelectMode(MatchMode.Doubles);
                    break;
                case "start":
                    if (screen == GameScreen.Menu)
                    {
                        StartMatch();
                    }

                    break;
                case "restart":
                    if (screen != GameScreen.Menu)
                    {
                        Rematch();
                    }

                    break;
                case "menu":
                    if (screen == GameScreen.Results || paused)
                    {
                        BackToMenu();
                    }

                    break;
            }
        }

        /// <summary>Prénom saisi sur le téléphone : dix caractères au plus, sans séparateur du protocole.</summary>
        static string CleanName(string raw)
        {
            var builder = new System.Text.StringBuilder(10);
            foreach (char c in raw.Trim())
            {
                if (builder.Length >= 10)
                {
                    break;
                }

                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '\'')
                {
                    builder.Append(c);
                }
            }

            return builder.ToString().Trim();
        }

        // ---------------------------------------------------------------- Chaque image

        void Update()
        {
            float now = Time.unscaledTime;
            for (int slot = 0; slot < MaxPlayers; slot++)
            {
                if (PhoneConnected(slot))
                {
                    lastSeen[slot] = now;
                }
            }

            ReadKeyboard();

            // Un changement de réglage dans l'inspecteur s'applique tout de suite.
            engine.RefreshSettings();

            if (IntroActive)
            {
                // Le match attend la fin du survol.
                if (!paused)
                {
                    introTime += Time.unscaledDeltaTime;
                    if (introTime >= IntroDuration)
                    {
                        EndIntro();
                    }
                }
            }
            else if (hitStop > 0f)
            {
                hitStop -= Time.unscaledDeltaTime;
            }
            else if (!paused)
            {
                engine.Advance(Time.deltaTime);
            }

            if (screen == GameScreen.Menu)
            {
                // À l'accueil, les téléphones se resserrent vers la place 1 : un joueur parti ne
                // laisse pas de place fantôme devant celui qui reste.
                compactTimer -= Time.unscaledDeltaTime;
                if (compactTimer <= 0f && link != null)
                {
                    compactTimer = 1f;
                    link.SetSeatReserve(LobbySeatReserve);
                    link.CompactSeats();
                }

                // La démonstration derrière l'accueil ne s'arrête jamais : un set fini, un autre commence.
                if (engine.CurrentPhase == MatchEngine.Phase.SetOver)
                {
                    CreateEngine();
                }
            }
            else if (screen == GameScreen.Match && engine.CurrentPhase == MatchEngine.Phase.SetOver)
            {
                if (setOverTime < 0f)
                {
                    setOverTime = now;
                }
                else if (now - setOverTime >= ResultsDelay)
                {
                    screen = GameScreen.Results;
                    ScreenChanged?.Invoke();
                }
            }
        }

        void ReadKeyboard()
        {
            switch (screen)
            {
                case GameScreen.Menu:
                    if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
                    {
                        SelectMode(MatchMode.Solo);
                    }
                    else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
                    {
                        SelectMode(MatchMode.Duel);
                    }
                    else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4))
                    {
                        SelectMode(MatchMode.Doubles);
                    }
                    else if (Input.GetKeyDown(KeyCode.LeftArrow))
                    {
                        SelectMode((MatchMode)Mathf.Max(0, (int)mode - 1));
                    }
                    else if (Input.GetKeyDown(KeyCode.RightArrow))
                    {
                        SelectMode((MatchMode)Mathf.Min(2, (int)mode + 1));
                    }

                    if (Input.GetKeyDown(KeyCode.D))
                    {
                        CycleDifficulty();
                    }

                    if (Input.GetKeyDown(KeyCode.J))
                    {
                        CycleGames();
                    }

                    if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.I))
                    {
                        ToggleJoin();
                    }

                    // Le PC a plusieurs réseaux : A donne aux téléphones l'adresse suivante.
                    if (Input.GetKeyDown(KeyCode.A) && link != null)
                    {
                        link.NextAddress();
                    }

                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
                    {
                        StartMatch();
                    }

                    // Échap maintenu une seconde : quitter le jeu (sans effet dans l'éditeur).
                    quitHold = Input.GetKey(KeyCode.Escape) ? quitHold + Time.unscaledDeltaTime : 0f;
                    if (quitHold > QuitHoldSeconds)
                    {
                        quitHold = 0f;
                        Application.Quit();
                    }

                    break;

                case GameScreen.Match:
                    if (Input.GetKeyDown(KeyCode.P))
                    {
                        Paused = !paused;
                    }

                    if (Input.GetKeyDown(KeyCode.T))
                    {
                        Demo = !demo;
                    }

                    if (Input.GetKeyDown(KeyCode.D))
                    {
                        CycleDifficulty();
                    }

                    if (Input.GetKeyDown(KeyCode.Escape))
                    {
                        if (paused)
                        {
                            BackToMenu();
                        }
                        else
                        {
                            Paused = true;
                        }
                    }

                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    {
                        if (paused)
                        {
                            Paused = false;
                        }
                        else
                        {
                            Skip();
                        }
                    }

                    break;

                case GameScreen.Results:
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
                    {
                        Rematch();
                    }
                    else if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
                    {
                        BackToMenu();
                    }

                    break;
            }
        }
    }
}
