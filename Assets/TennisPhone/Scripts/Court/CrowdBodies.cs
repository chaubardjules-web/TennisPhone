using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Le public en volume : chaque spectateur est un petit corps en relief (buste bombé, tête
    /// arrondie, deux bras articulés à l'épaule) sur lequel est posée son image peinte. Les corps
    /// sont fusionnés en un maillage, dessiné en une fois et animé par le shader
    /// « TennisPhone/CrowdBody » : chacun se balance, se lève, lève vraiment les bras.
    ///
    /// L'image du public (Resources/Textures/public.png) porte les spectateurs assis en bas et les
    /// mêmes, bras levés, en haut ; une case fait 204 x 512 points et couvre 0,344 x 0,86 m.
    /// Repère d'un spectateur : x vers sa droite, y vers le haut, z vers l'avant (le court).
    /// </summary>
    public sealed class CrowdBodies
    {
        /// <summary>Taille d'une case de l'image, en points, et taille d'un point en mètres.</summary>
        const float CellWidth = 204f;
        const float CellHeight = 512f;
        const float Pixel = 0.86f / CellHeight;

        // Repères d'une case, en points depuis son coin haut gauche (mêmes pour tous : les
        // spectateurs y sont cadrés de la même façon).
        const float TorsoTop = 292f;
        const float HeadLeft = 34f;
        const float HeadRight = 170f;
        const float HeadTop = 108f;
        const float HeadBottom = 302f;

        /// <summary>De combien la tête est plus basse dans l'image « bras levés », en points.</summary>
        public const float CheerHeadDrop = 18f;

        // Bras levé de l'image « bras levés » : bande de 60 points de large, de l'épaule à la main.
        const float ArmHalfWidth = 30f;
        const float ArmShoulderX = 44f;
        const float ArmStripX = 35f;
        const float ArmShoulderY = 318f;
        const float ArmTop = 26f;

        readonly List<Vector3> feet = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Vector3> offsets = new List<Vector3>();
        readonly List<Vector4> tempers = new List<Vector4>();
        readonly List<Vector3> pivots = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        Vector3 foot;
        Vector4 temper;
        Rect cell;
        bool mirrored;
        float scale;
        float tone;

        public int Count { get; private set; }

        /// <summary>Ajoute un spectateur.</summary>
        /// <param name="place">Milieu du bas de sa case (le siège).</param>
        /// <param name="facing">Direction vers laquelle il regarde.</param>
        /// <param name="size">Taille, autour de 1.</param>
        /// <param name="seated">Sa case dans l'image des spectateurs assis (x, y, largeur, hauteur, de 0 à 1).</param>
        /// <param name="mirror">Vrai s'il est retourné de gauche à droite.</param>
        /// <param name="shade">Éclairement de sa place, de 0 à 1.</param>
        /// <param name="seed">Graine de son rythme, de 0 à 1.</param>
        /// <param name="eager">Seuil d'enthousiasme, de 0 (se lève au moindre bruit) à 1.</param>
        public void Add(Vector3 place, Vector3 facing, float size, Rect seated, bool mirror, float shade, float seed, float eager)
        {
            foot = place;
            facing.y = 0f;
            facing.Normalize();
            temper = new Vector4(seed, eager, facing.x, facing.z);
            cell = seated;
            mirrored = mirror;
            scale = size;
            tone = shade;
            Count++;

            Torso();
            Head();
            Arm(-1f);
            Arm(1f);
        }

        /// <summary>Coordonnées dans l'image d'un point de la case (points depuis le coin haut gauche).</summary>
        Vector2 Uv(float px, float py, bool cheering)
        {
            if (mirrored)
            {
                px = CellWidth - px;
            }

            float u = cell.x + px / CellWidth * cell.width;
            float v = cell.yMax - py / CellHeight * cell.height;
            return new Vector2(u, v * 0.5f + (cheering ? 0.5f : 0f));
        }

        /// <summary>Position, dans le repère du spectateur, d'un point de la case posé à plat (z = 0).</summary>
        Vector3 Flat(float px, float py)
        {
            return new Vector3((px - CellWidth * 0.5f) * Pixel, (CellHeight - py) * Pixel, 0f) * scale;
        }

        int Vertex(Vector3 offset, Vector3 normal, Vector2 uv, float part, Vector3 pivot)
        {
            feet.Add(foot);
            normals.Add(normal);
            uvs.Add(uv);
            offsets.Add(offset);
            tempers.Add(temper);
            pivots.Add(pivot);
            colors.Add(new Color(tone, part, 0f, 1f));
            return feet.Count - 1;
        }

        void Quad(int a, int b, int c, int d)
        {
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(b);
            triangles.Add(a);
            triangles.Add(d);
            triangles.Add(c);
        }

        /// <summary>Buste : un panneau bombé vers l'avant, du siège aux épaules.</summary>
        void Torso()
        {
            const int columns = 6;
            const float bulge = 0.1f;
            var top = new int[columns + 1];
            var bottom = new int[columns + 1];
            for (int i = 0; i <= columns; i++)
            {
                float t = i / (float)columns;
                float px = t * CellWidth;
                float angle = (t - 0.5f) * Mathf.PI * 0.94f;
                var normal = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 forward = Vector3.forward * (bulge * Mathf.Cos(angle) * scale);
                top[i] = Vertex(Flat(px, TorsoTop) + forward * 0.8f, normal, Uv(px, TorsoTop, false), 0f, Vector3.zero);
                bottom[i] = Vertex(Flat(px, CellHeight) + forward, normal, Uv(px, CellHeight, false), 0f, Vector3.zero);
            }

            for (int i = 0; i < columns; i++)
            {
                Quad(bottom[i], bottom[i + 1], top[i + 1], top[i]);
            }
        }

        /// <summary>Tête : un demi-ovoïde en avant du buste, qui porte le visage et les cheveux.</summary>
        void Head()
        {
            const int columns = 5;
            const int rows = 5;
            const float depth = 0.085f;
            var grid = new int[columns + 1, rows + 1];
            for (int i = 0; i <= columns; i++)
            {
                for (int j = 0; j <= rows; j++)
                {
                    float s = i / (float)columns;
                    float t = j / (float)rows;
                    float px = Mathf.Lerp(HeadLeft, HeadRight, s);
                    float py = Mathf.Lerp(HeadBottom, HeadTop, t);
                    float ax = (s - 0.5f) * 2f;
                    float ay = (t - 0.5f) * 2f;
                    float dome = Mathf.Sqrt(Mathf.Max(0f, 1f - 0.8f * ax * ax - 0.8f * ay * ay));
                    var normal = new Vector3(ax * 0.9f, ay * 0.7f, 0.35f + dome).normalized;
                    Vector3 offset = Flat(px, py) + Vector3.forward * ((0.03f + depth * dome) * scale);
                    grid[i, j] = Vertex(offset, normal, Uv(px, py, false), 0.5f, Vector3.zero);
                }
            }

            for (int i = 0; i < columns; i++)
            {
                for (int j = 0; j < rows; j++)
                {
                    Quad(grid[i, j], grid[i + 1, j], grid[i + 1, j + 1], grid[i, j + 1]);
                }
            }
        }

        /// <summary>
        /// Bras : une bande qui tourne autour de l'épaule. Construite levée (comme dans l'image
        /// « bras levés », d'où vient son dessin) ; le shader la rabat le long du corps au repos.
        /// </summary>
        /// <param name="side">-1 : bras de gauche dans l'image ; +1 : bras de droite.</param>
        void Arm(float side)
        {
            const int segments = 3;
            float shoulderX = side < 0f ? ArmShoulderX : CellWidth - ArmShoulderX;
            float stripX = side < 0f ? ArmStripX : CellWidth - ArmStripX;
            Vector3 pivot = Flat(shoulderX, ArmShoulderY) + Vector3.forward * (0.02f * scale);
            var left = new int[segments + 1];
            var right = new int[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float py = Mathf.Lerp(ArmShoulderY, ArmTop, t);
                Vector3 centre = pivot + Vector3.up * ((ArmShoulderY - py) * Pixel * scale);
                Vector3 half = Vector3.right * (ArmHalfWidth * Pixel * scale);
                left[i] = Vertex(centre - half, Vector3.forward, Uv(stripX - ArmHalfWidth, py, true), 1f, pivot);
                right[i] = Vertex(centre + half, Vector3.forward, Uv(stripX + ArmHalfWidth, py, true), 1f, pivot);
            }

            for (int i = 0; i < segments; i++)
            {
                Quad(left[i], right[i], right[i + 1], left[i + 1]);
            }
        }

        /// <summary>Crée l'objet qui porte le maillage. Renvoie null s'il est vide.</summary>
        public Transform Build(Transform parent, string name, Material material)
        {
            if (feet.Count == 0 || material == null)
            {
                return null;
            }

            var mesh = new Mesh { name = name };
            if (feet.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(feet);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, offsets);
            mesh.SetUVs(2, tempers);
            mesh.SetUVs(3, pivots);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            Bounds bounds = mesh.bounds;
            bounds.Expand(3f);
            mesh.bounds = bounds;

            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return holder.transform;
        }
    }
}
