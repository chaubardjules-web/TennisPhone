using UnityEngine;
using UnityEngine.Rendering;

namespace TennisPhone
{
    /// <summary>
    /// Tout ce qui se voit du match : court, décor, lumière, personnages, raquettes, balle, ombre,
    /// traînée, marques de rebond, confettis et caméras. Lit l'état du match (RallyController et
    /// son MatchEngine) et s'abonne à ses événements ; ne décide de rien.
    /// Écran entier : une caméra derrière le camp qui joue. Écran scindé : une caméra par camp,
    /// côte à côte, chacune derrière le sien.
    /// Les gestes des personnages sont des animations toutes faites, déclenchées par le match :
    /// ils ne suivent pas l'orientation du téléphone en direct.
    /// </summary>
    [RequireComponent(typeof(RallyController))]
    public sealed class MatchVisuals : MonoBehaviour
    {
        // La balle est affichée plus grosse que nature pour rester lisible de loin.
        const float BallVisualScale = 2.4f;

        // La balle tourne à un cinquième de sa vitesse réelle : sa bande reste lisible.
        const float BallSpinScale = 0.2f;
        const float DeadBallFade = 0.2f;

        const float ShadowHeight = 0.009f;
        const float ShadowFullHeight = 4f;
        const float TrailMinSpeed = 12f;
        const float MarkDuration = 0.6f;
        const float CrossDuration = 1.2f;
        const float WhiffTrailDuration = 0.3f;

        const float SwingDuration = 0.42f;

        /// <summary>Durée pendant laquelle la raquette reste sur la balle au début d'une frappe réussie.</summary>
        const float ContactHold = 0.05f;

        /// <summary>Distance de l'épaule à la balle que le bras et la raquette couvrent sans effort.</summary>
        const float ComfortReach = 0.98f;

        /// <summary>Fente la plus longue vers une balle hors de portée, en mètres.</summary>
        const float MaxLunge = 1.1f;

        /// <summary>Hauteur que le tamis atteint bras tendu, pieds au sol, et saut le plus haut pour aller au-delà.</summary>
        const float StandingReach = 2.4f;
        const float MaxJump = 1.0f;

        /// <summary>Pour les essais : écart entre le centre du tamis et la balle à la dernière frappe, en mètres.</summary>
        public static float LastContactGap;
        public static float ContactGapSum;
        public static float ContactGapMax;
        public static int ContactSamples;
        const float ServeDuration = 0.55f;
        const float TossPoseDuration = 2.2f;
        const float CelebrationDuration = 1.7f;

        // Plan de coupe sur le public après un jeu gagné : la caméra quitte le court un instant,
        // le temps de voir la tribune sauter et lever ses pancartes. Il se passe comme toute annonce.
        const float CrowdShotDelay = 1.1f;
        const float CrowdShotFieldOfView = 46f;

        // Gros plan sur un joueur après un jeu gagné, avant le plan sur le public : on voit son
        // visage, la joie du vainqueur ou la déception du perdant.
        const float HeroShotDuration = 2.4f;
        const float HeroShotFieldOfView = 34f;

        // Cadrage en écran scindé : chaque moitié est plus haute que large, la caméra monte et s'ouvre.
        // Vues scindées. En double, la caméra recule pour montrer les deux partenaires ; en duel,
        // elle se rapproche de son joueur et le suit sur la largeur.
        static readonly Vector3 EveningCameraPosition = new Vector3(0f, 3f, -18f);
        const float EveningFieldOfView = 50f;
        static readonly Vector3 EveningCameraTarget = new Vector3(0f, 0.8f, 0f);
        const float SplitFieldOfView = 47f;
        static readonly Vector3 SplitCameraPosition = new Vector3(0f, 4.8f, -22.6f);
        static readonly Vector3 SplitCameraTarget = new Vector3(0f, 0.4f, -2f);
        const float DuelFieldOfView = 50f;
        static readonly Vector3 DuelCameraPosition = new Vector3(0f, 3.8f, -19.8f);
        static readonly Vector3 DuelCameraTarget = new Vector3(0f, 0.7f, 0f);

        [Tooltip("Décor et lumière : stade de jour, ou soir des lampions.")]
        [SerializeField] Ambiance ambiance = Ambiance.Soir;

        [Tooltip("Teinte de la surface de jeu. Le rebond ne change pas : il est réglé dans GameplayConfig.")]
        [SerializeField] Surface surface = Surface.Gazon;

        [SerializeField] Light sun;

        [Tooltip("Matériaux modèles : ils gardent les shaders et leurs variantes dans un build autonome.")]
        [SerializeField] Material[] shaderTemplates;

        /// <summary>Ce qui se voit d'un personnage du match.</summary>
        sealed class AthleteView
        {
            public Athlete Athlete;
            public CharacterModel Model;
            public Transform Racket;
            public Renderer Strings;
            public TrailRenderer Trail;
            public Vector3 LastPosition;
            public bool HasLastPosition;
            public float WhiffAge = float.MaxValue;
            public float Sadness;

            /// <summary>Dernier geste vu, et où était la balle quand il l'a frappée.</summary>
            public double SeenSwing = -100.0;
            public bool HasContact;
            public Vector3 Contact;
            public Vector3 Lunge;
        }

        /// <summary>Pour les essais : force le gros plan sur ce personnage (-1 : aucun).</summary>
        [System.NonSerialized] public int ForcedCloseup = -1;

        /// <summary>Pour les essais : humeur imposée pendant le gros plan forcé.</summary>
        [System.NonSerialized] public Mood ForcedMood = Mood.Joy;

        /// <summary>Pour les essais : la caméra n'est plus pilotée, on la place à la main.</summary>
        [System.NonSerialized] public bool FreeCamera;

        int heroPick;

        const float FaceLight = 0.06f;
        const float FaceLightCloseup = 0.3f;
        readonly Light[] faceLights = new Light[2];

        RallyController rally;
        GameplayConfig config;
        MatchEngine builtFor;
        AthleteView[] athletes = new AthleteView[0];

        readonly Camera[] views = new Camera[2];
        readonly float[] cameraOffsets = new float[2];
        readonly float[] cameraRetreats = new float[2];
        Vector3 homePosition;
        Quaternion homeRotation;
        float homeFieldOfView = 40f;

        CourtVisual court;
        DecorVisual decor;
        DecorAnimator decorAnimator;
        HitEffects effects;
        Confetti confetti;

        Transform ballRoot;
        Transform ballVisual;
        Material ballMaterial;
        TrailRenderer ballTrail;
        Transform ballShadow;
        Material shadowMaterial;
        float ballDiameter;
        float deadBlend;
        bool ballWasActive;

        Transform bounceMark;
        float bounceMarkAge = float.MaxValue;
        Transform faultCross;
        float faultCrossAge = float.MaxValue;

        int celebratingTeam = -1;
        float celebrationStart = -100f;

        /// <summary>Durée de la célébration en cours : plus longue après un jeu, le temps du plan sur le joueur.</summary>
        float celebrationLength = CelebrationDuration;

        // Temps fort : après un très beau point, un bref ralenti et un plan bas sur le vainqueur,
        // qui serre le poing sans sauter. Rare : jamais deux fois en moins de cinq points.
        const float BigPointDuration = 1.7f;
        const float BigPointSlowdown = 0.3f;
        const int BigPointSpacing = 5;
        float bigPointAt = -100f;
        int bigPointTeam;
        int pointsSinceBig = BigPointSpacing;
        bool slowed;

        /// <summary>Vrai quand le vainqueur fête le point poing serré, sans sauter.</summary>
        bool poised;

        /// <summary>Camp qui a gagné le dernier point, tant que la balle est morte ; -1 sinon.</summary>
        int lastWinner = -1;

        /// <summary>Instant (Time.time) où commence le plan sur le public ; négatif : aucun plan prévu.</summary>
        float crowdShotAt = -1f;
        int crowdShotTeam;
        bool crowdShotStarted;
        Confetti crowdConfetti;

        public Ambiance Ambiance => ambiance;

        /// <summary>Caméra de cette vue (0 ou 1) ; la seconde ne sert qu'en écran scindé.</summary>
        public Camera View(int index)
        {
            return index >= 0 && index < views.Length ? views[index] : null;
        }

        /// <summary>Réglages posés par SceneBuilder quand il crée la scène.</summary>
        public void Configure(Ambiance newAmbiance, Surface newSurface, Light sunLight, Material[] templates)
        {
            ambiance = newAmbiance;
            surface = newSurface;
            sun = sunLight;
            shaderTemplates = templates;
        }

