using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Panneaux à texte du décor : bandeaux le long du court et pancartes du public.
    /// Le texte est un TextMesh dans la police par défaut d'Unity, avec un shader qui le laisse
    /// passer derrière les objets (Resources/Shaders/Text3D).
    /// </summary>
    public static class SignBuilder
    {
        /// <summary>Texte du clin d'œil : le point est vert, comme sur le logo.</summary>
        public const string DeloitteDigital = "Deloitte<color=#86BC25>.</color> Digital";

        /// <summary>Second nom sur les bandeaux, en texte lui aussi (aucun logo).</summary>
        public const string PierreFabre = "Pierre Fabre";

        static Font font;
        static Material textMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            font = null;
            textMaterial = null;
        }

        static void EnsureFont()
        {
            if (font != null)
            {
                return;
            }

            font = Resources.Load<Font>("Fonts/Baloo2-ExtraBold");
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            Shader shader = Resources.Load<Shader>("Shaders/Text3D");
            textMaterial = shader != null ? new Material(shader) : new Material(font.material);
            textMaterial.name = "Texte du décor";
            textMaterial.mainTexture = font.material.mainTexture;

            // La texture d'une police dynamique est refaite quand de nouveaux caractères arrivent.
            Font.textureRebuilt += rebuilt =>
            {
                if (rebuilt == font && textMaterial != null)
                {
                    textMaterial.mainTexture = font.material.mainTexture;
                }
            };
        }

        /// <summary>Panneau plein avec un texte centré, lisible du côté de sa face avant (-z local).</summary>
        /// <param name="size">Largeur et hauteur du panneau, en mètres.</param>
        public static Transform Board(Transform parent, string name, Vector3 position, Quaternion rotation, Vector2 size,
            string text, Color boardColor, Color textColor)
        {
            var board = new GameObject(name).transform;
            board.SetParent(parent, false);
            board.localPosition = position;
            board.localRotation = rotation;

            Transform panel = CourtBuilder.Box(board, "Panneau", Vector3.zero, new Vector3(size.x, size.y, 0.04f), boardColor);
            panel.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Label(board, text, new Vector3(0f, 0f, -0.026f), new Vector2(size.x * 0.88f, size.y * 0.62f), textColor);
            return board;
        }

        /// <summary>Texte seul, mis à l'échelle pour tenir dans la zone donnée.</summary>
        public static Transform Label(Transform parent, string text, Vector3 position, Vector2 area, Color color)
        {
            EnsureFont();
            var holder = new GameObject("Texte");
            var mesh = holder.AddComponent<TextMesh>();
            mesh.font = font;
            mesh.fontSize = 96;
            mesh.characterSize = 0.1f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.richText = true;
            mesh.fontStyle = FontStyle.Bold;
            mesh.color = color;
            mesh.text = text;

            var renderer = holder.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = textMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // Mesuré à plat, avant d'être accroché au panneau.
            Vector3 bounds = renderer.bounds.size;
            float scale = 1f;
            if (bounds.x > 1e-3f && bounds.y > 1e-3f)
            {
                scale = Mathf.Min(area.x / bounds.x, area.y / bounds.y);
            }

            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = position;
            holder.transform.localRotation = Quaternion.identity;
            holder.transform.localScale = Vector3.one * scale;
            return holder.transform;
        }
    }
}
