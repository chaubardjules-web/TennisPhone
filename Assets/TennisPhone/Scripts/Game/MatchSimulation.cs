using System.Globalization;
using System.Text;

namespace TennisPhone
{
    /// <summary>
    /// Parties simulées, sans scène : des joueurs automatiques « à la manière d'un humain » jouent
    /// des sets entiers contre l'ordinateur ou entre eux. Sert à régler la difficulté (qui gagne,
    /// longueur des échanges, part de points gagnants et de fautes) et à vérifier qu'un set va au bout.
    /// </summary>
    public static class MatchSimulation
    {
        /// <summary>Durée simulée au-delà de laquelle un set est abandonné (il ne devrait jamais l'atteindre).</summary>
        const double MaxSetSeconds = 1500.0;

        /// <summary>Temps réel maximal d'une série, en millisecondes : au-delà, les sets restants ne sont pas joués.</summary>
        public static int MaxWallMilliseconds = 60000;

        /// <summary>Résultat d'une série de sets simulés.</summary>
        public sealed class Report
        {
            public int Sets;

            /// <summary>Sets abandonnés parce qu'ils ne finissaient pas.</summary>
            public int Stuck;

            public readonly int[] SetsWon = new int[2];
            public readonly int[] PointsWon = new int[2];
            public int Points;
            public int Shots;
            public int LongestRally;

            /// <summary>Temps de jeu simulé, en secondes, pauses après les points écourtées.</summary>
            public double Seconds;

            public int Aces;
            public int DoubleFaults;

            /// <summary>Points gagnés sur une balle que l'adversaire n'a pas touchée (hors aces).</summary>
            public int Winners;

            public int OutErrors;
            public int NetErrors;

            /// <summary>Gestes dans le vide de chaque camp.</summary>
            public readonly int[] Whiffs = new int[2];

            public float ShotsPerPoint => Points > 0 ? (float)Shots / Points : 0f;

            public float WinRate(int team)
            {
                int played = SetsWon[0] + SetsWon[1];
                return played > 0 ? (float)SetsWon[team] / played : 0f;
            }

            public override string ToString()
            {
                var text = new StringBuilder();
                text.Append("sets ").Append(SetsWon[0]).Append('-').Append(SetsWon[1]);
                if (Stuck > 0)
                {
                    text.Append(" (").Append(Stuck).Append(" bloqués)");
                }

                text.Append(" | points ").Append(PointsWon[0]).Append('-').Append(PointsWon[1])
                    .Append(" | frappes/point ").Append(ShotsPerPoint.ToString("F1", CultureInfo.InvariantCulture))
                    .Append(" | plus long ").Append(LongestRally)
                    .Append(" | aces ").Append(Share(Aces))
                    .Append(" gagnants ").Append(Share(Winners))
                    .Append(" dehors ").Append(Share(OutErrors))
                    .Append(" filet ").Append(Share(NetErrors))
                    .Append(" doubles fautes ").Append(Share(DoubleFaults))
                    .Append(" | dans le vide ").Append(Whiffs[0]).Append('-').Append(Whiffs[1])
                    .Append(" | min/set ").Append(Sets > 0 ? (Seconds / 60.0 / Sets).ToString("F1", CultureInfo.InvariantCulture) : "—");
                return text.ToString();
            }

            string Share(int count)
            {
                return Points > 0 ? (100f * count / Points).ToString("F0", CultureInfo.InvariantCulture) + "%" : "—";
            }
        }

        /// <summary>
        /// Joue « sets » sets. « bots » donne, par personnage (0 et 2 : camp 0 ; 1 et 3 : camp 1),
        /// le joueur automatique qui tient la raquette ; une case nulle ou absente laisse l'ordinateur.
        /// </summary>
        public static Report Run(GameplayConfig config, MatchMode mode, AiDifficulty difficulty, BotProfile[] bots,
            int sets, int seed)
        {
            var report = new Report();
            var wall = System.Diagnostics.Stopwatch.StartNew();
            for (int set = 0; set < sets && wall.ElapsedMilliseconds < MaxWallMilliseconds; set++)
            {
                var engine = new MatchEngine(config, mode, seed + 7919 * set) { Difficulty = difficulty };
                for (int i = 0; i < engine.Athletes.Length; i++)
                {
                    BotProfile bot = bots != null && i < bots.Length ? bots[i] : null;
                    engine.Athletes[i].Human = bot != null;
                    engine.Athletes[i].Bot = bot;
                }

                engine.PointEnded += point =>
                {
                    report.Points++;
                    report.PointsWon[point.WinnerTeam]++;
                    report.Shots += point.RallyShots;
                    if (point.Ace)
                    {
                        report.Aces++;
                    }
                    else if (point.Winner)
                    {
                        report.Winners++;
                    }
                    else if (point.Reason == PointReason.Out)
                    {
                        report.OutErrors++;
                    }
                    else if (point.Reason == PointReason.Net)
                    {
                        report.NetErrors++;
                    }
                    else if (point.Reason == PointReason.DoubleFault)
                    {
                        report.DoubleFaults++;
                    }
                };
                engine.Whiffed += (athlete, reason) => report.Whiffs[engine.Athletes[athlete].Team]++;

                double start = engine.SimTime;
                int steps = 0;
                while (engine.CurrentPhase != MatchEngine.Phase.SetOver && engine.SimTime - start < MaxSetSeconds)
                {
                    // Garde-fou : on regarde l'horloge de temps en temps.
                    if (++steps % 2000 == 0 && wall.ElapsedMilliseconds >= MaxWallMilliseconds)
                    {
                        break;
                    }

                    engine.Step();
                    if (engine.CurrentPhase == MatchEngine.Phase.PointOver)
                    {
                        engine.SkipPause();
                    }
                }

                report.Sets++;
                report.Seconds += engine.SimTime - start;
                report.LongestRally = System.Math.Max(report.LongestRally, engine.LongestRally);
                if (engine.CurrentPhase == MatchEngine.Phase.SetOver)
                {
                    report.SetsWon[engine.Score.Winner]++;
                }
                else
                {
                    report.Stuck++;
                }
            }

            return report;
        }