        void Awake()
        {
            rally = GetComponent<RallyController>();
            config = GetComponent<RacketInput>().Config;

            Camera main = Camera.main;
            if (main == null)
            {
                main = new GameObject("Caméra").AddComponent<Camera>();
                main.transform.SetPositionAndRotation(new Vector3(0f, 5.2f, -23f),
                    Quaternion.LookRotation(new Vector3(0f, 0f, -4f) - new Vector3(0f, 5.2f, -23f)));
                main.fieldOfView = 40f;
            }

            homePosition = main.transform.position;
            homeRotation = main.transform.rotation;
            homeFieldOfView = main.fieldOfView;

            Palette.Surface = surface;
            Palette.Evening = ambiance == Ambiance.Soir;
            if (Palette.Evening)
            {
                // Le soir, la caméra regarde un peu plus haut : le ciel, les arbres et les
                // projecteurs entrent dans l'image, comme sur la proposition validée.
                homePosition = EveningCameraPosition;
                homeRotation = Quaternion.LookRotation(EveningCameraTarget - EveningCameraPosition);
                homeFieldOfView = EveningFieldOfView;
            }

            Atmosphere.Apply(ambiance, main, sun);
            Atmosphere.ApplyShadowQuality();
            main.farClipPlane = DecorBuilder.SkyDistance + 60f;
            main.nearClipPlane = 0.15f;

            // Lumière d'appoint, sans ombre, à l'opposé du soleil : les faces à l'ombre gardent
            // leur relief (visages, tribune de gauche).
            if (sun != null)
            {
                var fill = new GameObject("Lumière d'appoint").AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.shadows = LightShadows.None;
                fill.renderMode = LightRenderMode.ForceVertex;
                fill.color = ambiance == Ambiance.Jour ? Palette.Hex(0xCFE2FF) : Palette.Hex(0xFFC890);
                fill.intensity = 0.2f;
                Vector3 toward = sun.transform.forward;
                fill.transform.rotation = Quaternion.LookRotation(new Vector3(-toward.x, -0.55f, -toward.z * 0.5f + 0.25f));

                // Deux lumières de face, le long du court : les joueurs se font face, chacun a
                // le visage éclairé. Elles montent pendant un gros plan.
                for (int i = 0; i < 2; i++)
                {
                    faceLights[i] = new GameObject("Lumière de face").AddComponent<Light>();
                    faceLights[i].type = LightType.Directional;
                    faceLights[i].shadows = LightShadows.None;
                    faceLights[i].color = Palette.Hex(0xFFF1DE);
                    faceLights[i].intensity = FaceLight;
                    faceLights[i].transform.rotation = Quaternion.LookRotation(new Vector3(0.2f, -0.45f, i == 0 ? -1f : 1f));
                }
            }

            // Seconde caméra, pour l'écran scindé : mêmes réglages, sans écoute du son.
            var second = new GameObject("Caméra du camp d'en face").AddComponent<Camera>();
            second.CopyFrom(main);
            second.enabled = false;
            if (Palette.Evening)
            {
                // Le soir, l'image garde ses lumières vives (au-delà du blanc) et reçoit sa finition.
                // Les bords sont lissés par la finition : l'anticrénelage de la carte graphique,
                // coûteux sur une puce intégrée avec une image à grande dynamique, est coupé.
                QualitySettings.antiAliasing = 0;
                foreach (Camera view in new[] { main, second })
                {
                    view.allowHDR = true;
                    view.allowMSAA = false;
                    view.gameObject.AddComponent<NightGrade>();
                }
            }

            views[0] = main;
            views[1] = second;

            // Le court est toujours tracé avec ses couloirs : le simple se joue entre les lignes intérieures.
            court = CourtBuilder.Build(config.ToCourt(true));
            decor = DecorBuilder.Build(ambiance);
            decorAnimator = gameObject.AddComponent<DecorAnimator>();
            decorAnimator.Init(decor);
            effects = new HitEffects(main, court);
            confetti = new Confetti();
            crowdConfetti = new Confetti();

            BuildBall();
            BuildMarks();
        }

        void OnEnable()
        {
            rally.BallHit += OnBallHit;
            rally.ShotRefined += OnShotRefined;
            rally.Bounced += OnBounced;
            rally.NetTouched += OnNetTouched;
            rally.Whiffed += OnWhiffed;
            rally.TossStarted += OnTossStarted;
            rally.ServePrepared += OnServePrepared;
            rally.PointEnded += OnPointEnded;
            rally.PauseSkipped += OnPauseSkipped;
            rally.LooksChanged += OnLooksChanged;
        }

        /// <summary>Un joueur a changé de personnage : on les refait.</summary>
        void OnLooksChanged()
        {
            builtFor = null;
        }

        void OnDisable()
        {
            rally.BallHit -= OnBallHit;
            rally.ShotRefined -= OnShotRefined;
            rally.Bounced -= OnBounced;
            rally.NetTouched -= OnNetTouched;
            rally.Whiffed -= OnWhiffed;
            rally.TossStarted -= OnTossStarted;
            rally.ServePrepared -= OnServePrepared;
            rally.PointEnded -= OnPointEnded;
            rally.PauseSkipped -= OnPauseSkipped;
            rally.LooksChanged -= OnLooksChanged;
        }

        // ---------------------------------------------------------------- Construction

        void BuildBall()
        {
            ballDiameter = config.ballRadius * 2f * BallVisualScale;
            ballRoot = new GameObject("Balle").transform;

            // Un peu lumineuse, pour rester vive à l'ombre. Aucune ombre portée réelle : seule
            // l'ombre ronde, toujours à sa verticale, dit où elle se trouve au-dessus du sol.
            ballMaterial = Palette.NewLumineux(Palette.JauneBalle, Palette.EmissionBalle);
            ballVisual = CourtBuilder.Primitive(PrimitiveType.Sphere, ballRoot, "Sphère", Vector3.zero, Quaternion.identity,
                Vector3.one * ballDiameter, ballMaterial);
            ballVisual.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // La bande blanche montre la rotation de la balle : on lit le lift et le slice.
            Transform band = CourtBuilder.Primitive(PrimitiveType.Cylinder, ballVisual, "Bande", Vector3.zero,
                Quaternion.Euler(0f, 0f, 25f), new Vector3(1.01f, 0.03f, 1.01f), Palette.Blanc);
            band.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            ballTrail = ballRoot.gameObject.AddComponent<TrailRenderer>();
            SetupTrail(ballTrail, 0.18f, 0.14f);
            SetTrailColor(ballTrail, Palette.TraineePlat, 0.7f);

            shadowMaterial = Palette.NewVoile(Palette.Ombre);
            ballShadow = CourtBuilder.Primitive(PrimitiveType.Cylinder, null, "Ombre de la balle", Vector3.zero,
                Quaternion.identity, new Vector3(ballDiameter * 1.1f, 0.001f, ballDiameter * 1.1f), shadowMaterial);
            Palette.AsVeil(ballShadow.GetComponent<Renderer>(), shadowMaterial);

            ballRoot.gameObject.SetActive(false);
            ballShadow.gameObject.SetActive(false);
        }

