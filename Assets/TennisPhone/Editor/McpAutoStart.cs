using UnityEditor;

namespace TennisPhone.EditorTools
{
    /// <summary>
    /// Active le démarrage automatique du pont « MCP for Unity » à l'ouverture de l'éditeur, pour
    /// que l'éditeur reste pilotable sans cliquer sur « Start Server » à chaque lancement.
    /// Ne fait rien si l'option est déjà cochée.
    /// </summary>
    [InitializeOnLoad]
    static class McpAutoStart
    {
        const string AutoStartKey = "MCPForUnity.AutoStartOnLoad";

        static McpAutoStart()
        {
            if (EditorPrefs.GetBool(AutoStartKey, false))
            {
                return;
            }

            EditorPrefs.SetBool(AutoStartKey, true);

            // Le pont lit cette option au chargement des scripts : on les recharge une fois.
            EditorApplication.delayCall += EditorUtility.RequestScriptReload;
        }
    }
}
