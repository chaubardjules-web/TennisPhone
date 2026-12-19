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

        /// <summary>Objet des bras levés du groupe, créé par Build ; null si le groupe est vide.</summary>
        public GameObject Arms { get; private set; }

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
            AddEllipsoid(body, false, seat, rotation, new Vector3(0f, 0.25f, 0f), new Vector3(0.36f, 0.5f, 0.3f), none, clothes);
            AddEllipsoid(body, false, seat, rotation, new Vector3(0f, 0.62f, 0.02f), new Vector3(0.34f, 0.32f, 0.34f), none, skin);
            AddEllipsoid(body, false, seat, rotation, new Vector3(0f, 0.66f, -0.02f), new Vector3(0.36f, 0.3f, 0.34f), none, hair);

            Color eye = Palette.Encre;
            for (int side = -1; side <= 1; side += 2)
            {
                AddEllipsoid(body, true, seat, rotation, new Vector3(side * 0.07f, 0.605f, 0.175f),
                    new Vector3(0.05f, 0.075f, 0.04f), none, eye);

                // Bras levé en V, la main au bout.
                Quaternion tilt = Quaternion.Euler(0f, 0f, -side * 24f);
                var shoulder = new Vector3(side * 0.17f, 0.4f, 0.02f);
                AddEllipsoid(cheer, true, seat, rotation, shoulder + tilt * new Vector3(0f, 0.22f, 0f),
                    new Vector3(0.1f, 0.46f, 0.1f), tilt, clothes);
                AddEllipsoid(cheer, true, seat, rotation, shoulder + tilt * new Vector3(0f, 0.47f, 0f),
                    new Vector3(0.11f, 0.12f, 0.11f), tilt, skin);
            }

            AddEllipsoid(cheer, true, seat, rotation, new Vector3(0f, 0.535f, 0.165f), new Vector3(0.1f, 0.075f, 0.04f), none, eye);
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
