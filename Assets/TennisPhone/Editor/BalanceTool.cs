using UnityEditor;
using UnityEngine;

namespace TennisPhone.EditorTools
{
    /// <summary>
    /// Équilibrage : fait jouer des sets entiers à des joueurs automatiques (débutant, moyen, bon)
    /// contre chaque niveau de l'ordinateur, en duel et en double, et écrit le tableau dans la console.
    /// Menu « TennisPhone > Simuler des sets (equilibrage) ». Compter une minute environ.
    /// </summary>
    public static class BalanceTool
    {
        const int SetsPerCase = 8;

        [MenuItem("TennisPhone/Simuler des sets (equilibrage)")]
        public static void Run()
        {
            GameplayConfig config = SceneBuilder.EnsureGameplayConfig();
            MatchSimulation.StartTable(Object.Instantiate(config), SetsPerCase, 4242);
            Debug.Log("[TennisPhone] Simulation de sets lancée : le tableau arrive dans la console.");
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            string status = MatchSimulation.TableStatus();
            if (status == "en cours")
            {
                return;
            }

            EditorApplication.update -= Poll;
            Debug.Log("[TennisPhone] Sets simulés (" + SetsPerCase + " par cas) :\n" + status);
        }
    }
}
