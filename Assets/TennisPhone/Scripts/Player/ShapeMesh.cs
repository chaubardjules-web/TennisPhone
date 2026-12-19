using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>Une coupe d'une forme allongée : une ellipse posée à une hauteur.</summary>
    public struct Ring
    {
        public float Y;
        public float Rx;
        public float Rz;
        public float Cz;
        public float Cx;

        public Ring(float y, float rx, float rz, float cz = 0f, float cx = 0f)
        {
            Y = y;
            Rx = rx;
            Rz = rz;
            Cz = cz;
            Cx = cx;
        }
    }

    /// <summary>
    /// Maillages lisses fabriqués par le code : une peau tendue sur une suite de coupes (torse,
    /// tête, membres, chaussures, cheveux). Chaque forme n'est construite qu'une fois.
    /// </summary>
    public static class ShapeMesh
    {
        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            Cache.Clear();
        }

        /// <summary>Peau tendue sur des coupes, de bas en haut le long de y. Les bouts sont fermés en pointe.</summary>
        /// <summary>
        /// Insère des anneaux intermédiaires le long d'une courbe lisse qui passe par les anneaux
        /// donnés (Catmull-Rom).
        /// </summary>
        public static Ring[] Smooth(Ring[] rings, int steps)
        {
            if (rings.Length < 3 || steps < 2)
            {
                return rings;
            }

            var result = new List<Ring>();
            for (int i = 0; i < rings.Length - 1; i++)
            {
                Ring p0 = rings[Mathf.Max(i - 1, 0)];
                Ring p1 = rings[i];
                Ring p2 = rings[i + 1];
                Ring p3 = rings[Mathf.Min(i + 2, rings.Length - 1)];
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps;
                    result.Add(new Ring(
                        Mathf.Lerp(p1.Y, p2.Y, t),
                        Mathf.Max(0.001f, Spline(p0.Rx, p1.Rx, p2.Rx, p3.Rx, t)),
                        Mathf.Max(0.001f, Spline(p0.Rz, p1.Rz, p2.Rz, p3.Rz, t)),
                        Spline(p0.Cz, p1.Cz, p2.Cz, p3.Cz, t),
                        Spline(p0.Cx, p1.Cx, p2.Cx, p3.Cx, t)));
                }
            }

            result.Add(rings[rings.Length - 1]);
            return result.ToArray();
        }

        static float Spline(float a, float b, float c, float d, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t2 + (3f * b - a - 3f * c + d) * t3);
        }

        public static Mesh Loft(string key, Ring[] rings, int segments = 20, bool closeStart = true, bool closeEnd = true)
        {
            if (Cache.TryGetValue(key, out Mesh cached) && cached != null)
            {
                return cached;
            }

            // Profil adouci : pas d'arête visible d'un anneau au suivant.
            rings = Smooth(rings, 3);

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < rings.Length; i++)
            {
                Ring ring = rings[i];
                for (int j = 0; j < segments; j++)
                {
                    float angle = 2f * Mathf.PI * j / segments;
                    vertices.Add(new Vector3(ring.Cx + ring.Rx * Mathf.Cos(angle), ring.Y, ring.Cz + ring.Rz * Mathf.Sin(angle)));
                }
            }

            for (int i = 0; i < rings.Length - 1; i++)
            {
                for (int j = 0; j < segments; j++)
                {
                    int a = i * segments + j;
                    int b = i * segments + (j + 1) % segments;
                    int c = a + segments;
                    int d = b + segments;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }

            if (closeStart)
            {
                Ring first = rings[0];
                int pole = vertices.Count;
                vertices.Add(new Vector3(first.Cx, first.Y, first.Cz));
                for (int j = 0; j < segments; j++)
                {
                    triangles.Add(pole); triangles.Add(j); triangles.Add((j + 1) % segments);
                }
            }

            if (closeEnd)
            {
                Ring last = rings[rings.Length - 1];
                int start = (rings.Length - 1) * segments;
                int pole = vertices.Count;
                vertices.Add(new Vector3(last.Cx, last.Y, last.Cz));
                for (int j = 0; j < segments; j++)
                {
                    triangles.Add(pole); triangles.Add(start + (j + 1) % segments); triangles.Add(start + j);
                }
            }

            // Les faces doivent regarder vers l'extérieur : on le vérifie sur la première, et on
            // retourne tout le maillage sinon.
            Vector3 v0 = vertices[triangles[0]];
            Vector3 normal = Vector3.Cross(vertices[triangles[1]] - v0, vertices[triangles[2]] - v0);
            var outward = new Vector3(v0.x - rings[0].Cx, 0f, v0.z - rings[0].Cz);
            if (Vector3.Dot(normal, outward) < 0f)
            {
                for (int t = 0; t < triangles.Count; t += 3)
                {
                    int swap = triangles[t + 1];
                    triangles[t + 1] = triangles[t + 2];
                    triangles[t + 2] = swap;
                }
            }

            var mesh = new Mesh { name = key };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>
        /// Membre : un fuseau le long de +y, de 0 à « length », arrondi aux deux bouts.
        /// « bulge » décale le milieu vers l'arrière (mollet).
        /// </summary>
        public static Mesh Limb(string key, float length, float startRadius, float middleRadius, float endRadius,
            float middleAt = 0.4f, float bulge = 0f)
        {
            if (Cache.TryGetValue(key, out Mesh cached) && cached != null)
            {
                return cached;
            }

            var rings = new List<Ring>();
            const int Cap = 5;
            for (int k = 1; k <= Cap; k++)
            {
                float angle = 0.5f * Mathf.PI * k / Cap;
                float radius = startRadius * Mathf.Sin(angle);
                rings.Add(new Ring(startRadius * (1f - Mathf.Cos(angle)) - startRadius * 0.6f, radius, radius));
            }

            const int Body = 8;
            for (int k = 1; k < Body; k++)
            {
                float t = (float)k / Body;
                float radius = t < middleAt
                    ? Mathf.Lerp(startRadius, middleRadius, Mathf.SmoothStep(0f, 1f, t / middleAt))
                    : Mathf.Lerp(middleRadius, endRadius, Mathf.SmoothStep(0f, 1f, (t - middleAt) / (1f - middleAt)));
                float back = -bulge * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / (2f * middleAt)));
                rings.Add(new Ring(t * length, radius, radius, back));
            }

            for (int k = Cap; k >= 1; k--)
            {
                float angle = 0.5f * Mathf.PI * k / Cap;
                float radius = endRadius * Mathf.Sin(angle);
                rings.Add(new Ring(length - endRadius * (1f - Mathf.Cos(angle)) + endRadius * 0.6f, radius, radius));
            }

            return Loft(key, rings.ToArray(), 20);
        }

        /// <summary>Tube de section ronde qui suit un chemin, fermé en boucle ou non.</summary>
        public static Mesh Tube(string key, Vector3[] path, bool closed, float radius, int sides = 8)
        {
            if (Cache.TryGetValue(key, out Mesh cached) && cached != null)
            {
                return cached;
            }

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            int count = path.Length;
            for (int i = 0; i < count; i++)
            {
                Vector3 previous = path[closed ? (i + count - 1) % count : Mathf.Max(i - 1, 0)];
                Vector3 next = path[closed ? (i + 1) % count : Mathf.Min(i + 1, count - 1)];
                Vector3 tangent = (next - previous).normalized;
                Vector3 side = Vector3.Cross(tangent, Vector3.up);
                side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.right;
                Vector3 up = Vector3.Cross(side, tangent);
                for (int j = 0; j < sides; j++)
                {
                    float angle = 2f * Mathf.PI * j / sides;
                    vertices.Add(path[i] + (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius);
                }
            }

            int spans = closed ? count : count - 1;
            for (int i = 0; i < spans; i++)
            {
                int a0 = i * sides;
                int b0 = ((i + 1) % count) * sides;
                for (int j = 0; j < sides; j++)
                {
                    int k = (j + 1) % sides;
                    triangles.Add(a0 + j); triangles.Add(b0 + j); triangles.Add(a0 + k);
                    triangles.Add(a0 + k); triangles.Add(b0 + j); triangles.Add(b0 + k);
                }
            }

            var mesh = new Mesh { name = key };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();

            // Faces vers l'extérieur : la normale du premier sommet doit s'éloigner de l'axe du tube.
            if (Vector3.Dot(mesh.normals[0], vertices[0] - path[0]) < 0f)
            {
                triangles.Reverse();
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
            }

            mesh.RecalculateBounds();
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>Demi-sphère de rayon 1, ouverte en bas (y = 0), pôle vers +y : une paupière.</summary>
        public static Mesh Dome()
        {
            var rings = new Ring[6];
            for (int k = 0; k < rings.Length; k++)
            {
                float angle = 0.5f * Mathf.PI * k / rings.Length;
                rings[k] = new Ring(Mathf.Sin(angle), Mathf.Cos(angle), Mathf.Cos(angle));
            }

            return Loft("dome", rings, 16, false, true);
        }

        /// <summary>Pose un maillage fabriqué sur un nouvel objet, sans collision.</summary>
        /// <summary>
        /// Copie d'un maillage attachée à deux os : sous « joint » (le long de y) les sommets
        /// suivent le premier os, au-dessus le second, avec un fondu de part et d'autre. Le
        /// maillage est donné dans le repère du premier os ; « secondBind » le ramène dans celui
        /// du second.
        /// </summary>
        public static Mesh TwoBones(string key, Mesh source, float joint, float blend, Matrix4x4 firstBind, Matrix4x4 secondBind)
        {
            if (Cache.TryGetValue(key, out Mesh cached) && cached != null)
            {
                return cached;
            }

            Mesh mesh = Object.Instantiate(source);
            mesh.name = key;
            Vector3[] vertices = mesh.vertices;
            var weights = new BoneWeight[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                float second = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(joint - blend, joint + blend, vertices[i].y));
                weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1f - second, boneIndex1 = 1, weight1 = second };
            }

            mesh.boneWeights = weights;
            mesh.bindposes = new[] { firstBind, secondBind };
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>Pose un maillage à deux os (voir TwoBones) dans la scène.</summary>
        public static SkinnedMeshRenderer SpawnSkinned(Transform parent, string name, Mesh mesh, Material material,
            Transform first, Transform second)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            var renderer = part.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            renderer.bones = new[] { first, second };
            renderer.rootBone = first;
            renderer.quality = SkinQuality.Bone2;
            renderer.updateWhenOffscreen = true;
            return renderer;
        }

        public static Transform Spawn(Transform parent, string name, Mesh mesh, Material material, Vector3 position)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
            return part.transform;
        }
    }
}
