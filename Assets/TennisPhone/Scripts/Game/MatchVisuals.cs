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
        const float ServeDuration = 0.55f;
        const float TossPoseDuration = 2.2f;
        const float CelebrationDuration = 1.7f;

        // Plan de coupe sur le public après un jeu gagné : la caméra quitte le court un instant,
        // le temps de voir la tribune sauter et lever ses pancartes. Il se passe comme toute annonce.
        const float CrowdShotDelay = 1.1f;
        const float CrowdShotFieldOfView = 46f;

        // Cadrage en écran scindé : chaque moitié est plus haute que large, la caméra monte et s'ouvre.
        // Vues scindées. En double, la caméra recule pour montrer les deux partenaires ; en duel,
        // elle se rapproche de son joueur et le suit sur la largeur.
        const float SplitFieldOfView = 46f;
        static readonly Vector3 SplitCameraPosition = new Vector3(0f, 5.4f, -23.2f);
        static readonly Vector3 SplitCameraTarget = new Vector3(0f, 0f, -2.5f);
        const float DuelFieldOfView = 48f;
        static readonly Vector3 DuelCameraPosition = new Vector3(0f, 4.7f, -21.2f);
        static readonly Vector3 DuelCameraTarget = new Vector3(0f, 0.3f, -1f);

        [Tooltip("Décor et lumière : stade de jour, ou soir des lampions.")]
        [SerializeField] Ambiance ambiance = Ambiance.Jour;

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
        }

        RallyController rally;
        GameplayConfig config;
        MatchEngine builtFor;
        AthleteView[] athletes = new AthleteView[0];

        readonly Camera[] views = new Camera[2];
        readonly float[] cameraOffsets = new float[2];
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
            Atmosphere.Apply(ambiance, main, sun);
            Atmosphere.ApplyShadowQuality();
            main.farClipPlane = DecorBuilder.SkyDistance + 60f;

            // Seconde caméra, pour l'écran scindé : mêmes réglages, sans écoute du son.
            var second = new GameObject("Caméra du camp d'en face").AddComponent<Camera>();
            second.CopyFrom(main);
            second.enabled = false;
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
                CharacterLook look = CharacterModel.LookFor(athlete.Team, athlete.Seat);
                var view = new AthleteView
                {
                    Athlete = athlete,
                    Model = CharacterModel.Build("Joueur " + (i + 1), look, athlete.Handedness, athlete.Team == 1),
                };

                view.Racket = RacketModel.Build(look.Accent, out view.Strings);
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
            if (!bounce.Live || !bounce.First)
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
            crowdShotAt = -1f;
            decorAnimator.Calm();
        }

        void OnPointEnded(PointInfo point)
        {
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
            celebrationStart = Time.time;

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
            var position = new Vector3(side * 3.4f, 1.15f, end * 10.5f);
            var target = new Vector3(side * 10.4f, 1.75f, end * 5.2f);
            Vector3 forward = (target - position).normalized;
            view.fieldOfView = CrowdShotFieldOfView;
            view.transform.SetPositionAndRotation(position + forward * (0.45f * elapsed), Quaternion.LookRotation(forward));
        }

        // ---------------------------------------------------------------- Chaque image

        void LateUpdate()
        {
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
            UpdateBall(engine, deltaTime);
            UpdateMarks(deltaTime);
            UpdateAthletes(engine, deltaTime);
            effects.Update(deltaTime);
            confetti.Update(deltaTime);
            crowdConfetti.Update(deltaTime);
            UpdateCameras(engine, deltaTime);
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
            if (celebration > CelebrationDuration)
            {
                celebratingTeam = -1;
            }

            foreach (AthleteView view in athletes)
            {
                Athlete athlete = view.Athlete;
                Vector3 position = athlete.Position;
                if (!view.HasLastPosition)
                {
                    view.LastPosition = position;
                    view.HasLastPosition = true;
                }

                // Le camp qui vient de marquer saute de joie, le bras levé.
                bool happy = athlete.Team == celebratingTeam;
                float fade = happy ? Mathf.Clamp01((CelebrationDuration - celebration) * 3f) : 0f;
                float hop = happy ? 0.24f * fade * Mathf.Abs(Mathf.Sin(celebration * 8f + athlete.Index)) : 0f;

                view.Model.Move(position, (position - view.LastPosition) / deltaTime, deltaTime, hop);
                view.LastPosition = position;

                PoseRacket(engine, athlete, position + Vector3.up * hop, fade, out Vector3 hand, out Quaternion rotation,
                    out float freeLift);
                view.Racket.SetPositionAndRotation(hand, rotation);
                view.Model.Pose(hand, freeLift);

                view.WhiffAge += deltaTime;
                view.Trail.emitting = view.WhiffAge < WhiffTrailDuration;
            }
        }

        /// <summary>
        /// Position de la main et orientation de la raquette d'un personnage : attente, lancer du
        /// service, service, coup droit ou revers, joie. Tout est calculé d'après l'heure du match.
        /// </summary>
        static void PoseRacket(MatchEngine engine, Athlete athlete, Vector3 feet, float joy, out Vector3 hand,
            out Quaternion rotation, out float freeLift)
        {
            // Sens dans lequel il regarde, le long du court.
            float facing = -athlete.Sign;
            float baseYaw = facing > 0f ? 0f : 180f;
            float side = athlete.HittingSide;

            // Attente : raquette devant soi, tête relevée, du côté où la balle arrive.
            Vector3 offset = new Vector3(side * 0.35f, 0.95f, 0.15f * facing);
            float yaw = YawFor(facing, side * 18f);
            float pitch = -50f;
            freeLift = 0f;

            double now = engine.SimTime;
            float sinceSwing = (float)(now - athlete.SwingTime);
            float sinceToss = (float)(now - athlete.TossTime);
            float duration = athlete.SwingWasServe ? ServeDuration : SwingDuration;

            if (sinceSwing >= 0f && sinceSwing < duration)
            {
                float t = sinceSwing / duration;

                // Le geste part vite et finit en accompagnement, puis revient à l'attente.
                float stroke = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.55f));
                float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, t));
                Vector3 swingOffset;
                float swingYaw;
                float swingPitch;
                if (athlete.SwingWasServe)
                {
                    // Service : la raquette passe derrière la tête, frappe au plus haut, puis descend.
                    swingOffset = new Vector3(side * Mathf.Lerp(0.3f, 0.1f, stroke), Mathf.Lerp(1.5f, 1.05f, stroke * stroke),
                        facing * Mathf.Lerp(-0.05f, 0.45f, stroke));
                    if (stroke < 0.45f)
                    {
                        swingOffset.y = Mathf.Lerp(1.5f, 1.8f, stroke / 0.45f);
                    }

                    swingYaw = YawFor(facing, 0f);
                    swingPitch = stroke < 0.45f
                        ? Mathf.Lerp(-150f, -78f, stroke / 0.45f)
                        : Mathf.Lerp(-78f, 40f, (stroke - 0.45f) / 0.55f);
                }
                else
                {
                    // Coup droit ou revers : la raquette part de l'arrière, du côté de la balle, et traverse.
                    float swingSide = athlete.SwingSide;
                    swingOffset = new Vector3(swingSide * Mathf.Lerp(0.5f, 0.02f, stroke), Mathf.Lerp(0.82f, 1.28f, stroke),
                        facing * Mathf.Lerp(-0.15f, 0.42f, stroke));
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
                offset = Vector3.Lerp(offset, new Vector3(side * 0.3f, 1.5f, -0.05f * facing), arm);
                pitch = Mathf.Lerp(pitch, -150f, arm);
                yaw = YawFor(facing, 0f);
                freeLift = arm;
            }
            else if (joy > 0f)
            {
                // Joie : raquette et bras libre levés.
                offset = Vector3.Lerp(offset, new Vector3(side * 0.42f, 1.55f, 0.05f * facing), joy);
                pitch = Mathf.Lerp(pitch, -88f, joy);
                freeLift = joy;
            }

            hand = feet + offset;
            rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f);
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
        void UpdateCameras(MatchEngine engine, float deltaTime)
        {
            bool split = rally.ViewCount == 2;
            views[1].enabled = split;
            views[0].rect = split ? new Rect(0f, 0f, 0.5f, 1f) : new Rect(0f, 0f, 1f, 1f);
            views[1].rect = new Rect(0.5f, 0f, 0.5f, 1f);

            // Plan sur le public : seulement balle morte, après l'annonce du jeu.
            if (crowdShotAt >= 0f && engine.CurrentPhase != MatchEngine.Phase.PointOver)
            {
                crowdShotAt = -1f;
            }

            bool crowdShot = crowdShotAt >= 0f && Time.time >= crowdShotAt;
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
                    PlaceCrowdShot(views[i], i, Time.time - crowdShotAt);
                    continue;
                }

                int team = rally.ViewTeam(i);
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
                float target = follow * (close ? 0.75f : (split ? 0.5f : 0.45f));
                if (rally.Attract)
                {
                    // Derrière l'accueil, la caméra se promène doucement.
                    target = 2.4f * Mathf.Sin(Time.unscaledTime * 0.22f);
                }

                cameraOffsets[i] = Mathf.Lerp(cameraOffsets[i], target, 1f - Mathf.Exp(-4f * deltaTime));
                Camera view = views[i];
                view.fieldOfView = close ? DuelFieldOfView : (split ? SplitFieldOfView : homeFieldOfView);
                view.transform.SetPositionAndRotation(
                    position + new Vector3(cameraOffsets[i], 0f, 0f) - (rotation * Vector3.forward) * effects.RecoilOf(team),
                    rotation);
            }
        }
    }
}
