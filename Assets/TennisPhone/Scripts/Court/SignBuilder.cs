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

        /// <summary>Troisième nom : le programme Polaris. Son panneau est un dégradé du bleu au violet.</summary>
        public const string Polaris = "polaris";

        /// <summary>Couleur du panneau sous chaque logo : celle du fond de sa version claire.</summary>
        static readonly Color DeloitteBoard = Palette.Hex(0x0B0B0B);
        static readonly Color FabreBoard = Palette.Hex(0x004D9C);
        static readonly Color PolarisBoard = Palette.Hex(0x5A48C2);
        static readonly Color PolarisBlue = Palette.Hex(0x2143AE);
        static readonly Color PolarisViolet = Palette.Hex(0x9560D6);

        /// <summary>
        /// Largeur d'un logo pour une hauteur de 1, d'après son fichier d'origine. L'image que le jeu
        /// reçoit n'a plus ces proportions (elle est ramenée à des côtés en puissances de deux) : s'y
        /// fier écrasait le logo Polaris d'un quart en largeur.
        /// </summary>
        public static float LogoAspect(string image)
        {
            switch (image)
            {
                case "logo_deloitte_digital": return 1032f / 493f;
                case "logo_pierre_fabre": return 920f / 552f;
                case "logo_polaris": return 2824f / 1048f;
                default: return 2f;
            }
        }

        /// <summary>Vrai si ce texte est un des noms remplacés par un logo.</summary>
        public static bool IsBrand(string text) => text == DeloitteDigital || text == PierreFabre || text == Polaris;

        /// <summary>Les trois noms, dans l'ordre où les bandeaux les font tourner.</summary>
        public static readonly string[] Brands = { DeloitteDigital, PierreFabre, Polaris };

        static Font font;
        static Material textMaterial;
        static readonly System.Collections.Generic.Dictionary<string, Material> Logos = new System.Collections.Generic.Dictionary<string, Material>();
        static Material polarisBackdrop;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            font = null;
            textMaterial = null;
            polarisBackdrop = null;
            Logos.Clear();
        }

        /// <summary>Fond du panneau Polaris : dégradé du bleu (à gauche) au violet, comme sur son affiche.</summary>
        static Material PolarisBackdrop()
        {
            if (polarisBackdrop == null)
            {
                Shader shader = Shader.Find("TennisPhone/Logo");
                if (shader == null)
                {
                    return null;
                }

                const int width = 64;
                var texture = new Texture2D(width, 2, TextureFormat.RGBA32, false)
                {
                    name = "Dégradé Polaris", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
                for (int x = 0; x < width; x++)
                {
                    float t = x / (width - 1f);
                    Color color = Color.Lerp(PolarisBlue, PolarisViolet, t * t * (3f - 2f * t));
                    texture.SetPixel(x, 0, color);
                    texture.SetPixel(x, 1, color);
                }

                texture.Apply(false, true);
                polarisBackdrop = new Material(shader) { name = "Fond Polaris", mainTexture = texture };
                polarisBackdrop.SetColor("_Tint", new Color(0.92f, 0.92f, 0.92f, 1f));
                polarisBackdrop.renderQueue = 2990;
            }

            return polarisBackdrop;
        }

        static void AddQuad(Transform board, string name, Material material, Vector3 position, Vector2 size)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(board, false);
            quad.transform.localPosition = position;
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>Logo qui remplace ce texte, ou null : matière prête à poser, et couleur de son panneau.</summary>
        static Material LogoFor(string text, out Color board)
        {
            board = text == PierreFabre ? FabreBoard : (text == Polaris ? PolarisBoard : DeloitteBoard);
            string image = text == DeloitteDigital ? "logo_deloitte_digital"
                : (text == PierreFabre ? "logo_pierre_fabre" : (text == Polaris ? "logo_polaris" : null));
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
            float height = size.y * 0.9f;
            float width = height * LogoAspect(logo.mainTexture.name);
            if (width > size.x * 0.9f)
            {
                height *= size.x * 0.9f / width;
                width = size.x * 0.9f;
            }

            bool twice = size.x >= width * 2.8f;
            foreach (float x in twice ? new[] { -size.x * 0.25f, size.x * 0.25f } : new[] { 0f })
            {
                AddQuad(board, "Logo", logo, new Vector3(x, 0f, -0.026f), new Vector2(width, height));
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
                Material backdrop = text == Polaris ? PolarisBackdrop() : null;
                if (backdrop != null)
                {
                    AddQuad(board, "Fond", backdrop, new Vector3(0f, 0f, -0.023f), size);
                }

                // Le logo Polaris porte sa devise : un peu d'air autour, pour qu'il respire.
                AddLogos(board, logo, text == Polaris ? new Vector2(size.x, size.y * 0.92f) : size);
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
