using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Écrans du jeu, dessinés par-dessus le court :
    /// - accueil : choix du nombre de joueurs, places des téléphones, code QR, niveau, « Jouer » ;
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

        void DrawMatch(MatchEngine engine)
        {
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
            var pill = new Rect(area.center.x - 80f, area.yMax - 64f, 160f, 40f);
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
            // Voile sombre sur le match de démonstration : le menu se lit, le court reste vivant derrière.
            HudSkin.Panel(new Rect(0f, 0f, width, ReferenceHeight), Palette.WithAlpha(Palette.Encre, 0.5f), 0f);

            float center = width * 0.5f;
            HudSkin.Label(new Rect(0f, 34f, width, 84f), Title, HudSkin.Text(HudFont.ExtraBold, 78, TextAnchor.MiddleCenter),
                Palette.Creme);
            DrawBrand(center, 124f);

            // Trois cartes : 1, 2 ou 4 joueurs.
            string[] counts = { "1", "2", "4" };
            string[] names = { "JOUEUR", "JOUEURS", "JOUEURS" };
            string[] details = { "Simple contre l'ordinateur", "Duel · écran scindé", "Double · écran scindé" };
            const float cardWidth = 230f;
            const float cardGap = 22f;
            float left = center - (cardWidth * 3f + cardGap * 2f) * 0.5f - 130f;
            for (int i = 0; i < 3; i++)
            {
                var card = new Rect(left + i * (cardWidth + cardGap), 178f, cardWidth, 190f);
                bool selected = (int)rally.Mode == i;
                HudSkin.Panel(card, selected ? Palette.Creme : HudSkin.Slate, 24f);
                if (selected)
                {
                    HudSkin.Outline(new Rect(card.x - 5f, card.y - 5f, card.width + 10f, card.height + 10f), Palette.Moutarde, 28f, 5f);
                }

                Color ink = selected ? Palette.Encre : Palette.Creme;
                HudSkin.Label(new Rect(card.x, card.y + 14f, card.width, 96f), counts[i],
                    HudSkin.Text(HudFont.ExtraBold, 92, TextAnchor.MiddleCenter), selected ? Palette.Framboise : Palette.Creme);
                HudSkin.Label(new Rect(card.x, card.y + 110f, card.width, 30f), names[i],
                    HudSkin.Text(HudFont.ExtraBold, 24, TextAnchor.MiddleCenter), ink);
                HudSkin.Label(new Rect(card.x, card.y + 146f, card.width, 26f), details[i],
                    HudSkin.Text(HudFont.Medium, 18, TextAnchor.MiddleCenter), selected ? Palette.Cellule : Palette.GrisClair);
                if (Clicked(card))
                {
                    rally.SelectMode((MatchMode)i);
                }
            }

            DrawJoinCard(new Rect(left + 3f * (cardWidth + cardGap), 178f, 260f, 422f));
            DrawSeats(new Rect(left, 388f, cardWidth * 3f + cardGap * 2f, 90f));

            // Niveau de l'ordinateur et bouton « Jouer ».
            GUIStyle small = HudSkin.Text(HudFont.SemiBold, 20, TextAnchor.MiddleCenter);
            var level = new Rect(left + 20f, 512f, 300f, 60f);
            HudSkin.Pill(level, "Niveau de l'ordi : " + LevelName(rally.Difficulty), small, HudSkin.Slate, Palette.Creme);
            if (Clicked(level))
            {
                rally.CycleDifficulty();
            }

            var play = new Rect(left + 350f, 504f, 364f, 76f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f);
            HudSkin.Panel(new Rect(play.x - 4f * pulse, play.y - 4f * pulse, play.width + 8f * pulse, play.height + 8f * pulse),
                Palette.WithAlpha(Palette.Moutarde, 0.45f), 42f);
            HudSkin.Pill(play, "JOUER", HudSkin.Text(HudFont.ExtraBold, 40, TextAnchor.MiddleCenter), Palette.Moutarde, Palette.Encre);
            if (Clicked(play))
            {
                rally.StartMatch();
            }

            HudSkin.Label(new Rect(0f, 610f, width, 26f),
                "Téléphone : choisis et lance la partie depuis ton écran  ·  Clavier : 1, 2, 4 · D niveau · Entrée jouer · Échap maintenu : quitter",
                HudSkin.Text(HudFont.Medium, 18, TextAnchor.MiddleCenter), Palette.GrisClair);

            if (!string.IsNullOrEmpty(link != null ? link.Error : null))
            {
                HudSkin.Pill(new Rect(center - 420f, 650f, 840f, 34f), link.Error, small, Palette.Corail, Palette.Encre);
            }
        }

        /// <summary>« Deloitte. Digital », avec son point vert.</summary>
        void DrawBrand(float center, float y)
        {
            GUIStyle style = HudSkin.Text(HudFont.ExtraBold, 26, TextAnchor.MiddleLeft);
            float first = HudSkin.Measure("Deloitte", style).x;
            float dot = HudSkin.Measure(".", style).x;
            float second = HudSkin.Measure(" Digital", style).x;
            float x = center - (first + dot + second) * 0.5f;
            HudSkin.Label(new Rect(x, y, first + 2f, 34f), "Deloitte", style, Palette.Blanc);
            HudSkin.Label(new Rect(x + first, y, dot + 2f, 34f), ".", style, Palette.Hex(0x86BC25));
            HudSkin.Label(new Rect(x + first + dot, y, second + 4f, 34f), " Digital", style, Palette.Blanc);
        }

        /// <summary>Code QR de la page manette : chaque joueur le scanne pour prendre une raquette.</summary>
        void DrawJoinCard(Rect card)
        {
            HudSkin.Panel(card, HudSkin.Slate, 24f);
            HudSkin.Label(new Rect(card.x, card.y + 10f, card.width, 28f), "PRENDS UNE RAQUETTE",
                HudSkin.Text(HudFont.ExtraBold, 20, TextAnchor.MiddleCenter), Palette.Creme);

            string url = link != null ? link.ControllerUrl : null;
            var qr = new Rect(card.center.x - 92f, card.y + 42f, 184f, 184f);
            HudSkin.Panel(qr, Palette.Blanc, 12f);
            if (!string.IsNullOrEmpty(url))
            {
                GUI.DrawTexture(new Rect(qr.x + 8f, qr.y + 8f, qr.width - 16f, qr.height - 16f), QrTexture(url),
                    ScaleMode.ScaleToFit, false);
            }

            GUIStyle small = HudSkin.Text(HudFont.Medium, 18, TextAnchor.MiddleCenter);
            HudSkin.Label(new Rect(card.x, card.y + 230f, card.width, 24f), "Scanne avec ton téléphone", small, Palette.GrisClair);
            string address = string.IsNullOrEmpty(url) ? "Serveur arrêté" : url.Replace("https://", string.Empty).TrimEnd('/');
            if (link != null && link.Addresses.Count > 1 && !string.IsNullOrEmpty(url))
            {
                // Plusieurs réseaux sur ce PC : la touche A passe au suivant.
                address += "  ·  A : réseau " + (link.AddressIndex + 1) + "/" + link.Addresses.Count;
            }

            HudSkin.Label(new Rect(card.x, card.y + 254f, card.width, 22f), address,
                HudSkin.Text(HudFont.Medium, 15, TextAnchor.MiddleCenter), Palette.Creme);

            // Un téléphone qui n'a jamais joué installe d'abord le certificat du jeu.
            string setup = link != null ? link.OnboardingUrl : null;
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(setup))
            {
                return;
            }

            HudSkin.Panel(new Rect(card.x + 12f, card.y + 288f, card.width - 24f, 122f), Palette.WithAlpha(Palette.Encre, 0.55f), 16f);
            var first = new Rect(card.x + 22f, card.y + 298f, 102f, 102f);
            HudSkin.Panel(first, Palette.Blanc, 8f);
            GUI.DrawTexture(new Rect(first.x + 5f, first.y + 5f, first.width - 10f, first.height - 10f), SetupQrTexture(setup),
                ScaleMode.ScaleToFit, false);
            var note = new Rect(first.xMax + 10f, first.y, card.xMax - first.xMax - 30f, 26f);
            HudSkin.Label(note, "1re fois ?", HudSkin.Text(HudFont.ExtraBold, 18, TextAnchor.MiddleLeft), Palette.Moutarde);
            GUIStyle wrapped = HudSkin.Text(HudFont.Medium, 14, TextAnchor.UpperLeft, true);
            HudSkin.Label(new Rect(note.x, note.yMax + 2f, note.width, 76f), "Scanne d'abord ce code pour préparer ton téléphone.",
                wrapped, Palette.GrisClair);
        }

        /// <summary>Les quatre places : qui a son téléphone, qui sera joué par l'ordinateur.</summary>
        void DrawSeats(Rect area)
        {
            int players = rally.PlayerCount;
            float seatWidth = (area.width - 3f * 12f) / 4f;
            GUIStyle name = HudSkin.Text(HudFont.ExtraBold, 22, TextAnchor.MiddleLeft);
            GUIStyle status = HudSkin.Text(HudFont.Medium, 18, TextAnchor.MiddleLeft);
            for (int slot = 0; slot < RallyController.MaxPlayers; slot++)
            {
                var seat = new Rect(area.x + slot * (seatWidth + 12f), area.y, seatWidth, area.height);
                bool used = slot < players;
                bool phone = rally.PhoneConnected(slot);
                int team = RallyController.TeamOfSlot(rally.Mode, slot);
                HudSkin.Alpha = used ? 1f : 0.45f;
                HudSkin.Panel(seat, HudSkin.Slate, 18f);
                HudSkin.Disc(new Vector2(seat.x + 26f, seat.y + 28f), 20f, used ? TeamColor(team) : Palette.Piste);
                HudSkin.Label(new Rect(seat.x + 46f, seat.y + 12f, seat.width - 52f, 30f), rally.PlayerName(slot), name, Palette.Creme);

                string text;
                Color color;
                if (phone)
                {
                    text = "Téléphone prêt";
                    color = Palette.Menthe;
                }
                else if (!used)
                {
                    text = "—";
                    color = Palette.GrisClair;
                }
                else if (slot == 0)
                {
                    text = "Clavier · souris";
                    color = Palette.GrisClair;
                }
                else
                {
                    text = "Ordi (en attente)";
                    color = Palette.Orange;
                }

                HudSkin.Disc(new Vector2(seat.x + 26f, seat.y + 62f), 10f, color);
                HudSkin.Label(new Rect(seat.x + 46f, seat.y + 48f, seat.width - 50f, 28f), text, status, color);
            }

            HudSkin.Alpha = 1f;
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
