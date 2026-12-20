using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Assemble des silhouettes plates (spectateurs, ampoules, rambardes) dans un seul maillage,
    /// dessiné en une fois. Voir les shaders « TennisPhone/Sprite » et « TennisPhone/Glow ».
    /// </summary>
    public sealed class SpriteMesh
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Vector2> corners = new List<Vector2>();
        readonly List<Color> colors = new List<Color>();
        readonly List<Vector4> tempers = new List<Vector4>();
        readonly List<int> triangles = new List<int>();

        public int Count => vertices.Count / 4;

        /// <summary>Silhouette qui pivote sur son pied pour se présenter à la caméra.</summary>
        /// <param name="foot">Milieu du bas de la silhouette.</param>
        /// <param name="facing">Direction vers laquelle elle regarde au repos.</param>
        /// <param name="uv">Rectangle de l'image : x, y, largeur, hauteur.</param>
        public void AddStanding(Vector3 foot, Vector3 facing, float width, float height, Rect uv, Color color)
        {
            Add(foot, facing, new Vector2(-width * 0.5f, 0f), new Vector2(width * 0.5f, height), uv, color);
        }

        /// <summary>
        /// Spectateur animé par le shader « TennisPhone/Crowd » : comme une silhouette debout, avec
        /// son tempérament. Un maillage ne mélange pas spectateurs et autres silhouettes.
        /// </summary>
        /// <param name="seed">Graine de son rythme, de 0 à 1.</param>
        /// <param name="eager">Seuil d'enthousiasme, de 0 (se lève au moindre bruit) à 1 (reste assis).</param>
        public void AddSpectator(Vector3 foot, Vector3 facing, float width, float height, Rect uv, Color color, float seed, float eager)
        {
            Add(foot, facing, new Vector2(-width * 0.5f, 0f), new Vector2(width * 0.5f, height), uv, color);
            for (int i = 0; i < 4; i++)
            {
                tempers.Add(new Vector4(seed, eager, height, width * 0.5f));
            }
        }

        /// <summary>Disque toujours face à la caméra (halo).</summary>
        public void AddDisc(Vector3 center, float diameter, Color color)
        {
            float r = diameter * 0.5f;
            Add(center, Vector3.forward, new Vector2(-r, -r), new Vector2(r, r), new Rect(0f, 0f, 1f, 1f), color);
        }

        /// <summary>Rectangle fixe dans le monde, entre deux points du bas, sur une hauteur.</summary>
        public void AddWall(Vector3 from, Vector3 to, float height, Rect uv, Color color)
        {
            int first = vertices.Count;
            Vector3 normal = Vector3.Cross(Vector3.up, (to - from).normalized);
            vertices.Add(from);
            vertices.Add(to);
            vertices.Add(to + Vector3.up * height);
            vertices.Add(from + Vector3.up * height);
            uvs.Add(new Vector2(uv.xMin, uv.yMin));
            uvs.Add(new Vector2(uv.xMax, uv.yMin));
            uvs.Add(new Vector2(uv.xMax, uv.yMax));
            uvs.Add(new Vector2(uv.xMin, uv.yMax));
            for (int i = 0; i < 4; i++)
            {
                normals.Add(normal);
                corners.Add(Vector2.zero);
                colors.Add(color);
            }

            Quad(first);
        }

        void Add(Vector3 anchor, Vector3 facing, Vector2 min, Vector2 max, Rect uv, Color color)
        {
            int first = vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                vertices.Add(anchor);
                normals.Add(facing);
                colors.Add(color);
            }

            corners.Add(new Vector2(min.x, min.y));
            corners.Add(new Vector2(max.x, min.y));
            corners.Add(new Vector2(max.x, max.y));
            corners.Add(new Vector2(min.x, max.y));
            uvs.Add(new Vector2(uv.xMin, uv.yMin));
            uvs.Add(new Vector2(uv.xMax, uv.yMin));
            uvs.Add(new Vector2(uv.xMax, uv.yMax));
            uvs.Add(new Vector2(uv.xMin, uv.yMax));
            Quad(first);
        }

        void Quad(int first)
        {
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + 1);
            triangles.Add(first);
            triangles.Add(first + 3);
            triangles.Add(first + 2);
        }

        /// <summary>Crée l'objet qui porte le maillage. Renvoie null s'il est vide.</summary>
        /// <param name="margin">Marge ajoutée à la boîte englobante : les silhouettes dépassent de leur pied.</param>
        public Transform Build(Transform parent, string name, Material material, float margin)
        {
            if (vertices.Count == 0 || material == null)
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
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, corners);
            mesh.SetColors(colors);
            if (tempers.Count == vertices.Count)
            {
                mesh.SetUVs(2, tempers);
            }

            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            Bounds bounds = mesh.bounds;
            bounds.Expand(margin * 2f);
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
