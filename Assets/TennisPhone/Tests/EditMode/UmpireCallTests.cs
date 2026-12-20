using NUnit.Framework;
using UnityEngine;

namespace TennisPhone.Tests
{
    /// <summary>Les phrases de l'arbitre : la bonne phrase pour chaque score, et son enregistrement.</summary>
    public class UmpireCallTests
    {
        static void Win(MatchScore score, int side, int points)
        {
            for (int i = 0; i < points; i++)
            {
                score.PointWonBy(side);
            }
        }

        [Test]
        public void ScoreCall_ServerFirst()
        {
            var score = new MatchScore(3, false, 0);

            Assert.IsNull(SoundPlayer.ScoreCall(score));
            score.PointWonBy(0);
            Assert.AreEqual("score_15_0", SoundPlayer.ScoreCall(score));
            score.PointWonBy(1);
            Assert.AreEqual("score_15_a", SoundPlayer.ScoreCall(score));
            score.PointWonBy(1);
            Assert.AreEqual("score_15_30", SoundPlayer.ScoreCall(score));
            score.PointWonBy(1);
            Assert.AreEqual("score_15_40", SoundPlayer.ScoreCall(score));
        }

        [Test]
        public void ScoreCall_ReceiverServes_ItsPointsComeFirst()
        {
            var score = new MatchScore(3, false, 1);

            score.PointWonBy(1);
            score.PointWonBy(1);
            score.PointWonBy(0);
            Assert.AreEqual("score_30_15", SoundPlayer.ScoreCall(score));
        }

        [Test]
        public void ScoreCall_DeuceAndAdvantage()
        {
            var score = new MatchScore(3, false, 0);

            Win(score, 0, 2);
            Win(score, 1, 2);
            Assert.AreEqual("score_30_a", SoundPlayer.ScoreCall(score));
            score.PointWonBy(0);
            score.PointWonBy(1);
            Assert.AreEqual("score_egalite", SoundPlayer.ScoreCall(score));
            score.PointWonBy(1);
            Assert.AreEqual("score_avantage_retour", SoundPlayer.ScoreCall(score));
            score.PointWonBy(0);
            Assert.AreEqual("score_egalite", SoundPlayer.ScoreCall(score));
            score.PointWonBy(0);
            Assert.AreEqual("score_avantage_service", SoundPlayer.ScoreCall(score));
        }

        [Test]
        public void GamesCall_LeaderFirst()
        {
            var score = new MatchScore(6, false, 0);

            Win(score, 1, 4);
            Assert.AreEqual("jeux_1_0", SoundPlayer.GamesCall(score));
            Win(score, 0, 4);
            Assert.AreEqual("jeux_1_partout", SoundPlayer.GamesCall(score));
            Win(score, 0, 8);
            Assert.AreEqual("jeux_3_1", SoundPlayer.GamesCall(score));
        }

        [Test]
        public void EveryCall_HasItsRecording()
        {
            // Tous les scores d'un jeu, par les deux serveurs.
            for (int server = 0; server < 2; server++)
            {
                for (int a = 0; a <= 5; a++)
                {
                    for (int b = 0; b <= 5; b++)
                    {
                        bool finished = (a >= 4 || b >= 4) && Mathf.Abs(a - b) >= 2;
                        if (finished || a + b == 0 || Mathf.Abs(a - b) > 4)
                        {
                            continue;
                        }

                        var score = new MatchScore(3, false, server);
                        bool reached = true;
                        int wonA = 0;
                        int wonB = 0;
                        while (reached && (wonA < a || wonB < b))
                        {
                            // Les points sont donnés à tour de rôle : le jeu ne finit pas en chemin.
                            bool giveA = wonA < a && (wonB >= b || wonA <= wonB);
                            ScoreEvent result = score.PointWonBy(giveA ? 0 : 1);
                            wonA += giveA ? 1 : 0;
                            wonB += giveA ? 0 : 1;
                            reached = result == ScoreEvent.Point;
                        }

                        if (!reached)
                        {
                            continue;
                        }

                        string call = SoundPlayer.ScoreCall(score);
                        Assert.IsNotNull(call, a + "-" + b);
                        Assert.IsNotNull(Resources.Load<AudioClip>("Audio/" + call), call);
                    }
                }
            }

            // Tous les scores en jeux d'un set en six jeux, hors fin du set.
            for (int high = 1; high <= 5; high++)
            {
                for (int low = 0; low <= high; low++)
                {
                    var score = new MatchScore(6, false, 0);
                    for (int game = 0; game < high; game++)
                    {
                        Win(score, 0, 4);
                    }

                    for (int game = 0; game < low; game++)
                    {
                        Win(score, 1, 4);
                    }

                    string call = SoundPlayer.GamesCall(score);
                    Assert.IsNotNull(Resources.Load<AudioClip>("Audio/" + call), call);
                }
            }

            foreach (string name in new[] { "arbitre_jeu", "arbitre_jeu_set_match", "arbitre_faute", "arbitre_double_faute", "arbitre_prets", "arbitre_balle_de_match" })
            {
                Assert.IsNotNull(Resources.Load<AudioClip>("Audio/" + name), name);
            }
        }
    }
}
