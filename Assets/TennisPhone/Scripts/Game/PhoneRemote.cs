using System.Globalization;
using System.Text;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Tient chaque page manette au courant : écran du jeu (accueil, match, résultat), numéro et
    /// camp du joueur, score, service, et ce qui vient de se passer, dit de son point de vue
    /// (« Point pour toi », « Jeu pour les adversaires »).
    /// Les boutons des téléphones sont exécutés par RallyController.
    ///
    /// Lignes envoyées à chaque téléphone :
    /// st|écran|joueurs|place|camp|phase|sert|peut lancer|pause|niveau|jeux 0|jeux 1|points 0|points 1|
    ///    camp au service|fautes|nom camp 0|nom camp 1|places occupées|issue|main
    /// o|genre|titre|détail
    /// </summary>
    [RequireComponent(typeof(PhoneLink), typeof(RallyController))]
    public sealed class PhoneRemote : MonoBehaviour
    {
        const float ResendInterval = 0.5f;

        PhoneLink link;
        RallyController rally;

        readonly StringBuilder builder = new StringBuilder(160);
        readonly string[] lastState = new string[RallyController.MaxPlayers];
        readonly float[] lastStateTime = { -10f, -10f, -10f, -10f };
        readonly bool[] wasConnected = new bool[RallyController.MaxPlayers];

        // Annonces de l'image en cours : la fin d'un point en produit plusieurs, envoyées en une seule.
        bool hasAnnouncement;
        Announcement firstAnnouncement;
        bool hasPoint;
        PointInfo point;
        int whiffAthlete = -1;
        string whiff;

        void Awake()
        {
            link = GetComponent<PhoneLink>();
            rally = GetComponent<RallyController>();
        }

        void OnEnable()
        {
            link.SlotCommandReceived += OnCommand;
            rally.Announced += OnAnnounced;
            rally.PointEnded += OnPointEnded;
            rally.Whiffed += OnWhiffed;
        }

        void OnDisable()
        {
            link.SlotCommandReceived -= OnCommand;
            rally.Announced -= OnAnnounced;
            rally.PointEnded -= OnPointEnded;
            rally.Whiffed -= OnWhiffed;
        }

        void OnCommand(int slot, string command)
        {
            // Tous les téléphones voient tout de suite l'effet d'un bouton.
            for (int i = 0; i < lastStateTime.Length; i++)
            {
                lastStateTime[i] = -10f;
            }
        }

        void OnAnnounced(Announcement announcement)
        {
            if (!hasAnnouncement)
            {
                hasAnnouncement = true;
                firstAnnouncement = announcement;
            }
        }

        void OnPointEnded(PointInfo info)
        {
            hasPoint = true;
            point = info;
        }

        void OnWhiffed(int athlete, string detail)
        {
            whiffAthlete = athlete;
            whiff = detail;
        }

        void LateUpdate()
        {
            MatchEngine engine = rally.Engine;
            if (engine == null || engine.Score == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            for (int slot = 0; slot < RallyController.MaxPlayers; slot++)
            {
                bool connected = link.IsConnected(slot);
                bool arrived = connected && !wasConnected[slot];
                wasConnected[slot] = connected;
                if (!connected)
                {
                    continue;
                }

                if (rally.Screen == GameScreen.Match)
                {
                    SendAnnouncements(engine, slot);
                }

                if (arrived)
                {
                    // La bibliothèque de personnages, une fois, pour que la page dessine les choix.
                    link.SendTo(slot, "sk|" + SkinLibrary.Describe());
                }

                string state = BuildState(engine, slot);
                if (arrived || state != lastState[slot] || now - lastStateTime[slot] >= ResendInterval)
                {
                    lastState[slot] = state;
                    lastStateTime[slot] = now;
                    link.SendTo(slot, state);
                }
            }

            hasAnnouncement = false;
            hasPoint = false;
            whiff = null;
            whiffAthlete = -1;
        }

        string BuildState(MatchEngine engine, int slot)
        {
            MatchScore score = engine.Score;
            bool inMatch = rally.Screen != GameScreen.Menu;
            Athlete athlete = rally.AthleteOf(slot);
            int team = athlete != null ? athlete.Team : RallyController.TeamOfSlot(rally.Mode, slot);
            bool serving = athlete != null && engine.Server == athlete;

            int occupied = 0;
            for (int i = 0; i < RallyController.MaxPlayers; i++)
            {
                if (link.IsConnected(i))
                {
                    occupied |= 1 << i;
                }
            }

            // Issue du set, vue de ce téléphone : 1 gagné, 2 perdu, 0 pas fini ou spectateur.
            int outcome = 0;
            if (inMatch && score.IsOver && team >= 0)
            {
                outcome = score.Winner == team ? 1 : 2;
            }

            builder.Length = 0;
            builder.Append("st|").Append(rally.Screen.ToString())
                .Append('|').Append(rally.PlayerCount.ToString(CultureInfo.InvariantCulture))
                .Append('|').Append(slot.ToString(CultureInfo.InvariantCulture))
                .Append('|').Append(team.ToString(CultureInfo.InvariantCulture))
                .Append('|').Append(inMatch ? engine.CurrentPhase.ToString() : "Menu")
                .Append('|').Append(serving ? '1' : '0')
                .Append('|').Append(athlete != null && engine.ReadyToToss(athlete) ? '1' : '0')
                .Append('|').Append(rally.Paused ? '1' : '0')
                .Append('|').Append(rally.Difficulty.ToString())
                .Append('|').Append(inMatch ? score.Games(0).ToString(CultureInfo.InvariantCulture) : "0")
                .Append('|').Append(inMatch ? score.Games(1).ToString(CultureInfo.InvariantCulture) : "0")
                .Append('|').Append(inMatch ? score.PointText(0) : "0")
                .Append('|').Append(inMatch ? score.PointText(1) : "0")
                .Append('|').Append(inMatch ? score.Server.ToString(CultureInfo.InvariantCulture) : "0")
                .Append('|').Append(inMatch ? engine.FaultCount.ToString(CultureInfo.InvariantCulture) : "0")
                .Append('|').Append(Clean(inMatch ? rally.TeamName(0) : string.Empty))
                .Append('|').Append(Clean(inMatch ? rally.TeamName(1) : string.Empty))
                .Append('|').Append(occupied.ToString(CultureInfo.InvariantCulture))
                .Append('|').Append(outcome.ToString(CultureInfo.InvariantCulture))
                .Append('|').Append(rally.InputOf(slot).Handedness == Handedness.Left ? 'L' : 'R')
                .Append('|').Append(rally.SkinOfSlot(slot).ToString(CultureInfo.InvariantCulture))
                .Append('|').Append(rally.GamesToWin.ToString(CultureInfo.InvariantCulture));
            return builder.ToString();
        }

        void SendAnnouncements(MatchEngine engine, int slot)
        {
            Athlete athlete = rally.AthleteOf(slot);
            if (athlete == null)
            {
                return;
            }

            bool team = engine.Mode == MatchMode.Doubles;
            if (hasPoint)
            {
                bool won = point.WinnerTeam == athlete.Team;
                string title;
                switch (point.Result)
                {
                    case ScoreEvent.Set:
                        title = won ? "Set gagné" : "Set perdu";
                        break;
                    case ScoreEvent.Game:
                        title = won ? (team ? "Jeu pour vous" : "Jeu pour toi")
                            : (team ? "Jeu pour les adversaires" : "Jeu pour l'adversaire");
                        break;
                    default:
                        title = won ? (team ? "Point pour vous" : "Point pour toi") : "Point perdu";
                        break;
                }

                string detail = string.Empty;
                if (hasAnnouncement)
                {
                    detail = Capitalize(firstAnnouncement.Title);
                    if (!string.IsNullOrEmpty(firstAnnouncement.Subtitle))
                    {
                        detail += " · " + firstAnnouncement.Subtitle;
                    }
                }

                SendOutcome(slot, won ? "won" : "lost", title, detail);
            }
            else if (hasAnnouncement)
            {
                string kind = firstAnnouncement.Tone == MessageTone.Bad ? "fault"
                    : (firstAnnouncement.Tone == MessageTone.Good ? "won" : "info");
                SendOutcome(slot, kind, Capitalize(firstAnnouncement.Title), firstAnnouncement.Subtitle);
            }
            else if (whiff != null && whiffAthlete == athlete.Index)
            {
                SendOutcome(slot, "info", "Dans le vide", whiff);
            }
        }

        void SendOutcome(int slot, string kind, string title, string detail)
        {
            link.SendTo(slot, "o|" + kind + "|" + Clean(title) + "|" + Clean(detail));
        }

        static string Capitalize(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return char.ToUpperInvariant(text[0]) + text.Substring(1).ToLowerInvariant();
        }

        /// <summary>Le séparateur du protocole ne doit pas apparaître dans un texte.</summary>
        static string Clean(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : text.Replace('|', '/').Replace('\n', ' ');
        }
    }
}