        /// <summary>Marques au sol : un rond pour un rebond dans le court, une croix pour une faute.</summary>
        void BuildMarks()
        {
            Material mint = Palette.Voile(Palette.MentheClaire);
            bounceMark = CourtBuilder.Primitive(PrimitiveType.Cylinder, null, "Marque du rebond", Vector3.zero,
                Quaternion.identity, new Vector3(0.35f, 0.001f, 0.35f), mint);
            Palette.AsVeil(bounceMark.GetComponent<Renderer>(), mint);
            bounceMark.gameObject.SetActive(false);

            faultCross = new GameObject("Croix de faute").transform;
            foreach (float angle in new[] { -45f, 45f })
            {
                Transform bar = CourtBuilder.Primitive(PrimitiveType.Cube, faultCross, "Barre", Vector3.zero,
                    Quaternion.Euler(0f, angle, 0f), new Vector3(0.5f, 0.004f, 0.09f), Palette.Creme);
                bar.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            faultCross.gameObject.SetActive(false);
        }

        /// <summary>Refait les personnages : un par joueur du match en cours, aux couleurs de son camp.</summary>
        void BuildAthletes(MatchEngine engine)
        {
            foreach (AthleteView old in athletes)
            {
                old.Model.Destroy();
                if (old.Racket != null)
                {
                    Destroy(old.Racket.gameObject);
                }
            }

            builtFor = engine;
            athletes = new AthleteView[engine.Athletes.Length];
            for (int i = 0; i < athletes.Length; i++)
            {
                Athlete athlete = engine.Athletes[i];
                Skin skin = SkinLibrary.Get(rally.SkinOfAthlete(athlete));
                Color teamColor = athlete.Team == 0 ? Palette.Framboise : Palette.Lavande;
                var view = new AthleteView
                {
                    Athlete = athlete,
                    Model = CharacterModel.Build("Joueur " + (i + 1) + " (" + skin.Name + ")", skin, teamColor, athlete.Handedness,
                        athlete.Team == 1),
                };

                view.Racket = RacketModel.Build(teamColor, out view.Strings);
                view.Racket.name = "Raquette " + (i + 1);

                // Traînée grise de la raquette, visible seulement après un geste dans le vide.
                var head = new GameObject("Traînée du tamis").transform;
                head.SetParent(view.Racket, false);
                head.localPosition = new Vector3(0f, 0f, RacketModel.HeadDistance);
                view.Trail = head.gameObject.AddComponent<TrailRenderer>();
                SetupTrail(view.Trail, 0.15f, 0.12f);
                SetTrailColor(view.Trail, Palette.GrisClair, 0.6f);
                athletes[i] = view;
            }

            celebratingTeam = -1;
            lastWinner = -1;
            crowdShotAt = -1f;
            ballWasActive = false;
            bounceMark.gameObject.SetActive(false);
            faultCross.gameObject.SetActive(false);
        }

        static void SetupTrail(TrailRenderer trail, float time, float width)
        {
            trail.sharedMaterial = Palette.Voile(Color.white);
            trail.time = time;
            trail.startWidth = width;
            trail.endWidth = 0f;
            trail.minVertexDistance = 0.05f;
            trail.numCapVertices = 2;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
        }

        static void SetTrailColor(TrailRenderer trail, Color color, float opacity)
        {
            trail.startColor = Palette.WithAlpha(color, opacity);
            trail.endColor = Palette.WithAlpha(color, 0f);
        }

        // ---------------------------------------------------------------- Événements du match

        void OnBallHit(HitInfo hit)
        {
            if (rally.Attract)
            {
                return;
            }

            Color color = Palette.TrailFor(hit.Spin);
            SetTrailColor(ballTrail, color, 0.75f);
            faultCross.gameObject.SetActive(false);

            // Plus la frappe est forte, plus sa trace est large et longue : la puissance se voit.
            float strength = Mathf.InverseLerp(14f, 46f, hit.Speed);
            ballTrail.startWidth = Mathf.Lerp(0.1f, 0.3f, strength);
            ballTrail.time = Mathf.Lerp(0.14f, 0.34f, strength);

            if (hit.Athlete >= 0 && hit.Athlete < athletes.Length)
            {
                effects.FlashStrings(athletes[hit.Athlete].Strings);
            }

            effects.Impact(hit.Point, color, Mathf.Lerp(0.6f, 1.7f, strength));
            if (hit.Human)
            {
                effects.Recoil(hit.Power, hit.Team);
                if (hit.Perfect)
                {
                    effects.Sparks(hit.Point);
                }
            }
        }

        void OnShotRefined(float spin)
        {
            SetTrailColor(ballTrail, Palette.TrailFor(spin), 0.75f);
        }

        void OnBounced(BounceInfo bounce)
        {
            if (rally.Attract || !bounce.Live || !bounce.First)
            {
                return;
            }

            // Un rond pour une balle bonne, une croix pour une faute : pas seulement une couleur.
            if (bounce.Inside)
            {
                bounceMark.position = new Vector3(bounce.Point.x, 0.007f, bounce.Point.z);
                bounceMark.gameObject.SetActive(true);
                bounceMarkAge = 0f;
            }
            else
            {
                faultCross.position = new Vector3(bounce.Point.x, 0.008f, bounce.Point.z);
                faultCross.gameObject.SetActive(true);
                faultCrossAge = 0f;
                effects.BlinkNearestLine(bounce.Point);
            }
        }

        void OnNetTouched(Vector3 position)
        {
            // Le filet encaisse la balle : une onde part de l'impact (shader du filet).
            Shader.SetGlobalVector("_NetHit", new Vector4(position.x, position.y, Time.timeSinceLevelLoad, position.z >= 0f ? -1f : 1f));
            effects.PushNet(position);
        }

        void OnWhiffed(int athlete, string detail)
        {
            if (athlete >= 0 && athlete < athletes.Length)
            {
                athletes[athlete].WhiffAge = 0f;
            }
        }

        void OnTossStarted(int athlete)
        {
            deadBlend = 0f;
            ApplyBallColor();
            ballTrail.Clear();
        }

        void OnServePrepared()
        {
            bounceMark.gameObject.SetActive(false);
            faultCross.gameObject.SetActive(false);
            ballTrail.Clear();
            celebratingTeam = -1;
            lastWinner = -1;
            crowdShotAt = -1f;
            decorAnimator.Calm();
        }

        void OnPointEnded(PointInfo point)
        {
            if (rally.Attract)
            {
                return;
            }

            // Le public réagit plus fort aux gros points : ace, coup gagnant, long échange, jeu, set.
            float strength = 1f;
            if (point.Ace || point.Winner)
            {
                strength = 2f;
            }

            if (point.RallyShots >= 8)
            {
                strength += 0.7f;
            }

            if (point.Result == ScoreEvent.Game)
            {
                strength = Mathf.Max(strength, 2.3f);
            }
            else if (point.Result == ScoreEvent.Set)
            {
                strength = 3f;
                decorAnimator.Pulse();
            }

            if (rally.Attract)
            {
                strength = Mathf.Min(strength, 1f);
            }

            decorAnimator.Cheer(strength);
            celebratingTeam = point.WinnerTeam;
            lastWinner = point.WinnerTeam;
            celebrationStart = Time.time;
            celebrationLength = point.Result == ScoreEvent.Game && !rally.Attract
                ? CrowdShotDelay + HeroShotDuration + 0.3f
                : CelebrationDuration;
            heroPick++;

            // Un jeu sur deux se fête poing serré plutôt qu'en sautant.
            poised = point.Result == ScoreEvent.Game && heroPick % 2 == 0;
            pointsSinceBig++;
            bool beauty = point.Result == ScoreEvent.Point && (point.Ace || (point.Winner && point.RallyShots >= 5));
            if (beauty && !rally.Attract && pointsSinceBig >= BigPointSpacing)
            {
                pointsSinceBig = 0;
                bigPointAt = Time.unscaledTime;
                bigPointTeam = point.WinnerTeam;
                poised = true;
                celebrationLength = 2f;
            }

            if (point.Result != ScoreEvent.Point && !rally.Attract)
            {
                // Jeu ou set gagné : des confettis tombent sur le camp du vainqueur.
                float z = (point.WinnerTeam == 0 ? -1f : 1f) * 7f;
                confetti.Burst(new Vector3(0f, 6.5f, z), point.Result == ScoreEvent.Set ? 1f : 0.5f);
            }

            if (point.Result == ScoreEvent.Game && !rally.Attract)
            {
                crowdShotAt = Time.time + CrowdShotDelay;
                crowdShotTeam = point.WinnerTeam;
                crowdShotStarted = false;
            }
        }

        void OnPauseSkipped()
        {
            celebratingTeam = -1;
            crowdShotAt = -1f;
            bigPointAt = -100f;
            decorAnimator.Calm();
            confetti.Stop();
            crowdConfetti.Stop();
        }

        /// <summary>Tribune du plan sur le public : celle de droite, que le soleil éclaire de face.</summary>
        const float CrowdShotSide = 1f;

        /// <summary>
        /// Bout du court (-1 ou +1) que montre cette vue pendant le plan sur le public : celui du
        /// camp qui vient de gagner le jeu ; en écran scindé, chaque vue regarde son propre bout.
        /// </summary>
        float CrowdShotEnd(int view)
        {
            int team = rally.ViewCount == 2 ? rally.ViewTeam(view) : crowdShotTeam;
            return team == 0 ? -1f : 1f;
        }

        /// <summary>Cadre la tribune depuis le court. La caméra avance doucement vers le public.</summary>
        void PlaceCrowdShot(Camera view, int index, float elapsed)
        {
            float side = CrowdShotSide;
            float end = CrowdShotEnd(index);
            // Les tribunes du soir sont plus hautes et commencent au-dessus du mur de toile.
            if (Palette.Evening)
            {
                // Le soir : un plan large qui longe la tribune, de biais, pour que les rangs glissent
                // les uns devant les autres.
                var from = new Vector3(side * 0.6f, 3.3f, end * (12.6f - 1.1f * elapsed));
                var look = new Vector3(side * 12.4f, 3.5f, end * (3.4f - 1.5f * elapsed));
                view.fieldOfView = CrowdShotFieldOfView;
                view.transform.SetPositionAndRotation(from, Quaternion.LookRotation(look - from));
                return;
            }

            var position = new Vector3(side * 3.4f, 1.15f, end * 10.5f);
            var target = new Vector3(side * 10.4f, 1.75f, end * 5.2f);
            Vector3 forward = (target - position).normalized;
            view.fieldOfView = CrowdShotFieldOfView;
            view.transform.SetPositionAndRotation(position + forward * (0.45f * elapsed), Quaternion.LookRotation(forward));
        }

        Light[] groundLights;

        /// <summary>
        /// Donne aux brins d'herbe la lumière qui tombe sur le sol : le soleil d'un côté, l'ambiance
        /// du ciel et les lumières d'appoint de l'autre (shader « TennisPhone/GrassShell »).
        /// </summary>
        void LightGrass()
        {
            if (groundLights == null)
            {
                groundLights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            }

            Color ambient = RenderSettings.ambientSkyColor;
            Color direct = Color.black;
            foreach (Light light in groundLights)
            {
                if (light == null || !light.isActiveAndEnabled || light.type != LightType.Directional)
                {
                    continue;
                }

                Color reaching = light.color * (light.intensity * Mathf.Max(0f, -light.transform.forward.y));
                if (light == sun)
                {
                    direct += reaching;
                }
                else
                {
                    ambient += reaching;
                }
            }

            Shader.SetGlobalColor("_GrassAmbient", ambient);
            Shader.SetGlobalColor("_GrassSun", direct);
        }

        // Profondeur de champ de chaque vue : distance du sujet, 0 quand tout doit être net.
        readonly float[] focusOf = new float[2];
        NightGrade[] grades;

        /// <summary>Applique la mise au point de chaque vue à la finition de son image.</summary>
        void ApplyFocus()
        {
            if (grades == null)
            {
                grades = new NightGrade[views.Length];
                for (int i = 0; i < views.Length; i++)
                {
                    grades[i] = views[i].GetComponent<NightGrade>();
                }
            }

            for (int i = 0; i < views.Length; i++)
            {
                if (grades[i] != null)
                {
                    grades[i].Focus = focusOf[i];
                }
            }
        }

        /// <summary>Vrai pendant le plan du temps fort.</summary>
        bool BigPointShot => Time.unscaledTime - bigPointAt < BigPointDuration;

        /// <summary>Le temps fort : le jeu passe au ralenti le temps du plan, puis reprend son cours.</summary>
        void UpdateBigPoint(MatchEngine engine)
        {
            if (BigPointShot && engine.CurrentPhase != MatchEngine.Phase.PointOver)
            {
                bigPointAt = -100f;
            }

            if (BigPointShot)
            {
                slowed = true;
                Time.timeScale = Mathf.MoveTowards(Time.timeScale, BigPointSlowdown, Time.unscaledDeltaTime * 5f);
            }
            else if (slowed)
            {
                Time.timeScale = Mathf.MoveTowards(Time.timeScale, 1f, Time.unscaledDeltaTime * 3.5f);
                slowed = Time.timeScale < 1f;
            }
        }

        /// <summary>
        /// Plan du temps fort : bas, proche, un peu de côté ; la caméra glisse autour du joueur et
        /// s'approche pendant qu'il serre le poing.
        /// </summary>
        void PlaceBigPointShot(Camera view, AthleteView athlete, float elapsed)
        {
            CharacterModel model = athlete.Model;
            Vector3 feet = athlete.Athlete.Position;
            feet.y = 0f;
            Vector3 forward = model.Root.forward;
            Vector3 right = model.Root.right;
            float lit = sun != null && Vector3.Dot(sun.transform.forward, right) > 0f ? -1f : 1f;
            float turn = Mathf.Deg2Rad * lit * (40f - 11f * elapsed);
            float distance = 3.3f - 0.3f * elapsed;
            Vector3 from = feet + (forward * Mathf.Cos(turn) + right * Mathf.Sin(turn)) * distance + Vector3.up * 1.0f;
            Vector3 target = feet + Vector3.up * 1.36f;
            view.fieldOfView = 31f;
            view.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
            focusOf[System.Array.IndexOf(views, view)] = Vector3.Distance(from, target);
        }

        /// <summary>
        /// Plan sur un joueur après un jeu : la caméra se place devant lui, bas et un peu de côté, à
        /// distance de plan américain (on voit le corps fêter le jeu, pas seulement le visage), et
        /// tourne doucement autour de lui en se rapprochant.
        /// </summary>
        void PlaceHeroShot(Camera view, AthleteView athlete, float elapsed)
        {
            CharacterModel model = athlete.Model;
            Vector3 feet = athlete.Athlete.Position;
            feet.y = 0f;
            Vector3 forward = model.Root.forward;
            Vector3 right = model.Root.right;

            // La caméra se met du côté d'où vient le soleil : le joueur est éclairé de face.
            float lit = sun != null && Vector3.Dot(sun.transform.forward, right) > 0f ? -1f : 1f;
            float turn = Mathf.Deg2Rad * lit * (32f - 9f * elapsed);
            float distance = 4.5f - 0.16f * elapsed;
            Vector3 from = feet + (forward * Mathf.Cos(turn) + right * Mathf.Sin(turn)) * distance + Vector3.up * 0.8f;
            Vector3 target = feet + Vector3.up * 1.32f;
            view.fieldOfView = HeroShotFieldOfView;
            view.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
            focusOf[System.Array.IndexOf(views, view)] = Vector3.Distance(from, target);
        }

        // ---------------------------------------------------------------- Accueil

        /// <summary>Un personnage présenté à l'accueil.</summary>
        sealed class LobbyFigure
        {
            public CharacterModel Model;
            public Transform Racket;
            public int Athlete;
            public int Skin;
            public bool Human;
            public Handedness Hand;
            public string Name;
            public float Pop = 10f;
            public Vector3 Spot;
        }

        const float LobbyZ = -4.6f;
        const float LobbyDistance = 7.2f;
        const float LobbyFieldOfView = 26f;
        const float LobbyShift = 0f;
        const float LobbyPopDuration = 1.1f;

        readonly System.Collections.Generic.List<LobbyFigure> lobby = new System.Collections.Generic.List<LobbyFigure>();
        MatchMode lobbyMode;

        /// <summary>Nombre de personnages présentés à l'accueil.</summary>
        public int LobbyCount => lobby.Count;

        /// <summary>Rang, dans le match, du personnage présenté à cette position de l'accueil.</summary>
        public int LobbyAthlete(int figure)
        {
            return lobby[figure].Athlete;
        }

        /// <summary>Point de l'écran (en pixels, origine en haut à gauche) sous les pieds d'un personnage de l'accueil.</summary>
        public Vector2 LobbyFeet(int figure)
        {
            return ScreenPoint(lobby[figure].Spot);
        }

        /// <summary>Point de l'écran entre les deux camps, à hauteur de poitrine.</summary>
        public Vector2 LobbyCenter => ScreenPoint(new Vector3(0f, 1.1f, LobbyZ));

        Vector2 ScreenPoint(Vector3 world)
        {
            Vector3 point = views[0].WorldToScreenPoint(world);
            return new Vector2(point.x, Screen.height - point.y);
        }

        void ClearLobby()
        {
            foreach (LobbyFigure figure in lobby)
            {
                figure.Model.Destroy();
                Destroy(figure.Racket.gameObject);
            }

            lobby.Clear();
        }

        void UpdateLobby(float deltaTime)
        {
            MatchMode mode = rally.Mode;
            int count = mode == MatchMode.Doubles ? 4 : 2;
            if (lobby.Count != count || lobbyMode != mode)
            {
                ClearLobby();
                lobbyMode = mode;
                for (int i = 0; i < count; i++)
                {
                    // Camp 0 à gauche, camp 1 à droite ; en double, les partenaires côte à côte.
                    int team = i < count / 2 ? 0 : 1;
                    int athlete = count == 2 ? i : (i % 2) * 2 + team;
                    float x = count == 2 ? (i == 0 ? -0.85f : 0.85f) : new[] { -1.8f, -0.82f, 0.82f, 1.8f }[i];
                    lobby.Add(new LobbyFigure { Athlete = athlete, Skin = -1, Spot = new Vector3(x, 0f, LobbyZ) });
                }
            }

            Camera view = views[0];
            views[1].enabled = false;
            view.rect = new Rect(0f, 0f, 1f, 1f);
            if (!FreeCamera)
            {
                view.fieldOfView = LobbyFieldOfView;
            }

            float sway = 0.12f * Mathf.Sin(Time.unscaledTime * 0.35f);

            // À quatre, la caméra recule pour que tout le monde tienne à l'écran. Elle vise bas : les
            // pieds restent au-dessus des réglages du bas de l'écran.
            float reach = count == 4 ? 1.12f : 1f;
            var from = new Vector3(LobbyShift * reach + sway, 1.34f, LobbyZ - LobbyDistance * reach);
            var target = new Vector3(LobbyShift * reach + sway * 0.4f, 0.7f * reach, LobbyZ);
            if (!FreeCamera)
            {
                view.transform.SetPositionAndRotation(from, Quaternion.LookRotation(target - from));
            }

            foreach (Light light in faceLights)
            {
                if (light != null)
                {
                    light.intensity = Mathf.MoveTowards(light.intensity, FaceLightCloseup, deltaTime * 1.5f);
                }
            }

            for (int i = 0; i < lobby.Count; i++)
            {
                LobbyFigure figure = lobby[i];
                int skin = rally.LobbySkin(figure.Athlete);
                bool human = rally.SeatHuman(figure.Athlete);
                Handedness hand = rally.LobbyHand(figure.Athlete);
                string name = rally.LobbyName(figure.Athlete);
                if (figure.Model == null || skin != figure.Skin || hand != figure.Hand)
                {
                    bool fresh = figure.Model == null;
                    if (!fresh)
                    {
                        figure.Model.Destroy();
                        Destroy(figure.Racket.gameObject);
                    }

                    int team = figure.Athlete % 2;
                    Color teamColor = team == 0 ? Palette.Framboise : Palette.Lavande;
                    figure.Model = CharacterModel.Build("Accueil " + (i + 1), SkinLibrary.Get(skin), teamColor, hand, true);
                    figure.Racket = RacketModel.Build(teamColor, out Renderer _);
                    figure.Racket.name = "Raquette d'accueil " + (i + 1);
                    if (!fresh)
                    {
                        figure.Pop = 0f;
                    }
                }
                else if (human != figure.Human || name != figure.Name)
                {
                    // Un joueur arrive, part ou change de prénom : son personnage le salue.
                    figure.Pop = human ? 0f : figure.Pop;
                }

                figure.Skin = skin;
                figure.Human = human;
                figure.Hand = hand;
                figure.Name = name;
                figure.Pop += deltaTime;

                float pop = Mathf.Clamp01(1f - figure.Pop / LobbyPopDuration);
                float hop = pop > 0f ? 0.16f * Mathf.Abs(Mathf.Sin(figure.Pop * 9f)) * pop : 0f;
                CharacterModel model = figure.Model;
                model.Alert = false;
                model.Slump = 0f;
                model.Mood = pop > 0f ? Mood.Joy : Mood.Neutral;
                model.LookTarget = from;
                model.LookWeight = 1f;
                model.Move(figure.Spot, Vector3.zero, deltaTime, hop);

                // Chacun sa façon de tenir sa raquette en attendant.
                float side = hand == Handedness.Right ? 1f : -1f;
                Transform root = model.Root;
                float breath = 0.006f * Mathf.Sin(Time.unscaledTime * 1.7f + i * 1.3f);
                Vector3 grip;
                Quaternion aim;
                float support = 0f;
                switch (i % 3)
                {
                    case 1:
                        // Sur l'épaule.
                        grip = new Vector3(side * 0.2f, 1.24f + breath, 0.2f);
                        aim = Quaternion.Euler(-58f, side * 168f, 0f);
                        break;
                    case 2:
                        // Devant soi, à deux mains.
                        grip = new Vector3(side * 0.1f, 0.98f + breath, 0.2f);
                        aim = Quaternion.Euler(-34f, side * -22f, 0f);
                        support = 1f;
                        break;
                    default:
                        // Le long de la jambe.
                        grip = new Vector3(side * 0.3f, 0.8f + breath, 0.08f);
                        aim = Quaternion.Euler(52f, side * 14f, 0f);
                        break;
                }

                if (pop > 0f)
                {
                    // Salut : raquette levée.
                    float lift = Mathf.SmoothStep(0f, 1f, pop);
                    grip = Vector3.Lerp(grip, new Vector3(side * 0.36f, 1.86f, 0.06f), lift);
                    aim = Quaternion.Slerp(aim, Quaternion.Euler(-86f, 0f, 0f), lift);
                    support *= 1f - lift;
                }

                Vector3 hand3 = root.TransformPoint(grip);
                Quaternion rotation = root.rotation * aim;
                model.Pose(hand3, 0f, hand3 + rotation * new Vector3(0f, 0.012f, 0.2f), support);
                figure.Racket.SetPositionAndRotation(model.Grip, rotation);
            }
        }

        // ---------------------------------------------------------------- Chaque image

        void LateUpdate()
        {
            // À chaque image, accueil compris : la carte du gazon reste valable, et les brins
            // d'herbe reçoivent la lumière du sol.
            Palette.KeepGrass();
            LightGrass();

            MatchEngine engine = rally.Engine;
            if (engine == null)
            {
                return;
            }

            if (engine != builtFor)
            {
                BuildAthletes(engine);
            }

            float deltaTime = Mathf.Max(Time.deltaTime, 1e-4f);
            bool inLobby = rally.Attract;
            foreach (AthleteView view in athletes)
            {
                if (view.Model.Root.gameObject.activeSelf == inLobby)
                {
                    view.Model.Root.gameObject.SetActive(!inLobby);
                    view.Racket.gameObject.SetActive(!inLobby);
                }
            }

            if (inLobby)
            {
                // Accueil : les personnages des joueurs, face à la caméra. Le match qui tourne
                // derrière (il garde le jeu prêt) ne se voit pas.
                ballRoot.gameObject.SetActive(false);
                ballShadow.gameObject.SetActive(false);
                bounceMark.gameObject.SetActive(false);
                faultCross.gameObject.SetActive(false);
                UpdateLobby(deltaTime);
                effects.Update(deltaTime);
                confetti.Update(deltaTime);
                crowdConfetti.Update(deltaTime);
                return;
            }

            if (lobby.Count > 0)
            {
                ClearLobby();
            }

            UpdateBall(engine, deltaTime);
            UpdateMarks(deltaTime);
            UpdateAthletes(engine, deltaTime);
            effects.Update(deltaTime);
            confetti.Update(deltaTime);
            crowdConfetti.Update(deltaTime);
            UpdateCameras(engine, deltaTime);
            ApplyFocus();
        }

        void UpdateBall(MatchEngine engine, float deltaTime)
        {
            BallState ball = engine.Ball;
            bool active = engine.BallActive;
            ballRoot.gameObject.SetActive(active);
            ballShadow.gameObject.SetActive(active);
            if (!active)
            {
                ballWasActive = false;
                return;
            }

            ballRoot.position = ball.Position;
            if (!ballWasActive)
            {
                // Nouvelle balle : pas de trait entre l'ancienne position et la nouvelle.
                ballWasActive = true;
                ballTrail.Clear();
            }

            float spinRate = ball.Spin.magnitude;
            if (spinRate > 0.5f)
            {
                ballVisual.Rotate(ball.Spin / spinRate, spinRate * Mathf.Rad2Deg * BallSpinScale * deltaTime, Space.World);
            }

            bool dead = engine.BallDead;
            ballTrail.emitting = !dead && ball.Velocity.magnitude > TrailMinSpeed;

            // Balle morte : elle ternit et s'éteint.
            float targetBlend = dead ? 1f : 0f;
            if (!Mathf.Approximately(deadBlend, targetBlend))
            {
                deadBlend = Mathf.MoveTowards(deadBlend, targetBlend, deltaTime / DeadBallFade);
                ApplyBallColor();
            }

            // Ombre ronde à la verticale : plus large et plus pâle quand la balle est haute.
            float height = Mathf.Clamp01(ball.Position.y / ShadowFullHeight);
            float size = ballDiameter * Mathf.Lerp(1.1f, 1.6f, height);
            ballShadow.position = new Vector3(ball.Position.x, ShadowHeight, ball.Position.z);
            ballShadow.localScale = new Vector3(size, 0.001f, size);
            shadowMaterial.color = Palette.WithAlpha(Palette.Ombre, Mathf.Lerp(0.55f, 0.25f, height));
        }

        void ApplyBallColor()
        {
            ballMaterial.color = Color.Lerp(Palette.JauneBalle, Palette.BalleMorte, deadBlend);
            ballMaterial.SetColor("_EmissionColor", Color.Lerp(Palette.EmissionBalle, Color.black, deadBlend));
        }

        void UpdateMarks(float deltaTime)
        {
            if (bounceMarkAge < MarkDuration)
            {
                // Le rond rétrécit jusqu'à disparaître.
                bounceMarkAge += deltaTime;
                float size = 0.35f * (1f - Mathf.Clamp01(bounceMarkAge / MarkDuration));
                bounceMark.localScale = new Vector3(size, 0.001f, size);
                if (bounceMarkAge >= MarkDuration)
                {
                    bounceMark.gameObject.SetActive(false);
                }
            }

            if (faultCrossAge < CrossDuration)
            {
                faultCrossAge += deltaTime;
                if (faultCrossAge >= CrossDuration)
                {
                    faultCross.gameObject.SetActive(false);
                }
            }
        }

        void UpdateAthletes(MatchEngine engine, float deltaTime)
        {
            float celebration = celebratingTeam >= 0 ? Time.time - celebrationStart : float.MaxValue;
            if (celebration > celebrationLength)
            {
                celebratingTeam = -1;
            }

            bool heroShot = crowdShotAt >= 0f && Time.time >= crowdShotAt && Time.time < crowdShotAt + HeroShotDuration;

            foreach (AthleteView view in athletes)
            {
                Athlete athlete = view.Athlete;
                Vector3 position = athlete.Position;
                if (!view.HasLastPosition)
                {
                    view.LastPosition = position;
                    view.HasLastPosition = true;
                }

                // Le camp qui vient de marquer saute de joie, le bras levé ; l'autre baisse la tête.
                bool happy = athlete.Team == celebratingTeam;
                bool beaten = celebratingTeam >= 0 && !happy;
                float fade = happy ? Mathf.Clamp01((celebrationLength - celebration) * 3f) : 0f;

                // Trois ou quatre sauts de joie, puis il reste le poing levé, à peine sautillant.
                float spring = Mathf.Lerp(1f, 0.28f, Mathf.InverseLerp(1.2f, 1.8f, celebration));
                float hop = happy && !poised ? 0.2f * fade * spring * Mathf.Abs(Mathf.Sin(celebration * 7f + athlete.Index)) : 0f;
                bool deadBall = engine.CurrentPhase == MatchEngine.Phase.PointOver || engine.CurrentPhase == MatchEngine.Phase.SetOver;
                bool cheering = (happy || (deadBall && athlete.Team == lastWinner)) && lastWinner >= 0;
                bool gloomy = beaten || (deadBall && lastWinner >= 0 && athlete.Team != lastWinner);
                view.Sadness = Mathf.MoveTowards(view.Sadness, gloomy ? 1f : 0f, deltaTime * 3f);

                CharacterModel model = view.Model;
                model.Alert = engine.CurrentPhase == MatchEngine.Phase.Rally
                    || (engine.CurrentPhase != MatchEngine.Phase.PointOver && engine.CurrentPhase != MatchEngine.Phase.SetOver
                        && athlete != engine.Server);
                model.Slump = view.Sadness * 0.85f;

                // Visage : concentré pendant l'échange, crispé à la frappe, joyeux ou déçu ensuite.
                float sinceSwing = (float)(engine.SimTime - athlete.SwingTime);
                Mood mood = Mood.Neutral;
                if (happy && poised)
                {
                    // Poing serré : le visage est décidé, pas hilare.
                    mood = Mood.Effort;
                }
                else if (cheering)
                {
                    mood = Mood.Joy;
                }
                else if (gloomy)
                {
                    mood = Mood.Sad;
                }
                else if (sinceSwing >= 0f && sinceSwing < 0.38f)
                {
                    mood = Mood.Effort;
                }
                else if (engine.BallActive && !engine.BallDead)
                {
                    mood = Mood.Focus;
                }

                bool forced = ForcedCloseup >= 0 && ForcedCloseup < athletes.Length && athletes[ForcedCloseup] == view;
                model.Mood = forced ? ForcedMood : mood;
                if (forced)
                {
                    model.Slump = ForcedMood == Mood.Sad ? 0.85f : 0f;
                }

                // La tête suit la balle ; balle morte, elle regarde droit devant.
                bool watching = engine.BallActive && !engine.BallDead;
                if (watching)
                {
                    model.LookTarget = engine.Ball.Position;
                }

                // Pendant le plan sur le joueur, le vainqueur regarde la caméra.
                bool posing = (heroShot || BigPointShot) && happy && !watching;
                if (posing)
                {
                    int shown = rally.ViewCount == 2 && rally.ViewTeam(1) == athlete.Team ? 1 : 0;
                    model.LookTarget = views[shown].transform.position;
                }

                model.LookWeight = Mathf.MoveTowards(model.LookWeight, watching || posing ? 1f : 0f, deltaTime * 4f);

                // Frappe réussie : la balle était là au moment du geste, la raquette doit y être aussi.
                // Si elle est hors de portée du bras, le joueur fait une fente vers elle, puis revient.
                if (athlete.SwingTime != view.SeenSwing)
                {
                    view.SeenSwing = athlete.SwingTime;
                    view.HasContact = athlete.SwingHit && engine.BallActive;
                    view.Lunge = Vector3.zero;
                    if (view.HasContact)
                    {
                        view.Contact = engine.Ball.Position - engine.Ball.Velocity * (float)(engine.SimTime - athlete.SwingTime);
                        float swingSide = athlete.SwingWasServe ? athlete.HittingSide : athlete.SwingSide;
                        Vector3 toBall = view.Contact - (position + new Vector3(swingSide * 0.18f, 1.42f, 0f));
                        float excess = toBall.magnitude - ComfortReach;
                        toBall.y = 0f;
                        if (excess > 0f && toBall.sqrMagnitude > 1e-4f && !athlete.SwingWasServe)
                        {
                            view.Lunge = toBall.normalized * Mathf.Min(excess, MaxLunge);
                        }

                        // Balle trop haute (service, smash) : il saute pour aller la chercher.
                        view.Lunge.y = Mathf.Clamp(view.Contact.y - position.y - StandingReach, 0f, MaxJump);
                    }
                }

                Vector3 velocity = (position - view.LastPosition) / deltaTime;
                view.LastPosition = position;
                float lunge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.45f, sinceSwing));
                if (sinceSwing >= 0f && lunge > 0f)
                {
                    position += new Vector3(view.Lunge.x, 0f, view.Lunge.z) * lunge;
                    hop += view.Lunge.y * lunge;
                }

                model.Move(position, velocity, deltaTime, hop);

                PoseRacket(engine, athlete, position + Vector3.up * hop, poised ? 0f : fade, view.Sadness, view.HasContact, view.Contact,
                    out Vector3 hand, out Quaternion rotation, out float freeLift, out float support, poised ? fade : 0f);

                // La main libre tient le cœur de la raquette en attente ; la raquette reste dans
                // la main, même quand le geste demandé dépasse la longueur du bras.
                model.Pose(hand, freeLift, hand + rotation * new Vector3(0f, 0.012f, 0.2f), support);
                // À l'impact, le tamis vise la balle depuis la main, là où le bras l'a vraiment menée.
                if (view.HasContact && sinceSwing >= 0f && sinceSwing < ContactHold)
                {
                    Vector3 toBall = view.Contact - model.Grip;
                    if (toBall.sqrMagnitude > 0.01f)
                    {
                        rotation = Quaternion.LookRotation(toBall.normalized, rotation * Vector3.up);
                    }

                    LastContactGap = Mathf.Abs(toBall.magnitude - RacketModel.HeadDistance);
                    ContactGapSum += LastContactGap;
                    ContactGapMax = Mathf.Max(ContactGapMax, LastContactGap);
                    ContactSamples++;
                }

                view.Racket.SetPositionAndRotation(model.Grip, rotation);

                view.WhiffAge += deltaTime;
                view.Trail.emitting = view.WhiffAge < WhiffTrailDuration;
            }
        }

