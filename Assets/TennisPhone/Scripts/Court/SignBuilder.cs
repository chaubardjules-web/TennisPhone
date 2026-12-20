using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Panneaux du décor : bandeaux le long du court et pancartes du public.
    /// Le texte est un TextMesh dans la police par défaut d'Unity, avec un shader qui le laisse
    /// passer derrière les objets (Resources/Shaders/Text3D). Les deux noms de la maison sont
    /// remplacés par leur logo (Resources/Textures/logo_*.png, fournis par le joueur), sur un
    /// panneau à leur couleur ; si une image manque, le texte reste.
    /// </summary>
    public static class SignBuilder
    {
        /// <summary>Premier nom des bandeaux ; en texte, le point est vert, comme sur le logo.</summary>
        public const string DeloitteDigital = "Deloitte<color=#86BC25>.</color> Digital";

        /// <summary>Second nom des bandeaux.</summary>
        public const string PierreFabre = "Pierre Fabre";

        /// <summary>Couleur du panneau sous chaque logo : celle du fond de sa version claire.</summary>
        static readonly Color DeloitteBoard = Palette.Hex(0x0B0B0B);
        static readonly Color FabreBoard = Palette.Hex(0x004D9C);

        static Font font;
        static Material textMaterial;
        static readonly System.Collections.Generic.Dictionary<string, Material> Logos = new System.Collections.Generic.Dictionary<string, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            font = null;
            textMaterial = null;
            Logos.Clear();
        }

        /// <summary>Logo qui remplace ce texte, ou null : matière prête à poser, et couleur de son panneau.</summary>
        static Material LogoFor(string text, out Color board)
        {
            board = text == PierreFabre ? FabreBoard : DeloitteBoard;
            string image = text == DeloitteDigital ? "logo_deloitte_digital" : (text == PierreFabre ? "logo_pierre_fabre" : null);
            if (image == null)
            {
                return null;
            }

            if (!Logos.TryGetValue(image, out Material material))
            {
                Texture2D texture = Textures.Load(image, false);
                Shader shader = Shader.Find("TennisPhone/Logo");
                if (texture != null && shader != null)
                {
                    material = new Material(shader) { name = "Logo " + image, mainTexture = texture };
                    material.SetColor("_Tint", new Color(0.94f, 0.94f, 0.94f, 1f));
                }

                Logos[image] = material;
            }

            return material;
        }

        /// <summary>Pose le logo sur la face avant d'un panneau : deux fois si le panneau est long.</summary>
        static void AddLogos(Transform board, Material logo, Vector2 size)
        {
            Texture texture = logo.mainTexture;
            float height = size.y * 0.9f;
            float width = height * texture.width / texture.height;
            if (width > size.x * 0.9f)
            {
                height *= size.x * 0.9f / width;
                width = size.x * 0.9f;
            }

            bool twice = size.x >= width * 2.8f;
            foreach (float x in twice ? new[] { -size.x * 0.25f, size.x * 0.25f } : new[] { 0f })
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Logo";
                Object.Destroy(quad.GetComponent<Collider>());
                quad.transform.SetParent(board, false);
                quad.transform.localPosition = new Vector3(x, 0f, -0.026f);
                quad.transform.localScale = new Vector3(width, height, 1f);
                var renderer = quad.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = logo;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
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

            Material logo = LogoFor(text, out Color brand);
            Transform panel = CourtBuilder.Box(board, "Panneau", Vector3.zero, new Vector3(size.x, size.y, 0.04f), logo != null ? brand : boardColor);
            panel.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (logo != null)
            {
                AddLogos(board, logo, size);
            }
            else
            {
                Label(board, text, new Vector3(0f, 0f, -0.026f), new Vector2(size.x * 0.88f, size.y * 0.62f), textColor);
            }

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
