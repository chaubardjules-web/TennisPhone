using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Écrans du jeu, dessinés par-dessus le court :
    /// - accueil : choix du nombre de joueurs, longueur du match, niveau, « Jouer », et « Inviter » qui
    ///   montre les codes à scanner ;
    /// - match : le score, et rien d'autre que de brèves annonces balle morte ;
    /// - résultat : vainqueur et chiffres du set.
    /// Tout se choisit au clavier, à la souris ou depuis un téléphone. Les consignes de jeu sont
    /// sur le téléphone de chaque joueur, pas sur l'écran.
    /// Les tailles sont en pixels d'une référence de 720 px de haut.
    /// </summary>
    [RequireComponent(typeof(RallyController))]
    public sealed class RallyHud : MonoBehaviour
    {
        const float ReferenceHeight = 720f;
        const float Margin = 20f;
        const float MessagePop = 0.12f;
        const float MessageFade = 0.25f;
        const float GameFlashDuration = 1f;
        const float SpeedDuration = 1.1f;
        const float TossHintDelay = 3.5f;
        const float NameTagDuration = 2.2f;

        /// <summary>Nom du tournoi affiché à l'accueil.</summary>
        const string Title = "DIGITAL OPEN";

        RallyController rally;
        PhoneLink link;
        MatchVisuals visuals;
        Texture2D controllerQr;
        string controllerQrUrl;
        Texture2D setupQr;
        string setupQrUrl;
        Texture2D wifiQr;
        string wifiQrCode;

        // Annonces : une à la fois, les suivantes attendent leur tour.
        readonly List<Announcement> queue = new List<Announcement>();
        Announcement message;
        bool hasMessage;
        float messageStart;
        float messageEnd;

        int gameFlashSide = -1;
        float gameFlashTime = -10f;

        // Vitesse de la dernière frappe de chaque camp, affichée un instant dans sa vue.
        readonly string[] speedText = new string[2];
        readonly float[] speedTime = { -10f, -10f };
        readonly bool[] speedPerfect = new bool[2];

        float width;
        float uiScale = 1f;

        void Awake()
        {
            rally = GetComponent<RallyController>();
            link = GetComponent<PhoneLink>();
            visuals = GetComponent<MatchVisuals>();
        }

        void OnEnable()
        {
            rally.Announced += OnAnnounced;
            rally.BallHit += OnBallHit;
            rally.PointEnded += OnPointEnded;
            rally.PauseSkipped += ClearMessages;
            rally.ScreenChanged += ClearMessages;
        }

        void OnDisable()
        {
            rally.Announced -= OnAnnounced;
            rally.BallHit -= OnBallHit;
            rally.PointEnded -= OnPointEnded;
            rally.PauseSkipped -= ClearMessages;
            rally.ScreenChanged -= ClearMessages;
        }

        void OnDestroy()
        {
            if (controllerQr != null)
            {
                Destroy(controllerQr);
            }

            if (setupQr != null)
            {
                Destroy(setupQr);
            }
        }

        // ---------------------------------------------------------------- Événements

        void OnAnnounced(Announcement announcement)
        {
            if (rally.Screen != GameScreen.Match || string.IsNullOrEmpty(announcement.Title))
            {
                return;
            }

            if (hasMessage && message.Persistent)
            {
                hasMessage = false;
            }

            queue.Add(announcement);
        }

        void OnBallHit(HitInfo hit)
        {
            if (!hit.Human || rally.Screen != GameScreen.Match || !rally.Config.hudShowSpeed)
            {
                return;
            }

            speedText[hit.Team] = Mathf.RoundToInt(hit.Speed * 3.6f) + " km/h";
            speedPerfect[hit.Team] = hit.Perfect;
            speedTime[hit.Team] = Time.unscaledTime;
        }

        void OnPointEnded(PointInfo point)
        {
            if (point.Result != ScoreEvent.Point)
            {
                gameFlashSide = point.WinnerTeam;
                gameFlashTime = Time.unscaledTime;
            }
        }

        void ClearMessages()
        {
            queue.Clear();
            hasMessage = false;
        }

        void Update()
        {
            float now = Time.unscaledTime;
            if (hasMessage && !message.Persistent && now >= messageEnd)
            {
                hasMessage = false;
            }

            if (!hasMessage && queue.Count > 0)
            {
                message = queue[0];
                queue.RemoveAt(0);
                hasMessage = true;
                messageStart = now;
                messageEnd = now + Mathf.Max(0.5f, message.Duration);
            }
        }

        // ---------------------------------------------------------------- Dessin

        void OnGUI()
        {
            MatchEngine engine = rally.Engine;
            if (engine == null || engine.Score == null)
            {
                return;
            }

            uiScale = Screen.height / ReferenceHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));
            width = Screen.width / uiScale;
            HudSkin.Alpha = 1f;

            switch (rally.Screen)
            {
                case GameScreen.Menu:
                    DrawMenu();
                    break;
                case GameScreen.Match:
                    DrawMatch(engine);
                    break;
                case GameScreen.Results:
                    DrawResults(engine);
                    break;
            }

            HudSkin.Alpha = 1f;
        }

        /// <summary>Zone d'une vue à l'écran, en pixels de référence.</summary>
        Rect ViewArea(int view)
        {
            return rally.ViewCount == 2
                ? new Rect(view * width * 0.5f, 0f, width * 0.5f, ReferenceHeight)
                : new Rect(0f, 0f, width, ReferenceHeight);
        }

        static Color TeamColor(int team)
        {
            return team == 0 ? Palette.Framboise : Palette.Lavande;
        }

        bool Clicked(Rect area)
        {
            Event current = Event.current;
            if (current.type == EventType.MouseDown && current.button == 0 && area.Contains(current.mousePosition))
            {
                current.Use();
                return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- Match

        readonly Texture2D[] introLogos = new Texture2D[3];
        bool introLogosLoaded;

        /// <summary>
        /// Habillage du survol d'ouverture, comme un générique de retransmission : le nom du tournoi
        /// et l'affiche du match en bas à gauche, les trois partenaires en bas à droite. Rien d'autre.
        /// </summary>
        void DrawIntro(MatchEngine engine)
        {
            float time = rally.IntroTime;
            float alpha = Mathf.Clamp01((time - 0.5f) / 0.6f) * Mathf.Clamp01((RallyController.IntroDuration - 0.4f - time) / 0.7f);
            if (alpha <= 0f)
            {
                return;
            }

            HudSkin.Alpha = alpha;
            float slide = (1f - Mathf.Clamp01((time - 0.5f) / 0.7f)) * 28f;
            Color ink = Palette.WithAlpha(Palette.Encre, 0.86f);

            // L'affiche : tournoi, lieu, joueurs.
            var card = new Rect(Margin + 12f - slide, ReferenceHeight - Margin - 144f, 500f, 132f);
            HudSkin.Panel(card, ink, 16f);
            HudSkin.Panel(new Rect(card.x, card.y + 18f, 6f, card.height - 36f), Palette.Moutarde, 3f);
            HudSkin.Label(new Rect(card.x + 26f, card.y + 12f, card.width - 40f, 22f), "EN DIRECT  ·  COURT CENTRAL",
                HudSkin.Text(HudFont.SemiBold, 14, TextAnchor.MiddleLeft), Palette.Moutarde);
            HudSkin.Label(new Rect(card.x + 24f, card.y + 30f, card.width - 40f, 56f), "DIGITAL OPEN",
                HudSkin.Text(HudFont.ExtraBold, 46, TextAnchor.MiddleLeft), Palette.Creme);

            GUIStyle names = HudSkin.Text(HudFont.ExtraBold, 21, TextAnchor.MiddleLeft);
            GUIStyle versus = HudSkin.Text(HudFont.SemiBold, 15, TextAnchor.MiddleLeft);
            float x = card.x + 26f;
            float y = card.y + 90f;
            for (int team = 0; team < 2; team++)
            {
                HudSkin.Panel(new Rect(x, y + 9f, 12f, 12f), TeamColor(team), 6f);
                x += 20f;
                string name = rally.TeamName(team);
                float w = HudSkin.Measure(name, names).x;
                HudSkin.Label(new Rect(x, y, w + 8f, 30f), name, names, Palette.Blanc);
                x += w + 14f;
                if (team == 0)
                {
                    HudSkin.Label(new Rect(x, y + 1f, 30f, 30f), "vs", versus, Palette.Moutarde);
                    x += HudSkin.Measure("vs", versus).x + 14f;
                }
            }

            // Les partenaires : les trois logos, clairs sur fond sombre.
            if (!introLogosLoaded)
            {
                introLogosLoaded = true;
                introLogos[0] = Resources.Load<Texture2D>("Textures/logo_deloitte_digital");
                introLogos[1] = Resources.Load<Texture2D>("Textures/logo_pierre_fabre");
                introLogos[2] = Resources.Load<Texture2D>("Textures/logo_polaris");
            }

            const float logoHeight = 40f;
            const float gap = 30f;
            float total = 0f;
            foreach (Texture2D logo in introLogos)
            {
                if (logo != null)
                {
                    total += logoHeight * SignBuilder.LogoAspect(logo.name) + gap;
                }
            }

            if (total > 0f)
            {
                var band = new Rect(width - Margin - 12f - total - 14f + slide, ReferenceHeight - Margin - 82f, total + 14f, 70f);
                HudSkin.Panel(band, ink, 16f);
                float lx = band.x + gap * 0.5f + 7f;
                Color previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                foreach (Texture2D logo in introLogos)
                {
                    if (logo == null)
                    {
                        continue;
                    }

                    float w = logoHeight * SignBuilder.LogoAspect(logo.name);
                    GUI.DrawTexture(new Rect(lx, band.y + (band.height - logoHeight) * 0.5f, w, logoHeight), logo, ScaleMode.StretchToFill, true);
                    lx += w + gap;
                }

                GUI.color = previous;
            }

            HudSkin.Alpha = 1f;
        }

        void DrawMatch(MatchEngine engine)
        {
            if (rally.IntroActive)
            {
                DrawIntro(engine);
                if (rally.Paused)
                {
                    DrawPause();
                }

                return;
            }

            if (rally.ViewCount == 2)
            {
                // Trait de séparation entre les deux vues.
                HudSkin.Panel(new Rect(width * 0.5f - 2f, 0f, 4f, ReferenceHeight), Palette.Encre, 0f);
            }

            DrawScoreboard(engine, new Rect(width * 0.5f - 190f, Margin, 380f, 96f));

            for (int view = 0; view < rally.ViewCount; view++)
            {
                Rect area = ViewArea(view);
                int team = rally.ViewTeam(view);
                DrawNameTags(engine, view, area);
                DrawSpeed(team, area);
                DrawTossHint(engine, team, area);
            }

            DrawMessage();
            if (rally.Paused)
            {
                DrawPause();
            }
        }

        void DrawScoreboard(MatchEngine engine, Rect area)
        {
            MatchScore score = engine.Score;
            HudSkin.Panel(area, HudSkin.Slate, 18f);

            GUIStyle name = HudSkin.Text(HudFont.SemiBold, 22, TextAnchor.MiddleLeft);
            GUIStyle digit = HudSkin.Text(HudFont.ExtraBold, 30, TextAnchor.MiddleCenter);
            float rowHeight = (area.height - 12f) * 0.5f;
            float flash = Mathf.Clamp01(1f - (Time.unscaledTime - gameFlashTime) / GameFlashDuration);

            for (int team = 0; team < 2; team++)
            {
                var row = new Rect(area.x + 8f, area.y + 6f + team * rowHeight, area.width - 16f, rowHeight);

                // Pastille de la couleur du camp, et balle jaune devant celui qui sert.
                HudSkin.Disc(new Vector2(row.x + 14f, row.center.y), 14f, TeamColor(team));
                if (score.Server == team && !score.IsOver)
                {
                    HudSkin.Disc(new Vector2(row.x + 36f, row.center.y), 11f, Palette.JauneBalle);
                }

                HudSkin.Label(new Rect(row.x + 50f, row.y, row.width - 190f, row.height), rally.TeamName(team), name, Palette.Creme);

                // Jeux, puis points du jeu en cours.
                var games = new Rect(row.xMax - 132f, row.y + 4f, 56f, row.height - 8f);
                Color cell = Palette.Cellule;
                if (team == gameFlashSide && flash > 0f)
                {
                    cell = Color.Lerp(Palette.Cellule, Palette.Moutarde, flash);
                }

                HudSkin.Panel(games, cell, 10f);
                HudSkin.Label(games, score.Games(team).ToString(), digit, Palette.Creme);

                var points = new Rect(row.xMax - 70f, row.y + 4f, 66f, row.height - 8f);
                HudSkin.Panel(points, Palette.Creme, 10f);
                HudSkin.Label(points, score.IsOver ? "–" : score.PointText(team), digit, Palette.Encre);
            }
        }

        /// <summary>Au moment de servir, le nom de chaque joueur s'affiche un instant au-dessus de son personnage.</summary>
        void DrawNameTags(MatchEngine engine, int view, Rect area)
        {
            if (visuals == null || engine.CurrentPhase != MatchEngine.Phase.PreServe || engine.PhaseElapsed > NameTagDuration
                || rally.PlayerCount < 2)
            {
                return;
            }

            Camera camera = visuals.View(view);
            if (camera == null)
            {
                return;
            }

            GUIStyle style = HudSkin.Text(HudFont.SemiBold, 18, TextAnchor.MiddleCenter);
            HudSkin.Alpha = Mathf.Clamp01((NameTagDuration - engine.PhaseElapsed) * 3f);
            foreach (Athlete athlete in engine.Athletes)
            {
                if (!athlete.Human)
                {
                    continue;
                }

                Vector3 point = camera.WorldToScreenPoint(athlete.Position + Vector3.up * 2.15f);
                if (point.z <= 0f)
                {
                    continue;
                }

                float x = point.x / uiScale;
                float y = (Screen.height - point.y) / uiScale;
                string label = rally.AthleteName(athlete);
                float labelWidth = HudSkin.Measure(label, style).x + 24f;
                var tag = new Rect(x - labelWidth * 0.5f, y - 13f, labelWidth, 26f);
                if (tag.x >= area.x && tag.xMax <= area.xMax)
                {
                    HudSkin.Pill(tag, label, style, TeamColor(athlete.Team), Palette.Encre);
                }
            }

            HudSkin.Alpha = 1f;
        }

        /// <summary>Vitesse de la frappe, un instant, en bas de la vue du camp qui vient de frapper.</summary>
        void DrawSpeed(int team, Rect area)
        {
            float age = Time.unscaledTime - speedTime[team];
            if (age > SpeedDuration || speedText[team] == null)
            {
                return;
            }

            HudSkin.Alpha = Mathf.Clamp01((SpeedDuration - age) * 4f);
            GUIStyle style = HudSkin.Text(HudFont.ExtraBold, 26, TextAnchor.MiddleCenter);
            // Dans le coin : le joueur, vu de dos, occupe le bas du milieu de l'image.
            var pill = new Rect(area.xMax - 196f, area.yMax - 64f, 160f, 40f);
            bool perfect = speedPerfect[team];
            HudSkin.Pill(pill, speedText[team], style, perfect ? Palette.Moutarde : HudSkin.Slate,
                perfect ? Palette.Encre : Palette.Creme);
            HudSkin.Alpha = 1f;
        }

        /// <summary>Si le serveur tarde, un rappel discret : la consigne complète est sur son téléphone.</summary>
        void DrawTossHint(MatchEngine engine, int team, Rect area)
        {
            if (engine.CurrentPhase != MatchEngine.Phase.PreServe || engine.PhaseElapsed < TossHintDelay || rally.Paused)
            {
                return;
            }

            Athlete server = engine.Server;
            if (server == null || server.Team != team || !server.Human || server.Bot != null)
            {
                return;
            }

            int slot = RallyController.SlotOfAthlete(engine.Mode, server.Index);
            string text = rally.PhoneConnected(slot)
                ? rally.PlayerName(slot) + " : lève le téléphone pour lancer la balle"
                : "Flèche haut : lancer la balle, puis clic pour frapper";
            GUIStyle style = HudSkin.Text(HudFont.SemiBold, 20, TextAnchor.MiddleCenter);
            float textWidth = HudSkin.Measure(text, style).x + 36f;
            HudSkin.Pill(new Rect(area.center.x - textWidth * 0.5f, area.yMax - 64f, textWidth, 40f), text, style,
                HudSkin.Slate, Palette.Creme);
        }

        void DrawMessage()
        {
            if (!hasMessage)
            {
                return;
            }

            float now = Time.unscaledTime;
            float pop = Mathf.Clamp01((now - messageStart) / MessagePop);
            float fade = message.Persistent ? 1f : Mathf.Clamp01((messageEnd - now) / MessageFade);
            HudSkin.Alpha = Mathf.Min(pop, fade);

            Color background;
            Color text = Palette.Encre;
            switch (message.Tone)
            {
                case MessageTone.Good:
                    background = Palette.Menthe;
                    break;
                case MessageTone.Bad:
                    background = Palette.Corail;
                    break;
                case MessageTone.Accent:
                    background = Palette.Moutarde;
                    break;
                case MessageTone.Warning:
                    background = Palette.Orange;
                    break;
                default:
                    background = HudSkin.Slate;
                    text = Palette.Creme;
                    break;
            }

            GUIStyle title = HudSkin.Text(HudFont.ExtraBold, 40, TextAnchor.MiddleCenter);
            float titleWidth = HudSkin.Measure(message.Title, title).x + 56f;
            float grow = Mathf.Lerp(0.85f, 1f, pop);
            var pill = new Rect(width * 0.5f - titleWidth * grow * 0.5f, 134f, titleWidth * grow, 58f * grow);
            HudSkin.Pill(pill, message.Title, title, background, text);

            if (!string.IsNullOrEmpty(message.Subtitle) && message.Subtitle.Length <= 46)
            {
                GUIStyle subtitle = HudSkin.Text(HudFont.SemiBold, 20, TextAnchor.MiddleCenter);
                float subWidth = HudSkin.Measure(message.Subtitle, subtitle).x + 32f;
                HudSkin.Pill(new Rect(width * 0.5f - subWidth * 0.5f, pill.yMax + 8f, subWidth, 32f), message.Subtitle,
                    subtitle, HudSkin.Slate, Palette.Creme);
            }

            HudSkin.Alpha = 1f;
        }

        void DrawPause()
        {
            HudSkin.Panel(new Rect(0f, 0f, width, ReferenceHeight), Palette.WithAlpha(Palette.Encre, 0.55f), 0f);
            var card = new Rect(width * 0.5f - 230f, 250f, 460f, 200f);
            HudSkin.Panel(card, HudSkin.Slate, 26f);
            HudSkin.Label(new Rect(card.x, card.y + 22f, card.width, 64f), "PAUSE",
                HudSkin.Text(HudFont.ExtraBold, 52, TextAnchor.MiddleCenter), Palette.Creme);

            GUIStyle button = HudSkin.Text(HudFont.SemiBold, 22, TextAnchor.MiddleCenter);
            var resume = new Rect(card.x + 30f, card.y + 118f, 190f, 52f);
            var menu = new Rect(card.xMax - 220f, card.y + 118f, 190f, 52f);
            HudSkin.Pill(resume, "Reprendre  (P)", button, Palette.Menthe, Palette.Encre);
            HudSkin.Pill(menu, "Accueil  (Échap)", button, Palette.Cellule, Palette.Creme);
            if (Clicked(resume))
            {
                rally.Paused = false;
            }
            else if (Clicked(menu))
            {
                rally.BackToMenu();
            }
        }

        // ---------------------------------------------------------------- Accueil

        void DrawMenu()
        {
            // Un lobby : les joueurs sont dans la scène. L'écran ne porte que le titre, les prénoms,
            // le choix du match en bas à gauche, « Jouer » en bas à droite et le bouton « Inviter ».
            HudSkin.Fade(new Rect(0f, 0f, width, 200f), Palette.WithAlpha(Palette.Encre, 0.66f), false);
            HudSkin.Fade(new Rect(0f, ReferenceHeight - 260f, width, 260f), Palette.WithAlpha(Palette.Encre, 0.9f), true);

            // Un fond sombre derrière le titre : les pancartes du stade ne viennent pas s'y mêler.
            HudSkin.Panel(new Rect(-30f, -30f, 430f, 176f), Palette.WithAlpha(Palette.Encre, 0.78f), 30f);
            HudSkin.Label(new Rect(44f, 22f, 640f, 56f), Title, HudSkin.Text(HudFont.ExtraBold, 50, TextAnchor.MiddleLeft),
                Palette.Creme);
            DrawBrand(46f, 76f);

            // Prénom sous chaque personnage ; « VS » entre les deux camps.
            if (visuals != null && visuals.LobbyCount > 0)
            {
                GUIStyle tag = HudSkin.Text(HudFont.ExtraBold, 24, TextAnchor.MiddleCenter);
                for (int i = 0; i < visuals.LobbyCount; i++)
                {
                    int athlete = visuals.LobbyAthlete(i);
                    Vector2 feet = visuals.LobbyFeet(i) / uiScale;
                    bool human = rally.SeatHuman(athlete);
                    string name = rally.LobbyName(athlete).ToUpperInvariant();
                    float tagWidth = Mathf.Max(132f, HudSkin.Measure(name, tag).x + 62f);
                    var pill = new Rect(feet.x - tagWidth * 0.5f, feet.y + 10f, tagWidth, 42f);
                    HudSkin.Alpha = human ? 1f : 0.72f;
                    HudSkin.Panel(pill, human ? Palette.Creme : HudSkin.Slate, 21f);
                    HudSkin.Disc(new Vector2(pill.x + 21f, pill.center.y), 18f, TeamColor(athlete % 2));
                    HudSkin.Label(new Rect(pill.x + 34f, pill.y, pill.width - 46f, pill.height), name, tag,
                        human ? Palette.Encre : Palette.GrisClair);
                    HudSkin.Alpha = 1f;
                }

                Vector2 middle = visuals.LobbyCenter / uiScale;
                GUIStyle versus = HudSkin.Text(HudFont.ExtraBold, 54, TextAnchor.MiddleCenter);
                HudSkin.Label(new Rect(middle.x - 80f + 3f, middle.y - 40f + 3f, 160f, 80f), "VS", versus, Palette.WithAlpha(Palette.Encre, 0.6f));
                HudSkin.Label(new Rect(middle.x - 80f, middle.y - 40f, 160f, 80f), "VS", versus, Palette.Moutarde);
            }

            // Bas de l'écran, à gauche : 1, 2 ou 4 joueurs, puis la longueur du match et le niveau.
            const float tile = 72f;
            const float gap = 10f;
            float x = 44f;
            float y = ReferenceHeight - 44f - tile;
            GUIStyle caption = HudSkin.Text(HudFont.SemiBold, 14, TextAnchor.MiddleLeft);
            HudSkin.Label(new Rect(x + 2f, y - 26f, 200f, 20f), "JOUEURS", caption, Palette.GrisClair);
            string[] counts = { "1", "2", "4" };
            GUIStyle number = HudSkin.Text(HudFont.ExtraBold, 40, TextAnchor.MiddleCenter);
            for (int i = 0; i < 3; i++)
            {
                var card = new Rect(x + i * (tile + gap), y, tile, tile);
                bool selected = (int)rally.Mode == i;
                HudSkin.Panel(card, selected ? Palette.Moutarde : HudSkin.Slate, 18f);
                HudSkin.Label(card, counts[i], number, selected ? Palette.Encre : Palette.Creme);
                if (Clicked(card))
                {
                    rally.SelectMode((MatchMode)i);
                }
            }

            float settings = x + 3f * (tile + gap) + 14f;
            int games = rally.GamesToWin;
            if (Setting(new Rect(settings, y, 150f, tile), "MATCH", games + (games > 1 ? " JEUX" : " JEU")))
            {
                rally.CycleGames();
            }

            if (Setting(new Rect(settings + 150f + gap, y, 150f, tile), "ORDI", LevelName(rally.Difficulty).ToUpperInvariant()))
            {
                rally.CycleDifficulty();
            }

            // À droite : « Jouer », seul élément vif de l'écran.
            var play = new Rect(width - 44f - 300f, ReferenceHeight - 44f - 88f, 300f, 88f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f);
            HudSkin.Panel(new Rect(play.x - 5f * pulse, play.y - 5f * pulse, play.width + 10f * pulse, play.height + 10f * pulse),
                Palette.WithAlpha(Palette.Moutarde, 0.4f), 49f);
            HudSkin.Pill(play, "JOUER", HudSkin.Text(HudFont.ExtraBold, 46, TextAnchor.MiddleCenter), Palette.Moutarde, Palette.Encre);
            if (Clicked(play))
            {
                rally.StartMatch();
            }

            // En haut à droite : « Inviter » montre les codes à scanner.
            var invite = new Rect(width - 44f - 178f, 30f, 178f, 50f);
            bool someone = false;
            for (int slot = 0; slot < RallyController.MaxPlayers; slot++)
            {
                someone |= rally.PhoneConnected(slot);
            }

            if (!someone && !rally.JoinVisible)
            {
                // Aucun téléphone : le bouton respire, pour qu'on le trouve.
                HudSkin.Outline(new Rect(invite.x - 3f - 3f * pulse, invite.y - 3f - 3f * pulse, invite.width + 6f + 6f * pulse, invite.height + 6f + 6f * pulse),
                    Palette.WithAlpha(Palette.Moutarde, 0.75f - 0.4f * pulse), 30f, 2.5f);
            }

            HudSkin.Panel(invite, HudSkin.Slate, 25f);
            DrawCodeIcon(new Vector2(invite.x + 30f, invite.center.y), Palette.Creme);
            HudSkin.Label(new Rect(invite.x + 52f, invite.y, 86f, invite.height), "INVITER",
                HudSkin.Text(HudFont.ExtraBold, 19, TextAnchor.MiddleLeft), Palette.Creme);
            var key = new Rect(invite.xMax - 38f, invite.center.y - 13f, 26f, 26f);
            HudSkin.Outline(key, Palette.WithAlpha(Palette.GrisClair, 0.7f), 7f, 1.5f);
            HudSkin.Label(key, "Q", HudSkin.Text(HudFont.SemiBold, 14, TextAnchor.MiddleCenter), Palette.GrisClair);
            bool inviteClicked = Clicked(invite);

            if (!string.IsNullOrEmpty(link != null ? link.Error : null))
            {
                HudSkin.Pill(new Rect(width * 0.5f - 420f, 112f, 840f, 34f), link.Error,
                    HudSkin.Text(HudFont.SemiBold, 18, TextAnchor.MiddleCenter), Palette.Corail, Palette.Encre);
            }

            if (rally.JoinVisible)
            {
                DrawJoinCard();
                if (Clicked(new Rect(0f, 0f, width, ReferenceHeight)))
                {
                    rally.ToggleJoin();
                }
            }
            else if (inviteClicked)
            {
                rally.ToggleJoin();
            }
        }

        /// <summary>Réglage de l'accueil : une légende, une valeur ; un clic passe à la valeur suivante.</summary>
        bool Setting(Rect area, string caption, string value)
        {
            HudSkin.Panel(area, HudSkin.Slate, 18f);
            HudSkin.Label(new Rect(area.x + 16f, area.y + 11f, area.width - 32f, 18f), caption,
                HudSkin.Text(HudFont.SemiBold, 13, TextAnchor.MiddleLeft), Palette.GrisClair);
            HudSkin.Label(new Rect(area.x + 16f, area.y + 31f, area.width - 32f, 30f), value,
                HudSkin.Text(HudFont.ExtraBold, 24, TextAnchor.MiddleLeft), Palette.Creme);
            return Clicked(area);
        }

        /// <summary>Petit dessin d'un code à scanner : trois repères d'angle et un point.</summary>
        static void DrawCodeIcon(Vector2 center, Color color)
        {
            const float size = 22f;
            const float mark = 9f;
            float left = center.x - size * 0.5f;
            float top = center.y - size * 0.5f;
            HudSkin.Outline(new Rect(left, top, mark, mark), color, 2.5f, 2.5f);
            HudSkin.Outline(new Rect(left + size - mark, top, mark, mark), color, 2.5f, 2.5f);
            HudSkin.Outline(new Rect(left, top + size - mark, mark, mark), color, 2.5f, 2.5f);
            HudSkin.Panel(new Rect(left + size - mark + 2f, top + size - mark + 2f, mark - 4f, mark - 4f), color, 1.5f);
        }

        Texture2D brandLogo;
        bool brandLoaded;

        /// <summary>Le logo Deloitte Digital, à partir de x ; sans son image, le nom en texte avec son point vert.</summary>
        void DrawBrand(float x, float y)
        {
            if (!brandLoaded)
            {
                brandLoaded = true;
                brandLogo = Resources.Load<Texture2D>("Textures/logo_deloitte_digital");
            }

            if (brandLogo != null)
            {
                const float logoHeight = 58f;
                GUI.DrawTexture(new Rect(x - 2f, y + 2f, logoHeight * SignBuilder.LogoAspect(brandLogo.name), logoHeight), brandLogo,
                    ScaleMode.StretchToFill, true);
                return;
            }

            GUIStyle style = HudSkin.Text(HudFont.ExtraBold, 22, TextAnchor.MiddleLeft);
            float first = HudSkin.Measure("Deloitte", style).x;
            float dot = HudSkin.Measure(".", style).x;
            float second = HudSkin.Measure(" Digital", style).x;
            HudSkin.Label(new Rect(x, y, first + 2f, 30f), "Deloitte", style, Palette.Blanc);
            HudSkin.Label(new Rect(x + first, y, dot + 2f, 30f), ".", style, Palette.Hex(0x86BC25));
            HudSkin.Label(new Rect(x + first + dot, y, second + 4f, 30f), " Digital", style, Palette.Blanc);
        }

        /// <summary>
        /// Les codes à scanner, par-dessus l'accueil assombri : le grand ouvre la manette ; le petit
        /// prépare un téléphone qui n'a jamais joué.
        /// </summary>
        void DrawJoinCard()
        {
            string url = link != null ? link.ControllerUrl : null;
            string setup = link != null ? link.OnboardingUrl : null;
            bool hasSetup = !string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(setup);

            // Le PC a allumé son propre Wi-Fi : trois codes, dans l'ordre où un nouveau joueur
            // les scanne (le Wi-Fi, le certificat la première fois, la manette).
            Texture2D wifi = hasSetup ? WifiQrTexture(AccessPoint.JoinCode) : null;
            if (wifi != null)
            {
                DrawJoinSteps(url, setup, wifi);
                return;
            }

            HudSkin.Panel(new Rect(0f, 0f, width, ReferenceHeight), Palette.WithAlpha(Palette.Encre, 0.74f), 0f);
            var card = new Rect(width * 0.5f - 330f, ReferenceHeight * 0.5f - 200f, 660f, 400f);
            HudSkin.Panel(card, Palette.WithAlpha(Palette.Ardoise, 0.98f), 30f);

            var qr = new Rect(card.x + 30f, card.y + 30f, 340f, 340f);
            HudSkin.Panel(qr, Palette.Blanc, 18f);
            if (!string.IsNullOrEmpty(url))
            {
                GUI.DrawTexture(new Rect(qr.x + 14f, qr.y + 14f, qr.width - 28f, qr.height - 28f), QrTexture(url),
                    ScaleMode.ScaleToFit, false);
            }

            float column = qr.xMax + 30f;
            float columnWidth = card.xMax - 30f - column;
            HudSkin.Label(new Rect(column, card.y + 34f, columnWidth, 40f), "REJOINS",
                HudSkin.Text(HudFont.ExtraBold, 38, TextAnchor.MiddleLeft), Palette.Moutarde);
            HudSkin.Label(new Rect(column, card.y + 74f, columnWidth, 40f), "LA PARTIE",
                HudSkin.Text(HudFont.ExtraBold, 38, TextAnchor.MiddleLeft), Palette.Creme);

            string address = string.IsNullOrEmpty(url) ? "Serveur arrêté" : url.Replace("https://", string.Empty).TrimEnd('/');
            if (link != null && link.Addresses.Count > 1 && !string.IsNullOrEmpty(url))
            {
                // Plusieurs réseaux sur ce PC : la touche A passe au suivant.
                address += "   A : " + (link.AddressIndex + 1) + "/" + link.Addresses.Count;
            }

            HudSkin.Label(new Rect(column, card.y + 124f, columnWidth, 22f), address,
                HudSkin.Text(HudFont.Medium, 15, TextAnchor.MiddleLeft), Palette.GrisClair);

            if (hasSetup)
            {
                // Un téléphone qui n'a jamais joué installe d'abord le certificat du jeu.
                var first = new Rect(column, card.yMax - 30f - 118f, 118f, 118f);
                HudSkin.Panel(first, Palette.Blanc, 10f);
                GUI.DrawTexture(new Rect(first.x + 7f, first.y + 7f, first.width - 14f, first.height - 14f), SetupQrTexture(setup),
                    ScaleMode.ScaleToFit, false);
                HudSkin.Label(new Rect(first.xMax + 14f, first.y + 30f, columnWidth - first.width - 14f, 28f), "1re fois ?",
                    HudSkin.Text(HudFont.ExtraBold, 21, TextAnchor.MiddleLeft), Palette.Creme);
                HudSkin.Label(new Rect(first.xMax + 14f, first.y + 60f, columnWidth - first.width - 14f, 24f), "Ce code",
                    HudSkin.Text(HudFont.Medium, 16, TextAnchor.MiddleLeft), Palette.GrisClair);
                HudSkin.Label(new Rect(first.xMax + 14f, first.y + 80f, columnWidth - first.width - 14f, 24f), "d'abord",
                    HudSkin.Text(HudFont.Medium, 16, TextAnchor.MiddleLeft), Palette.GrisClair);
            }
        }

        /// <summary>Le panneau « Inviter » quand le PC offre son propre Wi-Fi : trois codes numérotés.</summary>
        void DrawJoinSteps(string url, string setup, Texture2D wifi)
        {
            const float tile = 270f;
            const float gap = 40f;
            const float margin = 44f;
            float cardWidth = margin * 2f + tile * 3f + gap * 2f;

            HudSkin.Panel(new Rect(0f, 0f, width, ReferenceHeight), Palette.WithAlpha(Palette.Encre, 0.74f), 0f);
            var card = new Rect(width * 0.5f - cardWidth * 0.5f, ReferenceHeight * 0.5f - 258f, cardWidth, 516f);
            HudSkin.Panel(card, Palette.WithAlpha(Palette.Ardoise, 0.98f), 30f);

            GUIStyle title = HudSkin.Text(HudFont.ExtraBold, 38, TextAnchor.MiddleLeft);
            float first = HudSkin.Measure("REJOINS ", title).x;
            HudSkin.Label(new Rect(card.x + margin, card.y + 32f, first + 4f, 44f), "REJOINS", title, Palette.Moutarde);
            HudSkin.Label(new Rect(card.x + margin + first, card.y + 32f, 400f, 44f), "LA PARTIE", title, Palette.Creme);

            string address = url.Replace("https://", string.Empty).TrimEnd('/');
            if (link != null && link.Addresses.Count > 1)
            {
                // Plusieurs réseaux sur ce PC : la touche A passe au suivant.
                address += "   A : " + (link.AddressIndex + 1) + "/" + link.Addresses.Count;
            }

            float top = card.y + 106f;
            float left = card.x + margin;
            DrawJoinStep(new Rect(left, top, tile, tile), 1, "WI-FI", AccessPoint.Name, wifi);
            DrawJoinStep(new Rect(left + tile + gap, top, tile, tile), 2, "1RE FOIS ?", "Une seule fois par téléphone", SetupQrTexture(setup));
            DrawJoinStep(new Rect(left + (tile + gap) * 2f, top, tile, tile), 3, "LA MANETTE", address, QrTexture(url));
        }

        // Une étape du panneau « Inviter » : son numéro, son nom, son code, et une ligne dessous.
        void DrawJoinStep(Rect area, int number, string label, string caption, Texture2D code)
        {
            HudSkin.Panel(new Rect(area.x, area.y, 40f, 40f), Palette.Moutarde, 20f);
            HudSkin.Label(new Rect(area.x, area.y, 40f, 40f), number.ToString(),
                HudSkin.Text(HudFont.ExtraBold, 23, TextAnchor.MiddleCenter), Palette.Encre);
            HudSkin.Label(new Rect(area.x + 52f, area.y, area.width - 52f, 40f), label,
                HudSkin.Text(HudFont.ExtraBold, 24, TextAnchor.MiddleLeft), Palette.Creme);

            var tile = new Rect(area.x, area.y + 54f, area.width, area.height);
            HudSkin.Panel(tile, Palette.Blanc, 16f);
            GUI.DrawTexture(new Rect(tile.x + 13f, tile.y + 13f, tile.width - 26f, tile.height - 26f), code,
                ScaleMode.ScaleToFit, false);

            HudSkin.Label(new Rect(area.x, tile.yMax + 12f, area.width, 24f), caption ?? string.Empty,
                HudSkin.Text(HudFont.Medium, 16, TextAnchor.MiddleLeft), Palette.GrisClair);
        }

        /// <summary>Code QR qui fait rejoindre le Wi-Fi du PC. Null s'il n'y en a pas ou s'il ne tient pas dans un code.</summary>
        Texture2D WifiQrTexture(string code)
        {
            if (wifiQrCode != code)
            {
                if (wifiQr != null)
                {
                    Destroy(wifiQr);
                    wifiQr = null;
                }

                wifiQrCode = code;
                if (!string.IsNullOrEmpty(code))
                {
                    try
                    {
                        wifiQr = SensorDebugScreen.BuildQrTexture(code);
                    }
                    catch (System.ArgumentException)
                    {
                        // Nom et mot de passe trop longs pour un code : le panneau reste à deux codes.
                        wifiQr = null;
                    }
                }
            }

            return wifiQr;
        }

        static string LevelName(AiDifficulty difficulty)
        {
            switch (difficulty)
            {
                case AiDifficulty.Easy:
                    return "Facile";
                case AiDifficulty.Hard:
                    return "Difficile";
                default:
                    return "Normal";
            }
        }

        Texture2D QrTexture(string url)
        {
            if (controllerQr == null || controllerQrUrl != url)
            {
                if (controllerQr != null)
                {
                    Destroy(controllerQr);
                }

                controllerQr = SensorDebugScreen.BuildQrTexture(url);
                controllerQrUrl = url;
            }

            return controllerQr;
        }

        /// <summary>Code QR de la page qui prépare un téléphone (certificat du jeu).</summary>
        Texture2D SetupQrTexture(string url)
        {
            if (setupQr == null || setupQrUrl != url)
            {
                if (setupQr != null)
                {
                    Destroy(setupQr);
                }

                setupQr = SensorDebugScreen.BuildQrTexture(url);
                setupQrUrl = url;
            }

            return setupQr;
        }

        // ---------------------------------------------------------------- Résultat

        void DrawResults(MatchEngine engine)
        {
            MatchScore score = engine.Score;
            HudSkin.Panel(new Rect(0f, 0f, width, ReferenceHeight), Palette.WithAlpha(Palette.Encre, 0.6f), 0f);

            float center = width * 0.5f;
            int winner = Mathf.Max(0, score.Winner);
            var card = new Rect(center - 380f, 70f, 760f, 580f);
            HudSkin.Panel(card, HudSkin.Slate, 30f);

            HudSkin.Label(new Rect(card.x, card.y + 22f, card.width, 34f), "JEU, SET ET MATCH",
                HudSkin.Text(HudFont.ExtraBold, 26, TextAnchor.MiddleCenter), Palette.Moutarde);
            HudSkin.Label(new Rect(card.x + 20f, card.y + 58f, card.width - 40f, 70f), rally.TeamName(winner),
                HudSkin.Text(HudFont.ExtraBold, 56, TextAnchor.MiddleCenter), TeamColor(winner));
            HudSkin.Label(new Rect(card.x, card.y + 130f, card.width, 60f),
                score.Games(0) + "  –  " + score.Games(1),
                HudSkin.Text(HudFont.ExtraBold, 50, TextAnchor.MiddleCenter), Palette.Creme);

            // Chiffres du set : un camp de chaque côté, l'intitulé au milieu.
            TeamStats a = engine.Stats(0);
            TeamStats b = engine.Stats(1);
            string[] labels = { "Points gagnés", "Aces", "Coups gagnants", "Fautes directes", "Doubles fautes", "Frappe la plus rapide" };
            string[] leftValues =
            {
                a.Points.ToString(), a.Aces.ToString(), a.Winners.ToString(), a.Errors.ToString(), a.DoubleFaults.ToString(),
                Mathf.RoundToInt(a.FastestShot * 3.6f) + " km/h",
            };
            string[] rightValues =
            {
                b.Points.ToString(), b.Aces.ToString(), b.Winners.ToString(), b.Errors.ToString(), b.DoubleFaults.ToString(),
                Mathf.RoundToInt(b.FastestShot * 3.6f) + " km/h",
            };

            GUIStyle label = HudSkin.Text(HudFont.Medium, 20, TextAnchor.MiddleCenter);
            GUIStyle value = HudSkin.Text(HudFont.ExtraBold, 24, TextAnchor.MiddleCenter);
            GUIStyle head = HudSkin.Text(HudFont.SemiBold, 20, TextAnchor.MiddleCenter);
            float top = card.y + 206f;
            HudSkin.Label(new Rect(card.x + 30f, top, 220f, 28f), rally.TeamName(0), head, TeamColor(0));
            HudSkin.Label(new Rect(card.xMax - 250f, top, 220f, 28f), rally.TeamName(1), head, TeamColor(1));
            for (int i = 0; i < labels.Length; i++)
            {
                float y = top + 36f + i * 38f;
                HudSkin.Panel(new Rect(card.x + 30f, y, card.width - 60f, 32f), Palette.Cellule, 10f);
                HudSkin.Label(new Rect(card.x + 30f, y, 220f, 32f), leftValues[i], value, Palette.Creme);
                HudSkin.Label(new Rect(card.x + 250f, y, card.width - 500f, 32f), labels[i], label, Palette.GrisClair);
                HudSkin.Label(new Rect(card.xMax - 250f, y, 220f, 32f), rightValues[i], value, Palette.Creme);
            }

            HudSkin.Label(new Rect(card.x, top + 36f + labels.Length * 38f + 4f, card.width, 28f),
                "Plus long échange : " + engine.LongestRally + " frappes", label, Palette.GrisClair);

            GUIStyle button = HudSkin.Text(HudFont.ExtraBold, 24, TextAnchor.MiddleCenter);
            var again = new Rect(center - 300f, card.yMax - 78f, 290f, 58f);
            var menu = new Rect(center + 10f, card.yMax - 78f, 290f, 58f);
            HudSkin.Pill(again, "REJOUER  (Entrée)", button, Palette.Moutarde, Palette.Encre);
            HudSkin.Pill(menu, "ACCUEIL  (Échap)", button, Palette.Cellule, Palette.Creme);
            if (Clicked(again))
            {
                rally.Rematch();
            }
            else if (Clicked(menu))
            {
                rally.BackToMenu();
            }
        }
    }
}