        /// <summary>
        /// Position de la main et orientation de la raquette d'un personnage : attente, lancer du
        /// service, service, coup droit ou revers, joie. Tout est calculé d'après l'heure du match.
        /// </summary>
        static void PoseRacket(MatchEngine engine, Athlete athlete, Vector3 feet, float joy, float sad, bool hasContact,
            Vector3 contact, out Vector3 hand, out Quaternion rotation, out float freeLift, out float support, float poise = 0f)
        {
            // Sens dans lequel il regarde, le long du court.
            float facing = -athlete.Sign;
            float baseYaw = facing > 0f ? 0f : 180f;
            float side = athlete.HittingSide;

            // Attente : raquette devant soi, tête relevée, du côté où la balle arrive.
            Vector3 offset = new Vector3(side * 0.13f, 0.97f, 0.2f * facing);
            float yaw = YawFor(facing, side * -16f);
            float pitch = -30f;
            freeLift = 0f;
            support = 1f;

            double now = engine.SimTime;
            float sinceSwing = (float)(now - athlete.SwingTime);
            float sinceToss = (float)(now - athlete.TossTime);
            float duration = athlete.SwingWasServe ? ServeDuration : SwingDuration;

            if (sinceSwing >= 0f && sinceSwing < duration && hasContact)
            {
                // Frappe réussie. Le geste est reconnu à l'instant où la balle est frappée : la
                // raquette est donc sur la balle dès le début, puis accompagne et revient.
                float t = sinceSwing / duration;
                float swingSide = athlete.SwingWasServe ? side : athlete.SwingSide;
                Vector3 shoulder = feet + new Vector3(swingSide * 0.18f, 1.42f, 0f);
                Vector3 toBall = contact - shoulder;
                float reach = Mathf.Max(0.05f, toBall.magnitude);
                Vector3 contactHand = shoulder + toBall / reach * Mathf.Clamp(reach - RacketModel.HeadDistance, 0.12f, 0.63f);
                Quaternion contactRotation = Quaternion.LookRotation((contact - contactHand).normalized,
                    new Vector3(0f, athlete.SwingWasServe ? -0.6f : 0.25f, facing));

                Vector3 finishOffset = athlete.SwingWasServe
                    ? new Vector3(side * 0.02f, 1.0f, facing * 0.5f)
                    : new Vector3(swingSide * 0.04f, 1.45f, facing * 0.5f);
                Quaternion finishRotation = athlete.SwingWasServe
                    ? Quaternion.Euler(0f, YawFor(facing, 0f), 0f) * Quaternion.Euler(40f, 0f, 0f)
                    : Quaternion.Euler(0f, YawFor(facing, swingSide * -80f), 0f) * Quaternion.Euler(-72f, 0f, 0f);

                float hold = ContactHold / duration;
                float follow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hold, 0.6f, t));
                float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1f, t));
                Vector3 swingHand = Vector3.Lerp(contactHand, feet + finishOffset, follow);
                Quaternion swingRotation = Quaternion.Slerp(contactRotation, finishRotation, follow);
                Quaternion waiting = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
                hand = Vector3.Lerp(swingHand, feet + offset, back);
                rotation = Quaternion.Slerp(swingRotation, waiting, back);
                support = back;
                return;
            }

            if (sinceSwing >= 0f && sinceSwing < duration)
            {
                float t = sinceSwing / duration;

                // Le geste part vite et finit en accompagnement, puis revient à l'attente.
                float stroke = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.55f));
                float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, t));
                support = back;
                Vector3 swingOffset;
                float swingYaw;
                float swingPitch;
                if (athlete.SwingWasServe)
                {
                    // Service : la raquette passe derrière la tête, frappe au plus haut, puis descend.
                    float after = Mathf.Clamp01((stroke - 0.45f) / 0.55f);
                    swingOffset = new Vector3(side * Mathf.Lerp(0.26f, 0.02f, stroke),
                        stroke < 0.45f ? Mathf.Lerp(1.74f, 2.0f, stroke / 0.45f) : Mathf.Lerp(2.0f, 1.0f, after * after),
                        facing * Mathf.Lerp(-0.12f, 0.5f, stroke));

                    swingYaw = YawFor(facing, 0f);
                    swingPitch = stroke < 0.45f
                        ? Mathf.Lerp(-150f, -78f, stroke / 0.45f)
                        : Mathf.Lerp(-78f, 40f, (stroke - 0.45f) / 0.55f);
                }
                else
                {
                    // Coup droit ou revers : la raquette part de l'arrière, du côté de la balle, et traverse.
                    float swingSide = athlete.SwingSide;
                    swingOffset = new Vector3(swingSide * Mathf.Lerp(0.62f, 0.04f, stroke), Mathf.Lerp(0.92f, 1.45f, stroke),
                        facing * Mathf.Lerp(-0.24f, 0.5f, stroke));
                    swingYaw = YawFor(facing, swingSide * Mathf.Lerp(125f, -80f, stroke));
                    swingPitch = Mathf.Lerp(-12f, -72f, stroke);
                }

                offset = Vector3.Lerp(swingOffset, offset, back);
                yaw = Mathf.LerpAngle(swingYaw, yaw, back);
                pitch = Mathf.Lerp(swingPitch, pitch, back);
            }
            else if (sinceToss >= 0f && sinceToss < TossPoseDuration && athlete.SwingTime < athlete.TossTime)
            {
                // Balle lancée, pas encore frappée : bras libre levé, raquette armée derrière la tête.
                float arm = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(sinceToss / 0.3f));
                offset = Vector3.Lerp(offset, new Vector3(side * 0.26f, 1.74f, -0.12f * facing), arm);
                pitch = Mathf.Lerp(pitch, -150f, arm);
                yaw = YawFor(facing, 0f);
                freeLift = arm;
                support = 1f - arm;
            }
            else if (Incoming(engine, athlete, out float prepare) && joy <= 0f && sad <= 0f)
            {
                // La balle arrive : la raquette part en arrière du côté de la frappe, prête à traverser.
                offset = Vector3.Lerp(offset, new Vector3(side * 0.56f, 0.95f, -0.2f * facing), prepare);
                yaw = Mathf.LerpAngle(yaw, YawFor(facing, side * 112f), prepare);
                pitch = Mathf.Lerp(pitch, -14f, prepare);
                support = 1f - prepare;
            }
            else if (joy > 0f)
            {
                // Joie : raquette et bras libre levés.
                // Raquette brandie ; le bras pompe, le poing libre aussi.
                float pump = 0.5f + 0.5f * Mathf.Sin((float)now * 9.5f + athlete.Index);
                offset = Vector3.Lerp(offset, new Vector3(side * 0.4f, 1.94f - 0.16f * pump, 0.05f * facing), joy);
                pitch = Mathf.Lerp(pitch, -88f, joy);
                freeLift = joy * (0.7f + 0.3f * pump);
                support = 1f - joy;
            }
            else if (poise > 0f)
            {
                // Poing serré : la raquette basse le long du corps, tête vers le sol, le poing libre devant la poitrine,
                // secoué de petits coups secs.
                float shake = Mathf.Abs(Mathf.Sin((float)now * 8f + athlete.Index));
                offset = Vector3.Lerp(offset, new Vector3(side * 0.44f, 0.76f, -0.02f * facing), poise);
                pitch = Mathf.Lerp(pitch, 42f, poise);
                yaw = Mathf.LerpAngle(yaw, YawFor(facing, side * 14f), poise);
                freeLift = poise * (0.46f + 0.1f * shake);
                support = 1f - poise;
            }
            else if (sad > 0f)
            {
                // Déception : la raquette pend au bout du bras.
                offset = Vector3.Lerp(offset, new Vector3(side * 0.3f, 0.74f, 0.1f * facing), sad);
                pitch = Mathf.Lerp(pitch, 62f, sad);
                yaw = Mathf.LerpAngle(yaw, YawFor(facing, side * 20f), sad);
                support = 1f - sad;
            }

            hand = feet + offset;
            rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
        }

        /// <summary>Vrai quand la balle vient vers ce joueur ; « prepare » monte de 0 à 1 à mesure qu'elle approche.</summary>
        static bool Incoming(MatchEngine engine, Athlete athlete, out float prepare)
        {
            prepare = 0f;
            if (!engine.BallActive || engine.BallDead || engine.CurrentPhase != MatchEngine.Phase.Rally)
            {
                return false;
            }

            BallState ball = engine.Ball;
            float speed = ball.Velocity.z * athlete.Sign;
            if (speed < 1f || Mathf.Abs(ball.Position.x - athlete.Position.x) > 3.5f)
            {
                return false;
            }

            float arrival = (athlete.Position.z - ball.Position.z) * athlete.Sign / speed;
            if (arrival < -0.05f)
            {
                return false;
            }

            prepare = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.8f, arrival));
            return prepare > 0f;
        }

        /// <summary>Angle autour de la verticale d'une raquette, donné pour un joueur qui regarde vers +z.</summary>
        static float YawFor(float facing, float yaw)
        {
            return facing > 0f ? yaw : 180f - yaw;
        }

        /// <summary>
        /// Une caméra par vue. Chacune se tient derrière son camp, accompagne un peu ses joueurs
        /// sur la largeur, et recule à peine quand ils frappent fort.
        /// </summary>
        // ---------------------------------------------------------------- Survol d'ouverture

        /// <summary>Fin de chacun des trois plans du survol, en secondes depuis son début.</summary>
        const float IntroHighEnd = 4.6f;
        const float IntroCrowdEnd = 8.4f;

        bool introWasActive;
        int introShot = -1;

        static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Survol d'ouverture, comme à la télévision : un plan d'hélicoptère qui tourne au-dessus du
        /// stade en descendant, un passage de drone au ras de la tribune qui se lève, puis la caméra
        /// plonge par-dessus le public du fond et vient se poser derrière le joueur, à sa place de jeu.
        /// </summary>
        void PlaceIntroShot(Camera view, float time)
        {
            int shot = time < IntroHighEnd ? 0 : (time < IntroCrowdEnd ? 1 : 2);
            if (shot != introShot)
            {
                // Le public salue chaque plan : debout quand le drone passe au-dessus de lui.
                introShot = shot;
                decorAnimator.Cheer(shot == 1 ? 3f : 2f);
            }

            Vector3 from;
            Quaternion rotation;
            float fieldOfView;
            if (shot == 0)
            {
                float t = time / IntroHighEnd;
                float e = Mathf.Lerp(t, Ease(t), 0.5f);
                // Assez près pour regarder dans le stade, pas autour : l'extérieur n'est pas décoré.
                float angle = Mathf.Deg2Rad * Mathf.Lerp(-24f, 8f, e);
                float radius = Mathf.Lerp(44f, 36f, e);
                from = new Vector3(Mathf.Sin(angle) * radius, Mathf.Lerp(22f, 15f, e), -Mathf.Cos(angle) * radius);

                // Visée basse : l'horizon et le pré autour du stade restent hors de l'image.
                rotation = Quaternion.LookRotation(new Vector3(0f, 0f, Mathf.Lerp(-3f, 1f, e)) - from);
                fieldOfView = 40f;
            }
            else if (shot == 1)
            {
                float t = (time - IntroHighEnd) / (IntroCrowdEnd - IntroHighEnd);
                float e = Mathf.Lerp(t, Ease(t), 0.4f);
                // Au ras de la tribune de droite, passé la tente blanche, vers la bannière du fond.
                from = Vector3.Lerp(new Vector3(11.4f, 7f, -10.5f), new Vector3(9.6f, 5.9f, 15f), e);
                Vector3 target = Vector3.Lerp(new Vector3(-1.5f, 1.2f, 2f), new Vector3(-3.5f, 2.4f, 31f), e);
                rotation = Quaternion.LookRotation(target - from) * Quaternion.Euler(0f, 0f, Mathf.Lerp(-5f, 2f, e));
                fieldOfView = 52f;
            }
            else
            {
                float t = (time - IntroCrowdEnd) / (RallyController.IntroDuration - IntroCrowdEnd);
                float e = Ease(t);
                var start = new Vector3(0f, 11.5f, -35f);
                from = Vector3.Lerp(start, homePosition, e);
                Quaternion startRotation = Quaternion.LookRotation(new Vector3(0f, 0.5f, -2f) - start);
                rotation = Quaternion.Slerp(startRotation, homeRotation, e);
                fieldOfView = Mathf.Lerp(48f, homeFieldOfView, e);
            }

            view.fieldOfView = fieldOfView;
            view.transform.SetPositionAndRotation(from, rotation);
        }

        void UpdateCameras(MatchEngine engine, float deltaTime)
        {
            if (rally.IntroActive && !FreeCamera)
            {
                // Une seule image, plein écran, même quand le match se jouera en écran scindé.
                introWasActive = true;
                views[1].enabled = false;
                views[0].rect = new Rect(0f, 0f, 1f, 1f);
                focusOf[0] = 0f;
                focusOf[1] = 0f;
                PlaceIntroShot(views[0], rally.IntroTime);
                return;
            }

            if (introWasActive)
            {
                // Le match reprend ses caméras d'un coup, sans glisser depuis le dernier plan.
                introWasActive = false;
                introShot = -1;
                for (int i = 0; i < cameraOffsets.Length; i++)
                {
                    cameraOffsets[i] = 0f;
                    cameraRetreats[i] = 0f;
                }
            }

            bool split = rally.ViewCount == 2;
            views[1].enabled = split;
            views[0].rect = split ? new Rect(0f, 0f, 0.5f, 1f) : new Rect(0f, 0f, 1f, 1f);
            views[1].rect = new Rect(0.5f, 0f, 0.5f, 1f);

            // Plan sur le public : seulement balle morte, après l'annonce du jeu.
            if (crowdShotAt >= 0f && engine.CurrentPhase != MatchEngine.Phase.PointOver)
            {
                crowdShotAt = -1f;
            }

            UpdateBigPoint(engine);
            for (int i = 0; i < views.Length; i++)
            {
                focusOf[i] = 0f;
            }

            // D'abord un gros plan sur le joueur de chaque vue, puis la tribune.
            bool heroShot = crowdShotAt >= 0f && Time.time >= crowdShotAt && Time.time < crowdShotAt + HeroShotDuration;
            bool crowdShot = crowdShotAt >= 0f && Time.time >= crowdShotAt + HeroShotDuration;
            if (FreeCamera)
            {
                return;
            }

            float wantedLight = heroShot || ForcedCloseup >= 0 ? FaceLightCloseup : FaceLight;
            foreach (Light light in faceLights)
            {
                if (light != null)
                {
                    light.intensity = Mathf.MoveTowards(light.intensity, wantedLight, deltaTime * 1.5f);
                }
            }

            if (ForcedCloseup >= 0 && ForcedCloseup < athletes.Length)
            {
                PlaceHeroShot(views[0], athletes[ForcedCloseup], Time.time % 6f);
                return;
            }

            if (crowdShot && !crowdShotStarted)
            {
                crowdShotStarted = true;
                decorAnimator.Cheer(3f);
                confetti.Burst(new Vector3(CrowdShotSide * 8.5f, 5.2f, CrowdShotEnd(0) * 6.5f), 1f);
                if (split)
                {
                    crowdConfetti.Burst(new Vector3(CrowdShotSide * 8.5f, 5.2f, CrowdShotEnd(1) * 6.5f), 1f);
                }
            }

            for (int i = 0; i < (split ? 2 : 1); i++)
            {
                if (crowdShot)
                {
                    PlaceCrowdShot(views[i], i, Time.time - crowdShotAt - HeroShotDuration);
                    continue;
                }

                int team = rally.ViewTeam(i);
                if (BigPointShot && (!split || team == bigPointTeam))
                {
                    Athlete[] winners = engine.Team(bigPointTeam);
                    PlaceBigPointShot(views[i], athletes[winners[heroPick % winners.Length].Index], Time.unscaledTime - bigPointAt);
                    continue;
                }

                if (heroShot)
                {
                    // Vue entière : le vainqueur. Écran scindé : chaque moitié montre son joueur.
                    Athlete[] squad = engine.Team(split ? team : crowdShotTeam);
                    PlaceHeroShot(views[i], athletes[squad[heroPick % squad.Length].Index], Time.time - crowdShotAt);
                    continue;
                }

                float mirror = team == 0 ? 1f : -1f;

                // Le camp d'en face voit le court depuis l'autre bout : même cadrage, retourné.
                Vector3 position;
                Quaternion rotation;
                bool close = split && engine.Mode != MatchMode.Doubles;
                if (close)
                {
                    position = DuelCameraPosition;
                    rotation = Quaternion.LookRotation(DuelCameraTarget - DuelCameraPosition);
                }
                else if (split)
                {
                    position = SplitCameraPosition;
                    rotation = Quaternion.LookRotation(SplitCameraTarget - SplitCameraPosition);
                }
                else
                {
                    position = homePosition;
                    rotation = homeRotation;
                }

                if (mirror < 0f)
                {
                    position = new Vector3(-position.x, position.y, -position.z);
                    rotation = Quaternion.Euler(0f, 180f, 0f) * rotation;
                }

                float follow = 0f;
                Athlete[] members = engine.Team(team);
                foreach (Athlete athlete in members)
                {
                    follow += athlete.Position.x / members.Length;
                }

                // Une demi-vue est étroite : la caméra suit ses joueurs de plus près.
                float target = follow * (close ? 0.75f : (split ? 0.5f : (Palette.Evening ? 0.7f : 0.45f)));
                if (rally.Attract)
                {
                    // Derrière l'accueil, la caméra se promène doucement.
                    target = 2.4f * Mathf.Sin(Time.unscaledTime * 0.22f);
                }

                cameraOffsets[i] = Mathf.Lerp(cameraOffsets[i], target, 1f - Mathf.Exp(-4f * deltaTime));

                // Quand un joueur recule loin derrière sa ligne de fond, la caméra recule avec lui,
                // sans passer derrière le mur : il reste entier dans l'image.
                float deepest = 0f;
                foreach (Athlete athlete in members)
                {
                    deepest = Mathf.Max(deepest, Mathf.Abs(athlete.Position.z) - (config.courtLength * 0.5f + 0.6f));
                }

                float room = Mathf.Max(0f, 24.9f - Mathf.Abs(position.z));
                cameraRetreats[i] = Mathf.Lerp(cameraRetreats[i], Mathf.Clamp(deepest, 0f, room), 1f - Mathf.Exp(-3f * deltaTime));
                Vector3 backward = -(rotation * Vector3.forward);
                backward.y = 0f;
                position += backward.normalized * cameraRetreats[i];
                Camera view = views[i];
                view.fieldOfView = close ? DuelFieldOfView : (split ? SplitFieldOfView : homeFieldOfView);
                view.transform.SetPositionAndRotation(
                    position + new Vector3(cameraOffsets[i], 0f, 0f) - (rotation * Vector3.forward) * effects.RecoilOf(team),
                    rotation);
            }
        }
    }
}
