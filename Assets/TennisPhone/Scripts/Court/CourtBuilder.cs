using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>Ce que le reste de l'affichage a besoin de retrouver dans le court construit.</summary>
    public sealed class CourtVisual
    {
        /// <summary>Une ligne du court et la zone qu'elle couvre au sol (x et z, en mètres).</summary>
        public struct Line
        {
            public Renderer Renderer;
            public Rect Area;
        }

        public Transform Root;
        public readonly List<Line> Lines = new List<Line>();

        /// <summary>Panneaux du filet, de gauche à droite.</summary>
        public Transform[] NetPanels;

        public float NetHalfWidth;

        /// <summary>Ligne la plus proche de ce point du sol.</summary>
        public Renderer NearestLine(Vector3 point)
        {
            Renderer nearest = null;
            float best = float.MaxValue;
            foreach (Line line in Lines)
            {
                float dx = Mathf.Max(line.Area.xMin - point.x, 0f, point.x - line.Area.xMax);
                float dz = Mathf.Max(line.Area.yMin - point.z, 0f, point.z - line.Area.yMax);
                float distance = dx * dx + dz * dz;
                if (distance < best)
                {
                    best = distance;
                    nearest = line.Renderer;
                }
            }

            return nearest;
        }

        /// <summary>Panneau du filet à cette position en largeur.</summary>
        public Transform NetPanelAt(float x)
        {
            if (NetPanels == null || NetPanels.Length == 0 || NetHalfWidth <= 0f)
            {
                return null;
            }

            float ratio = Mathf.InverseLerp(-NetHalfWidth, NetHalfWidth, x);
            return NetPanels[Mathf.Clamp(Mathf.FloorToInt(ratio * NetPanels.Length), 0, NetPanels.Length - 1)];
        }
    }

    /// <summary>
    /// Construit le court à partir de formes simples : sol, surface de jeu, lignes, filet et poteaux.
    /// Les dimensions viennent de GameplayConfig, donc un changement de réglage se voit au lancement.
    /// Les couleurs viennent de Palette ; les matériaux sont partagés entre les objets.
    /// </summary>
    public static class CourtBuilder
    {
        const float LineWidth = 0.05f;
        const float BaselineWidth = 0.1f;
        const float LineHeight = 0.004f;

        public static CourtVisual Build(CourtDimensions court)
        {
            var visual = new CourtVisual { Root = new GameObject("Court").transform };
            Transform root = visual.Root;

            float halfLength = court.HalfLength;
            float halfWidth = court.HalfWidth;

            // Largeur du simple : c'est elle qui borne les carrés de service. Si le court est
            // plus large (double), les couloirs sont tracés de chaque côté.
            float singlesHalf = court.ServiceHalfWidth > 0f ? Mathf.Min(court.ServiceHalfWidth, halfWidth) : halfWidth;
            bool alleys = halfWidth - singlesHalf > 0.2f;

            Transform surround = Box(root, "Abords", new Vector3(0f, -0.05f, 0f),
                new Vector3(halfWidth * 2f + 12f, 0.1f, halfLength * 2f + 24f), Palette.Abords);
            if (Palette.Evening)
            {
                // Le soir, une seule matière de gazon pour le court et ses abords : les bandes
                // de tonte courent dans le sens du court, d'un mur à l'autre.
                surround.GetComponent<Renderer>().sharedMaterial = Palette.Ground;
            }

            // Surface de jeu, en bandes alternées pour donner du relief à la profondeur.
            const int stripes = 12;
            float stripeLength = halfLength * 2f / stripes;
            for (int i = 0; i < stripes; i++)
            {
                float z = -halfLength + stripeLength * (i + 0.5f);
                Transform stripe = Box(root, "Bande " + (i + 1), new Vector3(0f, 0.001f, z),
                    new Vector3(halfWidth * 2f, 0.002f, stripeLength), i % 2 == 0 ? Palette.Court : Palette.CourtStripe);
                if (Palette.Evening)
                {
                    stripe.GetComponent<Renderer>().sharedMaterial = Palette.Ground;
                }
            }

            // Lignes : fond, côtés, service, centre.
            Line(visual, "Ligne de fond (camp 0)", 0f, -halfLength + BaselineWidth * 0.5f, halfWidth * 2f, BaselineWidth);
            Line(visual, "Ligne de fond (camp 1)", 0f, halfLength - BaselineWidth * 0.5f, halfWidth * 2f, BaselineWidth);
            Line(visual, "Ligne de côté gauche", -singlesHalf + LineWidth * 0.5f, 0f, LineWidth, halfLength * 2f);
            Line(visual, "Ligne de côté droite", singlesHalf - LineWidth * 0.5f, 0f, LineWidth, halfLength * 2f);
            if (alleys)
            {
                Line(visual, "Ligne de couloir gauche", -halfWidth + LineWidth * 0.5f, 0f, LineWidth, halfLength * 2f);
                Line(visual, "Ligne de couloir droite", halfWidth - LineWidth * 0.5f, 0f, LineWidth, halfLength * 2f);
            }

            Line(visual, "Ligne de service (camp 0)", 0f, -court.ServiceLine, singlesHalf * 2f, LineWidth);
            Line(visual, "Ligne de service (camp 1)", 0f, court.ServiceLine, singlesHalf * 2f, LineWidth);
            Line(visual, "Ligne centrale", 0f, 0f, LineWidth, court.ServiceLine * 2f);
            Line(visual, "Marque centrale (camp 0)", 0f, -halfLength + 0.15f, LineWidth, 0.3f);
            Line(visual, "Marque centrale (camp 1)", 0f, halfLength - 0.15f, LineWidth, 0.3f);

            BuildNet(visual, court);
            return visual;
        }

        static void BuildNet(CourtVisual visual, CourtDimensions court)
        {
            var net = new GameObject("Filet").transform;
            net.SetParent(visual.Root, false);

            float halfWidth = court.NetHalfWidth;
            visual.NetHalfWidth = halfWidth;

            foreach (float side in new[] { -1f, 1f })
            {
                string suffix = side < 0f ? " gauche" : " droit";
                Box(net, "Poteau" + suffix, new Vector3(side * halfWidth, court.NetHeightPosts * 0.5f, 0f),
                    new Vector3(0.075f, court.NetHeightPosts, 0.075f), Palette.Encre);
            }

            // Le filet est découpé en panneaux pour suivre sa courbe : plus bas au centre.
            const int panels = 16;
            float panelWidth = halfWidth * 2f / panels;
            visual.NetPanels = new Transform[panels];
            for (int i = 0; i < panels; i++)
            {
                float x = -halfWidth + panelWidth * (i + 0.5f);
                float height = court.NetHeightAt(x);

                var panel = new GameObject("Panneau " + (i + 1)).transform;
                panel.SetParent(net, false);
                panel.localPosition = new Vector3(x, 0f, 0f);
                visual.NetPanels[i] = panel;

                // Maille fine : un seul rectangle par panneau, couvert d'un dessin de mailles répété.
                Transform mesh = NetMesh(panel, panelWidth, height - 0.08f);
                mesh.localPosition = new Vector3(0f, 0f, 0f);
                // La bande suit la pente du filet d'un bord du panneau à l'autre : pas de marche entre deux panneaux.
                float leftHeight = court.NetHeightAt(x - panelWidth * 0.5f);
                float rightHeight = court.NetHeightAt(x + panelWidth * 0.5f);
                Transform band = Primitive(PrimitiveType.Cube, panel, "Bande", new Vector3(0f, (leftHeight + rightHeight) * 0.5f - 0.045f, 0f),
                    Quaternion.Euler(0f, 0f, Mathf.Atan2(rightHeight - leftHeight, panelWidth) * Mathf.Rad2Deg),
                    new Vector3(panelWidth + 0.01f, 0.09f, 0.022f), Palette.Hex(0xFFFFFF));
                band.GetComponent<Renderer>().sharedMaterial = Palette.Lumineux(Palette.Hex(0xFFFFFF), Palette.Hex(0xFFFFFF) * 0.35f);
            }

            Box(net, "Sangle centrale", new Vector3(0f, court.NetHeightCenter * 0.5f, 0f),
                new Vector3(0.05f, court.NetHeightCenter, 0.015f), Palette.Creme);
        }

        /// <summary>Côté d'une maille du filet, en mètres.</summary>
        const float NetCell = 0.045f;

        static Material netMaterial;

        /// <summary>Un panneau de filet : un rectangle dont le dessin de mailles se répète tous les 4,5 cm.</summary>
        static Transform NetMesh(Transform parent, float width, float height)
        {
            if (netMaterial == null)
            {
                // Une maille : fil sombre sur deux bords, le reste transparent.
                const int size = 32;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                {
                    name = "Maille du filet",
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 8,
                };
                var pixels = new Color[size * size];
                Color thread = Palette.Encre;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        bool onThread = x < 5 || y < 5;
                        pixels[y * size + x] = new Color(thread.r, thread.g, thread.b, onThread ? 0.95f : 0.06f);
                    }
                }

                texture.SetPixels(pixels);
                texture.Apply(true, true);
                netMaterial = Palette.NewVoile(Color.white);
                netMaterial.name = "Filet";
                netMaterial.mainTexture = texture;
            }

            var mesh = new Mesh { name = "Panneau de filet" };
            float half = width * 0.5f;
            mesh.vertices = new[] { new Vector3(-half, 0f, 0f), new Vector3(half, 0f, 0f), new Vector3(half, height, 0f), new Vector3(-half, height, 0f) };
            float u0 = (parent.localPosition.x - half) / NetCell;
            float u1 = (parent.localPosition.x + half) / NetCell;
            float v1 = height / NetCell;
            mesh.uv = new[] { new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, v1), new Vector2(u0, v1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var holder = new GameObject("Maille");
            holder.transform.SetParent(parent, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            Palette.AsVeil(renderer, netMaterial);
            return holder.transform;
        }

        static void Line(CourtVisual visual, string name, float x, float z, float width, float length)
        {
            Transform line = Box(visual.Root, name, new Vector3(x, LineHeight, z), new Vector3(width, LineHeight, length), Palette.Creme);
            visual.Lines.Add(new CourtVisual.Line
            {
                Renderer = line.GetComponent<Renderer>(),
                Area = new Rect(x - width * 0.5f, z - length * 0.5f, width, length),
            });
        }

        /// <summary>Crée un pavé sans collision, de la couleur donnée.</summary>
        public static Transform Box(Transform parent, string name, Vector3 position, Vector3 scale, Color color)
        {
            return Primitive(PrimitiveType.Cube, parent, name, position, Quaternion.identity, scale, color);
        }

        /// <summary>Crée une forme sans collision, en matériau Mat partagé de la couleur donnée.</summary>
        public static Transform Primitive(PrimitiveType type, Transform parent, string name, Vector3 position,
            Quaternion rotation, Vector3 scale, Color color)
        {
            return Primitive(type, parent, name, position, rotation, scale, Palette.Mat(color));
        }

        /// <summary>Crée une forme sans collision, avec le matériau partagé donné.</summary>
        public static Transform Primitive(PrimitiveType type, Transform parent, string name, Vector3 position,
            Quaternion rotation, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }
    }
}
