using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TennisPhone.Tests
{
    /// <summary>Moteur de match : sets entiers simulés dans les trois modes, service, gestes des joueurs.</summary>
    public class MatchEngineTests
    {
        GameplayConfig config;

        [SetUp]
        public void CreateConfig()
        {
            config = ScriptableObject.CreateInstance<GameplayConfig>();
            MatchSimulation.MaxWallMilliseconds = 120000;
        }

        [TearDown]
        public void DestroyConfig()
        {
            Object.DestroyImmediate(config);
        }

        static SwingEvent Swing(float power)
        {
            return new SwingEvent { Id = 1, Source = SwingSource.KeyboardMouse, Side = SwingSide.Forehand, Power = power };
        }

        /// <summary>Avance le match jusqu'à ce que la condition soit vraie, au plus « seconds » secondes.</summary>
        static bool RunUntil(MatchEngine engine, System.Func<bool> condition, float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / BallPhysics.TimeStep);
            for (int i = 0; i < steps; i++)
            {
                if (condition())
                {
                    return true;
                }

                engine.Step();
            }

            return condition();
        }

        [Test]
        public void SoloSet_BotAgainstComputer_ReachesTheEnd()
        {
            MatchSimulation.Report report = MatchSimulation.Run(config, MatchMode.Solo, AiDifficulty.Normal,
                new[] { MatchSimulation.Average, null }, 1, 11);

            Assert.AreEqual(0, report.Stuck, "le set doit aller au bout");
            Assert.AreEqual(1, report.SetsWon[0] + report.SetsWon[1]);
            Assert.AreEqual(report.Points, report.PointsWon[0] + report.PointsWon[1]);
            Assert.GreaterOrEqual(report.Points, config.gamesToWinSet * 4, "un set compte au moins quatre points par jeu gagné");
        }

        [Test]
        public void DuelSet_TwoBots_ReachesTheEnd()
        {
            MatchSimulation.Report report = MatchSimulation.Run(config, MatchMode.Duel, AiDifficulty.Normal,
                new[] { MatchSimulation.Average, MatchSimulation.Average }, 1, 12);

            Assert.AreEqual(0, report.Stuck);
            Assert.AreEqual(1, report.SetsWon[0] + report.SetsWon[1]);
        }

        [Test]
        public void DoublesSet_FourBots_ReachesTheEnd()
        {
            MatchSimulation.Report report = MatchSimulation.Run(config, MatchMode.Doubles, AiDifficulty.Normal,
                new[] { MatchSimulation.Average, MatchSimulation.Average, MatchSimulation.Average, MatchSimulation.Average }, 1, 13);

            Assert.AreEqual(0, report.Stuck);
            Assert.AreEqual(1, report.SetsWon[0] + report.SetsWon[1]);
        }

        [Test]
        public void DoublesSet_ComputerOnly_ReachesTheEnd()
        {
            MatchSimulation.Report report = MatchSimulation.Run(config, MatchMode.Doubles, AiDifficulty.Hard, null, 1, 14);

            Assert.AreEqual(0, report.Stuck);
            Assert.AreEqual(1, report.SetsWon[0] + report.SetsWon[1]);
        }

        [Test]
        public void Teams_AreSplitByParity_AndFaceEachOther()
        {
            var engine = new MatchEngine(config, MatchMode.Doubles, 1);

            Assert.AreEqual(4, engine.Athletes.Length);
            Assert.AreEqual(2, engine.Team(0).Length);
            foreach (Athlete athlete in engine.Athletes)
            {
                Assert.AreEqual(athlete.Index % 2, athlete.Team);
                Assert.AreEqual(athlete.Team == 0 ? -1f : 1f, Mathf.Sign(athlete.Position.z), "camp 0 côté z négatif");
            }

            Assert.AreEqual(2, new MatchEngine(config, MatchMode.Solo, 1).Athletes.Length);
            Assert.AreEqual(2, new MatchEngine(config, MatchMode.Duel, 1).Athletes.Length);
        }

        [Test]
        public void Doubles_UsesTheWiderCourt()
        {
            var singles = new MatchEngine(config, MatchMode.Duel, 1);
            var doubles = new MatchEngine(config, MatchMode.Doubles, 1);

            Assert.AreEqual(config.courtWidth * 0.5f, singles.Court.HalfWidth, 1e-3f);
            Assert.AreEqual(config.doublesCourtWidth * 0.5f, doubles.Court.HalfWidth, 1e-3f);
        }

        [Test]
        public void Doubles_EveryPlayerServesInTurn()
        {
            var engine = new MatchEngine(config, MatchMode.Doubles, 21) { Difficulty = AiDifficulty.Normal };
            var servers = new List<int>();
            int lastServer = -1;
            int games = 0;
            engine.PointEnded += point =>
            {
                if (point.Result != ScoreEvent.Point)
                {
                    games++;
                }
            };

            // Quatre jeux : avec un set en plus de jeux, les quatre joueurs servent une fois chacun.
            config.gamesToWinSet = 6;
            engine.StartSet();
            float limit = 1500f;
            int steps = Mathf.CeilToInt(limit / BallPhysics.TimeStep);
            for (int i = 0; i < steps && games < 4; i++)
            {
                engine.Step();
                if (engine.CurrentPhase == MatchEngine.Phase.PointOver)
                {
                    engine.SkipPause();
                }

                if (engine.CurrentPhase == MatchEngine.Phase.PreServe && engine.Server.Index != lastServer)
                {
                    lastServer = engine.Server.Index;
                    servers.Add(lastServer);
                }
            }

            Assert.GreaterOrEqual(games, 4, "quatre jeux doivent se jouer");
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, servers.GetRange(0, 4), "chaque joueur sert un jeu");
            Assert.AreNotEqual(engine.Athletes[servers[0]].Team, engine.Athletes[servers[1]].Team, "les camps servent à tour de rôle");
        }

        [Test]
        public void HumanServe_TossThenSwingAtTheRightTime_PutsTheBallInPlay()
        {
            var engine = new MatchEngine(config, MatchMode.Solo, 3);
            Athlete player = engine.Athletes[0];
            player.Human = true;
            int hits = 0;
            engine.BallHit += hit => hits += hit.Human && hit.IsServe ? 1 : 0;

            Assert.AreSame(player, engine.Server, "le joueur sert le premier jeu");
            Assert.IsTrue(RunUntil(engine, () => engine.ReadyToToss(player), 6f), "le serveur se met en place");

            engine.RequestToss(0, 0.5f);
            Assert.AreEqual(MatchEngine.Phase.Toss, engine.CurrentPhase);

            Assert.IsTrue(RunUntil(engine, () => engine.TimeToIdeal(player) <= 0f, 4f));
            engine.Swing(0, Swing(0.6f));

            Assert.AreEqual(1, hits, "le service part");
            Assert.AreEqual(MatchEngine.Phase.Rally, engine.CurrentPhase);
            Assert.Greater(engine.Ball.Velocity.z, 5f, "la balle part vers le camp d'en face");
        }

        [Test]
        public void HumanServe_SwingFarTooEarly_IsAWhiff()
        {
            var engine = new MatchEngine(config, MatchMode.Solo, 3);
            Athlete player = engine.Athletes[0];
            player.Human = true;
            int whiffs = 0;
            engine.Whiffed += (athlete, reason) => whiffs++;

            Assert.IsTrue(RunUntil(engine, () => engine.ReadyToToss(player), 6f));
            engine.RequestToss(0, 1f);
            Assert.Greater(engine.TimeToIdeal(player), config.serveTimingWindow, "un lancer haut laisse du temps");

            engine.Swing(0, Swing(0.6f));

            Assert.AreEqual(1, whiffs);
            Assert.AreEqual(MatchEngine.Phase.Toss, engine.CurrentPhase, "la balle est toujours en l'air");
        }

        [Test]
        public void ComputerSeat_IgnoresSwings()
        {
            var engine = new MatchEngine(config, MatchMode.Solo, 3);
            Athlete player = engine.Athletes[0];
            player.Human = false;
            int whiffs = 0;
            engine.Whiffed += (athlete, reason) => whiffs++;

            RunUntil(engine, () => engine.CurrentPhase == MatchEngine.Phase.PreServe && engine.PhaseElapsed > 0.6f, 2f);
            engine.Swing(0, Swing(0.6f));

            Assert.AreEqual(0, whiffs, "un personnage tenu par l'ordinateur n'écoute pas les gestes");
        }

        [Test]
        public void SkipPause_ShortensTheCelebration()
        {
            var engine = new MatchEngine(config, MatchMode.Solo, 5);
            Assert.IsTrue(RunUntil(engine, () => engine.CurrentPhase == MatchEngine.Phase.PointOver, 120f), "un point se joue");
            Assert.IsFalse(engine.SkipPause(), "pas avant un court instant, pour ne pas passer par mégarde");

            RunUntil(engine, () => engine.PhaseElapsed > 0.7f, 2f);
            bool skipped = false;
            engine.PauseSkipped += () => skipped = true;

            Assert.IsTrue(engine.SkipPause());
            Assert.IsTrue(skipped);
            Assert.IsTrue(RunUntil(engine, () => engine.CurrentPhase == MatchEngine.Phase.PreServe, 0.5f), "le service suivant arrive aussitôt");
        }

        [Test]
        public void StrongerSwing_SendsAFasterServe()
        {
            float soft = ServeSpeed(0.1f);
            float hard = ServeSpeed(1f);

            Assert.Greater(hard, soft + 5f, "la puissance du geste doit se sentir");
        }

        float ServeSpeed(float power)
        {
            var engine = new MatchEngine(config, MatchMode.Solo, 3);
            Athlete player = engine.Athletes[0];
            player.Human = true;
            float speed = 0f;
            engine.BallHit += hit => speed = hit.Speed;
            RunUntil(engine, () => engine.ReadyToToss(player), 6f);
            engine.RequestToss(0, 0.5f);
            RunUntil(engine, () => engine.TimeToIdeal(player) <= 0f, 4f);
            engine.Swing(0, Swing(power));
            return speed;
        }
    }
}
