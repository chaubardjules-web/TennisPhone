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

            // Les shaders du gazon connaissent le court : lignes sans brins, usure, ombre du filet.
            Shader.SetGlobalVector("_CourtDims", new Vector4(halfWidth, halfLength, court.ServiceLine, singlesHalf));
            Shader.SetGlobalVector("_NetDims", new Vector4(court.NetHalfWidth, court.NetHeightCenter, court.NetHeightPosts, 0f));
            Shader.SetGlobalVector("_NetHit", new Vector4(0f, 0f, -100f, 0f));
            if (Palette.Evening)
            {
                BuildGrass(root, halfWidth + 6f, halfLength + 12f);
            }

            BuildNet(visual, court);
            return visual;
        }

        /// <summary>Nombre de couches de brins d'herbe, et hauteur des plus hauts brins, en mètres.</summary>
        const int GrassLayers = 10;
        const float GrassHeight = 0.036f;

        /// <summary>
        /// Brins d'herbe en relief sur tout le sol du stade : des couches fines empilées, chacune ne
        /// gardant que les brins assez hauts (shader « TennisPhone/GrassShell »).
        /// </summary>
        static void BuildGrass(Transform root, float halfX, float halfZ)
        {
            Material material = Palette.GrassShell;
            if (material == null)
            {
                return;
            }

            var vertices = new Vector3[GrassLayers * 4];
            var normals = new Vector3[GrassLayers * 4];
            var uvs = new Vector2[GrassLayers * 4];
            var triangles = new int[GrassLayers * 6];
            for (int i = 0; i < GrassLayers; i++)
            {
                // Les couches du haut d'abord : elles cachent une partie de celles du dessous.
                int layer = GrassLayers - i;
                float level = layer / (float)GrassLayers;
                float y = 0.003f + GrassHeight * level;
                int v = i * 4;
                vertices[v] = new Vector3(-halfX, y, -halfZ);
                vertices[v + 1] = new Vector3(-halfX, y, halfZ);
                vertices[v + 2] = new Vector3(halfX, y, halfZ);
                vertices[v + 3] = new Vector3(halfX, y, -halfZ);
                for (int k = 0; k < 4; k++)
                {
                    normals[v + k] = Vector3.up;
                    uvs[v + k] = new Vector2(level, 0f);
                }

                int t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }

            var mesh = new Mesh { name = "Brins d'herbe", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
            mesh.RecalculateBounds();
            var holder = new GameObject("Brins d'herbe");
            holder.transform.SetParent(root, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        static void BuildNet(CourtVisual visual, CourtDimensions court)
        {
            var net = new GameObject("Filet").transform;
            net.SetParent(visual.Root, false);

            float halfWidth = court.NetHalfWidth;
            visual.NetHalfWidth = halfWidth;

            // Poteaux ronds, vert sombre, coiffés d'un bouchon.
            Color post = Palette.Hex(0x16352A);
            foreach (float side in new[] { -1f, 1f })
            {
                string suffix = side < 0f ? " gauche" : " droit";
                float height = court.NetHeightPosts + 0.03f;
                Primitive(PrimitiveType.Cylinder, net, "Poteau" + suffix, new Vector3(side * (halfWidth + 0.03f), height * 0.5f, 0f),
                    Quaternion.identity, new Vector3(0.085f, height * 0.5f, 0.085f), post);
                Primitive(PrimitiveType.Sphere, net, "Bouchon" + suffix, new Vector3(side * (halfWidth + 0.03f), height, 0f),
                    Quaternion.identity, new Vector3(0.095f, 0.05f, 0.095f), post);
            }

            // Repères le long du filet, gardés pour les effets qui cherchent où la balle a touché.
            const int panels = 16;
            float panelWidth = halfWidth * 2f / panels;
            visual.NetPanels = new Transform[panels];
            for (int i = 0; i < panels; i++)
            {
                var panel = new GameObject("Repère " + (i + 1)).transform;
                panel.SetParent(net, false);
                panel.localPosition = new Vector3(-halfWidth + panelWidth * (i + 0.5f), 0f, 0f);
                visual.NetPanels[i] = panel;
            }

            NetMesh(net, court);
        }

        /// <summary>
        /// Le filet : un seul maillage qui suit sa courbe (plus bas au centre), fin assez pour onduler.
        /// La maille, la bande et la sangle sont dessinées par le shader « TennisPhone/Net ».
        /// </summary>
        static void NetMesh(Transform parent, CourtDimensions court)
        {
            Shader shader = Shader.Find("TennisPhone/Net");
            if (shader == null)
            {
                return;
            }

            const int columns = 96;
            const int rows = 14;
            float halfWidth = court.NetHalfWidth;
            var vertices = new Vector3[(columns + 1) * (rows + 1)];
            var uvs = new Vector2[vertices.Length];
            var shapes = new Vector2[vertices.Length];
            for (int c = 0; c <= columns; c++)
            {
                float x = Mathf.Lerp(-halfWidth, halfWidth, c / (float)columns);
                float top = court.NetHeightAt(x);
                for (int r = 0; r <= rows; r++)
                {
                    float y = top * r / rows;
                    int index = c * (rows + 1) + r;
                    vertices[index] = new Vector3(x, y, 0f);
                    uvs[index] = new Vector2(x, y);
                    shapes[index] = new Vector2(top, halfWidth);
                }
            }

            var triangles = new int[columns * rows * 6];
            int t = 0;
            for (int c = 0; c < columns; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    int a = c * (rows + 1) + r;
                    int b = a + rows + 1;
                    triangles[t++] = a;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = b + 1;
                }
            }

            var mesh = new Mesh { name = "Filet", vertices = vertices, uv = uvs, uv2 = shapes, triangles = triangles };
            mesh.RecalculateBounds();
            Bounds bounds = mesh.bounds;
            bounds.Expand(new Vector3(0f, 0f, 0.4f));
            mesh.bounds = bounds;

            var holder = new GameObject("Maille");
            holder.transform.SetParent(parent, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(shader) { name = "Filet" };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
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