        /// <summary>Joueur débutant : timing hésitant, frappes peu appuyées, pas d'effet.</summary>
        public static BotProfile Beginner => new BotProfile { TimingSpread = 1.25f, PowerMin = 0.15f, PowerMax = 0.7f, UseSpin = false };

        /// <summary>Joueur moyen.</summary>
        public static BotProfile Average => new BotProfile { TimingSpread = 1f, PowerMin = 0.3f, PowerMax = 0.9f, UseSpin = true, AimAway = 0.35f };

        /// <summary>Bon joueur : timing sûr, frappes appuyées.</summary>
        public static BotProfile Strong => new BotProfile { TimingSpread = 0.7f, PowerMin = 0.55f, PowerMax = 1f, UseSpin = true, AimAway = 0.75f, AimDepth = 0.5f };

        /// <summary>Un cas du tableau de réglage.</summary>
        sealed class Case
        {
            public string Name;
            public MatchMode Mode;
            public AiDifficulty Difficulty;
            public BotProfile[] Bots;
        }

        static Case[] Cases()
        {
            var cases = new System.Collections.Generic.List<Case>();
            var profiles = new[] { ("débutant", Beginner), ("moyen", Average), ("bon", Strong) };
            foreach (AiDifficulty difficulty in new[] { AiDifficulty.Easy, AiDifficulty.Normal, AiDifficulty.Hard })
            {
                foreach ((string name, BotProfile profile) in profiles)
                {
                    cases.Add(new Case
                    {
                        Name = "Simple " + name + " contre " + difficulty,
                        Mode = MatchMode.Solo,
                        Difficulty = difficulty,
                        Bots = new[] { profile, null },
                    });
                }
            }

            cases.Add(new Case { Name = "Duel moyen contre moyen", Mode = MatchMode.Duel, Bots = new[] { Average, Average } });
            cases.Add(new Case { Name = "Duel bon contre débutant", Mode = MatchMode.Duel, Bots = new[] { Strong, Beginner } });
            cases.Add(new Case { Name = "Double, quatre moyens", Mode = MatchMode.Doubles, Bots = new[] { Average, Average, Average, Average } });
            cases.Add(new Case
            {
                Name = "Double, deux moyens contre Normal",
                Mode = MatchMode.Doubles,
                Difficulty = AiDifficulty.Normal,
                Bots = new[] { Average, null, Average, null },
            });
            return cases.ToArray();
        }

        /// <summary>
        /// Tableau de réglage : chaque profil de joueur contre chaque niveau de l'ordinateur, puis des
        /// duels et des doubles. Une ligne par cas ; les cas sont joués en parallèle.
        /// </summary>
        public static string Table(GameplayConfig config, int sets, int seed)
        {
            Case[] cases = Cases();
            var lines = new string[cases.Length];
            System.Threading.Tasks.Parallel.For(0, cases.Length, i =>
            {
                Case item = cases[i];
                lines[i] = item.Name + " : " + Run(config, item.Mode, item.Difficulty, item.Bots, sets, seed);
            });
            return string.Join("\n", lines) + "\n";
        }

        static volatile string backgroundTable;
        static volatile bool backgroundRunning;

        /// <summary>
        /// Lance le tableau en tâche de fond (l'éditeur reste libre). « TableStatus » rend le résultat
        /// quand il est prêt. Le moteur de match ne touche à rien de la scène : il peut tourner hors
        /// du fil principal.
        /// </summary>
        public static void StartTable(GameplayConfig config, int sets, int seed)
        {
            if (backgroundRunning)
            {
                return;
            }

            backgroundRunning = true;
            backgroundTable = null;
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    backgroundTable = Table(config, sets, seed) + "(" + watch.ElapsedMilliseconds + " ms)";
                }
                catch (System.Exception exception)
                {
                    backgroundTable = "Erreur : " + exception;
                }
                finally
                {
                    backgroundRunning = false;
                }
            });
        }

        /// <summary>Résultat du dernier tableau lancé, ou « en cours ».</summary>
        public static string TableStatus()
        {
            return backgroundRunning ? "en cours" : (backgroundTable ?? "aucun tableau lancé");
        }
    }
}
