using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Raquette en formes simples. Axes locaux : Z du manche vers la tête, Y normale du tamis.
    /// L'origine est au bout du manche, là où la main le tient.
    /// </summary>
    public static class RacketModel
    {
        /// <summary>Distance du bout du manche au centre du tamis, en mètres.</summary>
        public const float HeadDistance = 0.47f;

        /// <summary>Part de la couleur du cordage renvoyée sous la lumière, et part émise.</summary>
        public const float StringBody = 0.65f;
        public const float StringGlow = 0.45f;

        public static Color StringColor => Palette.Cordage * StringBody;

        /// <summary>Construit une raquette aux couleurs du joueur. « strings » reçoit le cordage.</summary>
        public static Transform Build(out Renderer strings)
        {
            return Build(Palette.Framboise, out strings);
        }

        /// <summary>
        /// Construit la raquette et renvoie sa racine. Le cœur et le cadre prennent la couleur du
        /// camp ; « strings » reçoit le cordage, la partie la plus visible, avec un matériau à lui.
        /// </summary>
        public static Transform Build(Color teamColor, out Renderer strings)
        {
            var root = new GameObject("Raquette").transform;
            const float HalfWidth = 0.128f;
            const float HalfLength = 0.165f;

            // Manche : un grip sombre, son bouchon et sa bague.
            CourtBuilder.Primitive(PrimitiveType.Cylinder, root, "Grip", new Vector3(0f, 0f, 0.09f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(0.034f, 0.09f, 0.03f), Palette.Encre);
            CourtBuilder.Primitive(PrimitiveType.Cylinder, root, "Bouchon", new Vector3(0f, 0f, -0.004f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(0.04f, 0.006f, 0.036f), teamColor);
            CourtBuilder.Primitive(PrimitiveType.Cylinder, root, "Bague", new Vector3(0f, 0f, 0.185f),
                Quaternion.Euler(90f, 0f, 0f), new Vector3(0.036f, 0.008f, 0.032f), Palette.Mat(Palette.Blanc));

            // Cœur : deux branches du manche au cadre.
            Material frame = Palette.Gloss(teamColor, 0.55f);
            foreach (float side in new[] { -1f, 1f })
            {
                var branch = new[]
                {
                    new Vector3(side * 0.008f, 0f, 0.18f), new Vector3(side * 0.022f, 0f, 0.24f),
                    new Vector3(side * 0.058f, 0f, 0.305f), new Vector3(side * 0.09f, 0f, 0.35f),
                };
                ShapeMesh.Spawn(root, "Branche", ShapeMesh.Tube("branche " + side, branch, false, 0.0095f), frame, Vector3.zero);
            }

            // Cadre : un tube en ovale.
            var oval = new Vector3[44];
            for (int i = 0; i < oval.Length; i++)
            {
                float angle = 2f * Mathf.PI * i / oval.Length;
                oval[i] = new Vector3(HalfWidth * Mathf.Cos(angle), 0f, HeadDistance + HalfLength * Mathf.Sin(angle));
            }

            ShapeMesh.Spawn(root, "Cadre", ShapeMesh.Tube("cadre", oval, true, 0.0105f), frame, Vector3.zero);

            // Cordage : de vraies cordes, montantes et travers, dans un seul maillage. Un peu
            // lumineux : le tamis reste lisible même vu par sa face à l'ombre.
            Transform cordage = ShapeMesh.Spawn(root, "Cordage", StringMesh(HalfWidth - 0.006f, HalfLength - 0.006f),
                Palette.NewLumineux(Palette.Cordage * StringBody, Palette.Cordage * StringGlow), new Vector3(0f, 0f, HeadDistance));
            strings = cordage.GetComponent<Renderer>();
            strings.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return root;
        }

        static Mesh stringMesh;

        /// <summary>Les cordes : fines barres coupées au bord de l'ovale.</summary>
        static Mesh StringMesh(float halfWidth, float halfLength)
        {
            if (stringMesh != null)
            {
                return stringMesh;
            }

            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            const float Thick = 0.0013f;

            void Bar(Vector3 from, Vector3 to, Vector3 across)
            {
                int start = vertices.Count;
                foreach (float lift in new[] { Thick, -Thick })
                {
                    vertices.Add(from - across + Vector3.up * lift);
                    vertices.Add(from + across + Vector3.up * lift);
                    vertices.Add(to - across + Vector3.up * lift);
                    vertices.Add(to + across + Vector3.up * lift);
                }

                // Une face vers le haut, une vers le bas.
                triangles.AddRange(new[] { start, start + 2, start + 1, start + 1, start + 2, start + 3 });
                triangles.AddRange(new[] { start + 4, start + 5, start + 6, start + 5, start + 7, start + 6 });
            }

            for (int i = -7; i <= 7; i++)
            {
                float x = halfWidth * i / 8f;
                float reach = halfLength * Mathf.Sqrt(1f - (x / halfWidth) * (x / halfWidth));
                Bar(new Vector3(x, 0f, -reach), new Vector3(x, 0f, reach), Vector3.right * Thick);
            }

            for (int i = -9; i <= 9; i++)
            {
                float z = halfLength * i / 10f;
                float reach = halfWidth * Mathf.Sqrt(1f - (z / halfLength) * (z / halfLength));
                Bar(new Vector3(-reach, 0f, z), new Vector3(reach, 0f, z), Vector3.forward * Thick);
            }

            stringMesh = new Mesh { name = "Cordage" };
            stringMesh.SetVertices(vertices);
            stringMesh.SetTriangles(triangles, 0);
            stringMesh.RecalculateNormals();
            stringMesh.RecalculateBounds();
            return stringMesh;
        }
    }
}
