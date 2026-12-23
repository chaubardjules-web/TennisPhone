using System;
using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Un personnage modelé : maillage, poids des os, articulations et image de couleurs, lus
    /// dans Resources/Models. Ces fichiers sont fabriqués par les scripts de Design/modele/trellis
    /// (assemble, visage, texture, exporte) à partir de la planche du personnage et de ses formes en volume.
    /// </summary>
    public sealed class CharacterMesh
    {
        /// <summary>Ordre des os dans le fichier.</summary>
        public const int Pelvis = 0, Chest = 1, Head = 2, ThighLeft = 3, ShinLeft = 5, FootLeft = 7, ArmLeft = 9, ForearmLeft = 11, BoneCount = 13;

        [Serializable]
        sealed class JointData
        {
            public string name;
            public float x, y, z;
        }

        [Serializable]
        sealed class Skeleton
        {
            public float height;
            public int vertexCount;
            public int indexCount;
            public JointData[] joints;
        }

        static readonly Dictionary<string, CharacterMesh> Cache = new Dictionary<string, CharacterMesh>();

        readonly Dictionary<string, Vector3> joints = new Dictionary<string, Vector3>();

        public Mesh Mesh { get; private set; }
        public Material Material { get; private set; }

        /// <summary>Vrai quand les poses de repos des os ont été posées sur le maillage.</summary>
        public bool Bound;

        /// <summary>Articulation au repos, en mètres, origine entre les pieds. « L » : gauche du personnage.</summary>
        public Vector3 Joint(string name) => joints[name];

        /// <summary>Moyenne des deux côtés d'une articulation, côté droit pris comme référence.</summary>
        public Vector3 Side(string name, int side) => joints[name + (side < 0 ? "L" : "R")];

        /// <summary>Charge un personnage modelé, ou renvoie null s'il n'existe pas.</summary>
        public static CharacterMesh Load(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (Cache.TryGetValue(name, out CharacterMesh cached))
            {
                return cached;
            }

            CharacterMesh result = null;
            var data = Resources.Load<TextAsset>("Models/" + name + "_maillage");
            var skeleton = Resources.Load<TextAsset>("Models/" + name + "_squelette");
            var colours = Resources.Load<TextAsset>("Models/" + name + "_couleurs");
            Shader shader = Shader.Find("TennisPhone/Character");
            if (data != null && skeleton != null && colours != null && shader != null)
            {
                try
                {
                    result = new CharacterMesh(name, data.bytes, skeleton.text, colours.bytes, shader);
                }
                catch (Exception error)
                {
                    Debug.LogError("[TennisPhone] Personnage « " + name + " » illisible : " + error.Message);
                }
            }

            Cache[name] = result;
            return result;
        }

        CharacterMesh(string name, byte[] bytes, string skeletonJson, byte[] image, Shader shader)
        {
            Skeleton skeleton = JsonUtility.FromJson<Skeleton>(skeletonJson);
            foreach (JointData joint in skeleton.joints)
            {
                joints[joint.name] = new Vector3(joint.x, joint.y, joint.z);
            }

            if (bytes[0] != 'D' || bytes[1] != 'O' || bytes[2] != 'P' || bytes[3] != 'M')
            {
                throw new InvalidOperationException("en-tête inattendu");
            }

            int count = BitConverter.ToInt32(bytes, 4);
            int indices = BitConverter.ToInt32(bytes, 8);
            int offset = 12;
            float[] positions = Floats(bytes, ref offset, count * 3);
            float[] normals = Floats(bytes, ref offset, count * 3);
            float[] uvs = Floats(bytes, ref offset, count * 2);
            int boneOffset = offset;
            offset += count * 4;
            float[] weights = Floats(bytes, ref offset, count * 4);
            var triangles = new int[indices];
            Buffer.BlockCopy(bytes, offset, triangles, 0, indices * 4);
            offset += indices * 4;

            // Couleur par sommet, si le fichier en porte : rouge = tissu qui peut prendre la couleur de l'équipe
            // (0 sur le visage et les chaussures).
            Color32[] colours = null;
            if (bytes.Length >= offset + count * 4)
            {
                colours = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    int at = offset + i * 4;
                    colours[i] = new Color32(bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
                }
            }

            var vertices = new Vector3[count];
            var normal = new Vector3[count];
            var uv = new Vector2[count];
            var boneWeights = new BoneWeight[count];
            for (int i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
                normal[i] = new Vector3(normals[i * 3], normals[i * 3 + 1], normals[i * 3 + 2]);
                uv[i] = new Vector2(uvs[i * 2], uvs[i * 2 + 1]);
                boneWeights[i] = new BoneWeight
                {
                    boneIndex0 = bytes[boneOffset + i * 4], weight0 = weights[i * 4],
                    boneIndex1 = bytes[boneOffset + i * 4 + 1], weight1 = weights[i * 4 + 1],
                    boneIndex2 = bytes[boneOffset + i * 4 + 2], weight2 = weights[i * 4 + 2],
                    boneIndex3 = bytes[boneOffset + i * 4 + 3], weight3 = weights[i * 4 + 3],
                };
            }

            Mesh = new Mesh { name = "Personnage " + name };
            if (count > 65000)
            {
                Mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            Mesh.vertices = vertices;
            Mesh.normals = normal;
            Mesh.uv = uv;
            Mesh.boneWeights = boneWeights;
            if (colours != null)
            {
                Mesh.colors32 = colours;
            }

            Mesh.triangles = triangles;
            Mesh.RecalculateBounds();

            this.name = name;
            this.shader = shader;
            Material = NewMaterial(name, image);
            looks[string.Empty] = Material;
        }

        readonly string name;
        readonly Shader shader;
        readonly Dictionary<string, Material> looks = new Dictionary<string, Material>();

        Material NewMaterial(string label, byte[] image)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, true) { name = "Couleurs " + label };
            texture.LoadImage(image);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 4;
            return new Material(shader) { name = "Personnage " + label, mainTexture = texture };
        }

        /// <summary>
        /// Matière d'une variante de couleurs (image « nom_couleurs_variante » de Resources/Models).
        /// Si la variante manque, la matière de base.
        /// </summary>
        public Material MaterialFor(string look)
        {
            look = look ?? string.Empty;
            if (!looks.TryGetValue(look, out Material material))
            {
                var colours = Resources.Load<TextAsset>("Models/" + name + "_couleurs_" + look);
                material = colours != null ? NewMaterial(name + " " + look, colours.bytes) : Material;
                looks[look] = material;
            }

            return material;
        }

        static float[] Floats(byte[] bytes, ref int offset, int count)
        {
            var values = new float[count];
            Buffer.BlockCopy(bytes, offset, values, 0, count * 4);
            offset += count * 4;
            return values;
        }
    }
}
