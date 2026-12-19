using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Public des tribunes, fusionné : chaque spectateur est fait de trois formes rondes à peu de
    /// facettes, et tous ceux d'un même groupe partagent un seul maillage coloré par sommet.
    /// Des centaines de spectateurs coûtent ainsi quelques dessins par image au lieu de milliers.
    /// Un groupe saute d'un bloc ; les spectateurs y sont répartis au hasard, pour que deux
    /// voisins ne sautent pas ensemble.
    /// </summary>
    public sealed class CrowdMesh
    {
        const int Slices = 10;
        const int Stacks = 6;

        static Vector3[] sphereVertices;
        static int[] sphereTriangles;
        static Material material;

        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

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

        /// <summary>Ajoute un spectateur assis : corps, tête, cheveux.</summary>
        /// <param name="seat">Position de l'assise.</param>
        /// <param name="facing">Direction dans laquelle il regarde.</param>
        public void AddSpectator(Vector3 seat, Vector3 facing, Color clothes, Color skin, Color hair)
        {
            Quaternion rotation = Quaternion.LookRotation(facing);
            AddEllipsoid(seat, rotation, new Vector3(0f, 0.25f, 0f), new Vector3(0.36f, 0.5f, 0.3f), clothes);
            AddEllipsoid(seat, rotation, new Vector3(0f, 0.62f, 0.02f), new Vector3(0.34f, 0.32f, 0.34f), skin);
            AddEllipsoid(seat, rotation, new Vector3(0f, 0.66f, -0.02f), new Vector3(0.36f, 0.3f, 0.34f), hair);
        }

        void AddEllipsoid(Vector3 origin, Quaternion rotation, Vector3 center, Vector3 size, Color color)
        {
            EnsureSphere();

            // Les couleurs de sommet ne sont pas converties par Unity : on le fait ici si besoin.
            Color vertexColor = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            int first = vertices.Count;
            for (int i = 0; i < sphereVertices.Length; i++)
            {
                Vector3 unit = sphereVertices[i];
                Vector3 local = center + Vector3.Scale(unit, size);
                var normal = new Vector3(unit.x / size.x, unit.y / size.y, unit.z / size.z);
                vertices.Add(origin + rotation * local);
                normals.Add(rotation * normal.normalized);
                colors.Add(vertexColor);
            }

            for (int i = 0; i < sphereTriangles.Length; i++)
            {
                triangles.Add(first + sphereTriangles[i]);
            }
        }

        /// <summary>Crée l'objet qui porte le maillage du groupe. Renvoie null si le groupe est vide.</summary>
        public Transform Build(Transform parent, string name)
        {
            if (vertices.Count == 0 || Material == null)
            {
                return null;
            }

            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return holder.transform;
        }

        /// <summary>Sphère de diamètre 1 à peu de facettes, sommets lissés.</summary>
        static void EnsureSphere()
        {
            if (sphereVertices != null)
            {
                return;
            }

            var points = new List<Vector3>();
            var indices = new List<int>();
            for (int stack = 0; stack <= Stacks; stack++)
            {
                float polar = Mathf.PI * stack / Stacks;
                for (int slice = 0; slice <= Slices; slice++)
                {
                    float around = 2f * Mathf.PI * slice / Slices;
                    points.Add(new Vector3(Mathf.Sin(polar) * Mathf.Cos(around), Mathf.Cos(polar),
                        Mathf.Sin(polar) * Mathf.Sin(around)) * 0.5f);
                }
            }

            int ring = Slices + 1;
            for (int stack = 0; stack < Stacks; stack++)
            {
                for (int slice = 0; slice < Slices; slice++)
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

            sphereVertices = points.ToArray();
            sphereTriangles = indices.ToArray();
        }
    }
}
