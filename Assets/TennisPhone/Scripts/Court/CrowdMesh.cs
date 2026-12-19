using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Public des tribunes, fusionné : chaque spectateur est fait de formes rondes à peu de
    /// facettes (corps, tête, cheveux, yeux), et tous ceux d'un même groupe partagent un seul
    /// maillage coloré par sommet. Un second maillage porte les bras levés et les bouches ouvertes
    /// du groupe : il n'est montré que quand le public s'exclame.
    /// Des centaines de spectateurs coûtent ainsi quelques dessins par image au lieu de milliers.
    /// Un groupe saute d'un bloc ; les spectateurs y sont répartis au hasard, pour que deux
    /// voisins ne sautent pas ensemble.
    /// </summary>
    public sealed class CrowdMesh
    {
        const int Slices = 10;
        const int Stacks = 6;

        // Petites formes (yeux, mains, bouche) : encore moins de facettes.
        const int SmallSlices = 6;
        const int SmallStacks = 4;

        /// <summary>Un maillage en cours de construction.</summary>
        sealed class Part
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Triangles = new List<int>();
        }

        static Vector3[] sphereVertices;
        static int[] sphereTriangles;
        static Vector3[] smallVertices;
        static int[] smallTriangles;
        static Material material;

        readonly Part body = new Part();
        readonly Part cheer = new Part();
        readonly Part rest = new Part();

        /// <summary>Objet des bras levés du groupe, créé par Build ; null si le groupe est vide.</summary>
        public GameObject Arms { get; private set; }

        /// <summary>Bras au repos, montrés quand les bras levés sont cachés.</summary>
        public GameObject RestArms { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            material = null;
        }

        /// <summary>Matière du public, ou null si son shader manque (le décor retombe alors sur des formes séparées).</summary>
        public static Material Material
        {
            get
            {
                if (material == null)
                {
                    Shader shader = Resources.Load<Shader>("Shaders/VertexColor");
                    if (shader != null)
                    {
                        material = new Material(shader) { name = "Public" };
                    }
                }

                return material;
            }
        }

        /// <summary>Ajoute un spectateur assis : corps, tête, cheveux, yeux ; et, pour l'exclamation, bras levés et bouche ouverte.</summary>
        /// <param name="seat">Position de l'assise.</param>
        /// <param name="facing">Direction dans laquelle il regarde.</param>
        public void AddSpectator(Vector3 seat, Vector3 facing, Color clothes, Color skin, Color hair)
        {
            Quaternion rotation = Quaternion.LookRotation(facing);
            Quaternion none = Quaternion.identity;
            // Silhouette humaine : buste aux épaules marquées, tête à sa taille, cuisses vers l'avant.
            // Peu de formes par spectateur : les tribunes pleines doivent rester légères à dessiner.
            Color trousers = Color.Lerp(clothes, Palette.Encre, 0.6f);
            AddEllipsoid(body, true, seat, rotation, new Vector3(0f, 0.27f, 0f), new Vector3(0.38f, 0.56f, 0.25f), none, clothes);
            AddEllipsoid(body, true, seat, rotation, new Vector3(0f, 0.455f, 0f), new Vector3(0.5f, 0.2f, 0.25f), none, clothes);
            AddEllipsoid(body, true, seat, rotation, new Vector3(0f, 0.725f, 0.01f), new Vector3(0.21f, 0.275f, 0.225f), none, skin);
            AddEllipsoid(body, true, seat, rotation, new Vector3(0f, 0.775f, -0.022f), new Vector3(0.232f, 0.215f, 0.24f), none, hair);
            AddEllipsoid(body, true, seat, rotation, new Vector3(0f, 0.05f, 0.2f), new Vector3(0.38f, 0.15f, 0.44f), none, trousers);

            for (int side = -1; side <= 1; side += 2)
            {
                // Au repos : bras le long du buste, vers les genoux.
                AddEllipsoid(rest, true, seat, rotation, new Vector3(side * 0.235f, 0.3f, 0.07f), new Vector3(0.11f, 0.4f, 0.14f),
                    Quaternion.Euler(-14f, 0f, 0f), clothes);

                // Bras levé en V, la main au bout.
                Quaternion tilt = Quaternion.Euler(0f, 0f, -side * 24f);
                var shoulder = new Vector3(side * 0.21f, 0.44f, 0.02f);
                AddEllipsoid(cheer, true, seat, rotation, shoulder + tilt * new Vector3(0f, 0.25f, 0f),
                    new Vector3(0.1f, 0.52f, 0.1f), tilt, clothes);
                AddEllipsoid(cheer, true, seat, rotation, shoulder + tilt * new Vector3(0f, 0.53f, 0f),
                    new Vector3(0.1f, 0.12f, 0.1f), tilt, skin);
            }
        }

        static void AddEllipsoid(Part part, bool small, Vector3 origin, Quaternion rotation, Vector3 center, Vector3 size,
            Quaternion tilt, Color color)
        {
            EnsureSpheres();
            Vector3[] unitVertices = small ? smallVertices : sphereVertices;
            int[] unitTriangles = small ? smallTriangles : sphereTriangles;

            // Les couleurs de sommet ne sont pas converties par Unity : on le fait ici si besoin.
            Color vertexColor = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            int first = part.Vertices.Count;
            for (int i = 0; i < unitVertices.Length; i++)
            {
                Vector3 unit = unitVertices[i];
                Vector3 local = center + tilt * Vector3.Scale(unit, size);
                var normal = new Vector3(unit.x / size.x, unit.y / size.y, unit.z / size.z);
                part.Vertices.Add(origin + rotation * local);
                part.Normals.Add(rotation * (tilt * normal.normalized));
                part.Colors.Add(vertexColor);
            }

            for (int i = 0; i < unitTriangles.Length; i++)
            {
                part.Triangles.Add(first + unitTriangles[i]);
            }
        }

        /// <summary>
        /// Crée l'objet qui porte le maillage du groupe, et son enfant « Bras levés », caché au repos.
        /// Renvoie null si le groupe est vide.
        /// </summary>
        public Transform Build(Transform parent, string name)
        {
            if (body.Vertices.Count == 0 || Material == null)
            {
                return null;
            }

            Transform holder = BuildPart(body, parent, name);
            Arms = BuildPart(cheer, holder, "Bras levés").gameObject;
            Arms.SetActive(false);
            RestArms = BuildPart(rest, holder, "Bras au repos").gameObject;
            return holder;
        }

        static Transform BuildPart(Part part, Transform parent, string name)
        {
            var mesh = new Mesh { name = name };
            if (part.Vertices.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(part.Vertices);
            mesh.SetNormals(part.Normals);
            mesh.SetColors(part.Colors);
            mesh.SetTriangles(part.Triangles, 0);
            mesh.RecalculateBounds();

            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return holder.transform;
        }

        static void EnsureSpheres()
        {
            if (sphereVertices == null)
            {
                BuildSphere(Slices, Stacks, out sphereVertices, out sphereTriangles);
                BuildSphere(SmallSlices, SmallStacks, out smallVertices, out smallTriangles);
            }
        }

        /// <summary>Sphère de diamètre 1 à peu de facettes, sommets lissés.</summary>
        static void BuildSphere(int slices, int stacks, out Vector3[] vertices, out int[] triangles)
        {
            var points = new List<Vector3>();
            var indices = new List<int>();
            for (int stack = 0; stack <= stacks; stack++)
            {
                float polar = Mathf.PI * stack / stacks;
                for (int slice = 0; slice <= slices; slice++)
                {
                    float around = 2f * Mathf.PI * slice / slices;
                    points.Add(new Vector3(Mathf.Sin(polar) * Mathf.Cos(around), Mathf.Cos(polar),
                        Mathf.Sin(polar) * Mathf.Sin(around)) * 0.5f);
                }
            }

            int ring = slices + 1;
            for (int stack = 0; stack < stacks; stack++)
            {
                for (int slice = 0; slice < slices; slice++)
                {
                    int a = stack * ring + slice;
                    int b = a + ring;
                    indices.Add(a);
                    indices.Add(a + 1);
                    indices.Add(b);
                    indices.Add(a + 1);
                    indices.Add(b + 1);
                    indices.Add(b);
                }
            }

            vertices = points.ToArray();
            triangles = indices.ToArray();
        }
    }
}
