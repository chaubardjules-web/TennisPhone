using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TennisPhone
{
    /// <summary>Ce que le visage exprime.</summary>
    public enum Mood { Neutral, Focus, Effort, Joy, Sad, Surprise }

    /// <summary>
    /// Tête d'un personnage : crâne, oreilles, nez, yeux qui clignent et suivent la balle,
    /// sourcils et bouche qui changent avec l'humeur, cheveux, barbe et coiffe.
    /// Repère : origine sous le menton, +y vers le haut du crâne, +z vers l'avant du visage.
    /// </summary>
    public sealed class FaceModel
    {
        /// <summary>Hauteur de la tête, du menton au sommet du crâne.</summary>
        public const float Height = 0.27f;

        const float EyeX = 0.0315f;
        const float EyeY = 0.148f;
        const float EyeRadius = 0.0136f;
        const float BrowY = 0.177f;
        const float MouthY = 0.071f;
        const float BlinkDuration = 0.14f;
        const int MouthColumns = 12;

        static Ring[] dense;

        /// <summary>Le profil du crâne tel qu'il est dessiné (adouci).</summary>
        static Ring[] Dense => dense ?? (dense = ShapeMesh.Smooth(Skull, 3));

        static readonly Ring[] Skull =
        {
            new Ring(0.001f, 0.018f, 0.018f, 0.024f),
            new Ring(0.008f, 0.040f, 0.040f, 0.022f),
            new Ring(0.022f, 0.054f, 0.058f, 0.018f),
            new Ring(0.045f, 0.067f, 0.076f, 0.012f),
            new Ring(0.085f, 0.076f, 0.090f, 0.006f),
            new Ring(0.135f, 0.083f, 0.097f, 0.002f),
            new Ring(0.185f, 0.085f, 0.099f, -0.002f),
            new Ring(0.230f, 0.074f, 0.089f, -0.006f),
            new Ring(0.258f, 0.045f, 0.056f, -0.008f),
            new Ring(0.268f, 0.018f, 0.022f, -0.008f),
        };

        struct Look
        {
            public float BrowLift, BrowInner, Lid, LowerLid, Smile, Open, Width;

            public Look(float browLift, float browInner, float lid, float lowerLid, float smile, float open, float width)
            {
                BrowLift = browLift; BrowInner = browInner; Lid = lid; LowerLid = lowerLid;
                Smile = smile; Open = open; Width = width;
            }

            public static Look Lerp(Look a, Look b, float t)
            {
                return new Look(Mathf.Lerp(a.BrowLift, b.BrowLift, t), Mathf.Lerp(a.BrowInner, b.BrowInner, t),
                    Mathf.Lerp(a.Lid, b.Lid, t), Mathf.Lerp(a.LowerLid, b.LowerLid, t), Mathf.Lerp(a.Smile, b.Smile, t),
                    Mathf.Lerp(a.Open, b.Open, t), Mathf.Lerp(a.Width, b.Width, t));
            }
        }

        static readonly Look[] Looks =
        {
            new Look(0f, 0f, -26f, 220f, 0.2f, 0f, 1f),               // Neutral
            new Look(-0.003f, -0.004f, -18f, 214f, -0.05f, 0f, 0.92f), // Focus
            new Look(-0.003f, -0.005f, -4f, 204f, -0.15f, 0.6f, 0.85f), // Effort
            new Look(0.004f, 0.001f, -16f, 200f, 1f, 0.75f, 1.3f),     // Joy
            new Look(0.001f, 0.006f, -12f, 218f, -0.9f, 0.05f, 0.9f),  // Sad
            new Look(0.008f, 0.002f, -40f, 222f, 0f, 0.9f, 0.65f),     // Surprise
        };

        readonly Transform[] eyes = new Transform[2];
        readonly Transform[] lids = new Transform[2];
        readonly Transform[] lowerLids = new Transform[2];
        readonly Transform[] brows = new Transform[2];
        readonly Mesh mouth;
        readonly List<Vector3> mouthVertices = new List<Vector3>();
        readonly Color lipColor;

        Look current = Looks[0];
        Mood mood = Mood.Neutral;
        float blinkIn = 2f;
        float blinkAge = 1f;
        float mouthDrawn = -1f;

        /// <summary>Pivot de la queue de cheval, à balancer avec le mouvement ; nul sans queue de cheval.</summary>
        public Transform HairSway { get; private set; }

        public Mood Mood
        {
            get => mood;
            set => mood = value;
        }

        public FaceModel(Transform head, Skin skin)
        {
            Material tone = Palette.Gloss(skin.Tone, 0.32f);
            ShapeMesh.Spawn(head, "Crâne", ShapeMesh.Loft("crane", Skull, 32), tone, Vector3.zero);

            foreach (float side in new[] { -1f, 1f })
            {
                Sphere(head, "Oreille", new Vector3(side * 0.084f, 0.135f, -0.004f), new Vector3(0.016f, 0.04f, 0.026f), tone);
            }

            // Nez : une arête et un bout.
            Transform bridge = Sphere(head, "Arête du nez", new Vector3(0f, 0.127f, FrontZ(0f, 0.127f) - 0.006f),
                new Vector3(0.0165f, 0.05f, 0.024f), tone);
            bridge.localRotation = Quaternion.Euler(-13f, 0f, 0f);
            Sphere(head, "Bout du nez", new Vector3(0f, 0.107f, FrontZ(0f, 0.107f) + 0.0035f), new Vector3(0.021f, 0.017f, 0.022f), tone);
            foreach (float side in new[] { -1f, 1f })
            {
                Sphere(head, "Aile du nez", new Vector3(side * 0.0095f, 0.1045f, FrontZ(0.0095f, 0.1045f) - 0.002f),
                    new Vector3(0.0105f, 0.009f, 0.012f), tone);
            }

            Material white = Palette.Gloss(Palette.Hex(0xF4F1EA), 0.7f);
            Material iris = Palette.Gloss(skin.Eyes, 0.6f);
            Material pupil = Palette.Gloss(Palette.Hex(0x0E0B0A), 0.8f);
            Material glint = Palette.Lumineux(Color.white, Color.white * 0.8f);
            Material browMaterial = Palette.Mat(Color.Lerp(skin.Hair, Color.black, 0.3f));
            Mesh dome = ShapeMesh.Dome();
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                var center = new Vector3(side * EyeX, EyeY, FrontZ(EyeX, EyeY) - 0.0078f);
                var eye = new GameObject("Œil").transform;
                eye.SetParent(head, false);
                eye.localPosition = center;
                Sphere(eye, "Globe", Vector3.zero, Vector3.one * (EyeRadius * 2f), white);
                Sphere(eye, "Iris", new Vector3(0f, 0f, EyeRadius * 0.86f), new Vector3(0.0148f, 0.0148f, 0.0045f), iris);
                Sphere(eye, "Pupille", new Vector3(0f, 0f, EyeRadius * 0.98f), new Vector3(0.0062f, 0.0062f, 0.003f), pupil);
                Sphere(eye, "Reflet", new Vector3(0.0028f, 0.0032f, EyeRadius * 1.04f), Vector3.one * 0.0027f, glint);
                eyes[i] = eye;

                lids[i] = ShapeMesh.Spawn(head, "Paupière", dome, tone, center);
                lids[i].localScale = Vector3.one * (EyeRadius * 1.07f);
                lowerLids[i] = ShapeMesh.Spawn(head, "Paupière du bas", dome, tone, center);
                lowerLids[i].localScale = Vector3.one * (EyeRadius * 1.06f);

                brows[i] = CourtBuilder.Primitive(PrimitiveType.Capsule, head, "Sourcil", Vector3.zero, Quaternion.identity,
                    Vector3.one, browMaterial);
                brows[i].GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            // Bouche : un petit maillage redessiné quand l'expression change.
            lipColor = Color.Lerp(skin.Tone, Palette.Hex(0xB8474A), skin.Feminine ? 0.6f : 0.38f);
            mouth = new Mesh { name = "Bouche" };
            mouth.MarkDynamic();
            var mouthObject = new GameObject("Bouche");
            mouthObject.transform.SetParent(head, false);
            mouthObject.AddComponent<MeshFilter>().sharedMesh = mouth;
            var mouthRenderer = mouthObject.AddComponent<MeshRenderer>();
            mouthRenderer.sharedMaterial = VertexColorMaterial();
            mouthRenderer.shadowCastingMode = ShadowCastingMode.Off;

            BuildHair(head, skin);
            Apply(1f);
        }

        static Material vertexColor;

        static Material VertexColorMaterial()
        {
            if (vertexColor == null)
            {
                vertexColor = new Material(Shader.Find("TennisPhone/VertexColor")) { name = "Bouche" };
            }

            return vertexColor;
        }

        /// <summary>Profondeur de la surface du visage (z) en un point (x, y) de la tête.</summary>
        public static float FrontZ(float x, float y)
        {
            Ring[] rings = Dense;
            int k = 0;
            while (k < rings.Length - 2 && rings[k + 1].Y < y)
            {
                k++;
            }

            Ring a = rings[k];
            Ring b = rings[k + 1];
            float t = Mathf.Clamp01((y - a.Y) / (b.Y - a.Y));
            float rx = Mathf.Lerp(a.Rx, b.Rx, t);
            float rz = Mathf.Lerp(a.Rz, b.Rz, t);
            float u = Mathf.Clamp(x / rx, -0.98f, 0.98f);
            return Mathf.Lerp(a.Cz, b.Cz, t) + rz * Mathf.Sqrt(1f - u * u);
        }

        static Transform Sphere(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            Transform part = CourtBuilder.Primitive(PrimitiveType.Sphere, parent, name, position, Quaternion.identity, scale, material);
            part.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return part;
        }

        // ---------------------------------------------------------------- Cheveux, barbe, coiffe

        void BuildHair(Transform head, Skin skin)
        {
            Material hair = Palette.Gloss(skin.Hair, 0.38f);
            HairStyle style = skin.HairStyle;

            if (style != HairStyle.Bald)
            {
                float thin = style == HairStyle.Buzz ? 0.005f : 0f;
                var cap = new[]
                {
                    new Ring(0.085f, 0.070f - thin, 0.070f - thin, -0.041f),
                    new Ring(0.120f, 0.089f - thin, 0.092f - thin, -0.028f),
                    new Ring(0.165f, 0.092f - thin, 0.100f - thin, -0.020f),
                    new Ring(0.205f, 0.090f - thin, 0.103f - thin, -0.014f),
                    new Ring(0.240f, 0.080f - thin, 0.096f - thin, -0.014f),
                    new Ring(0.268f - thin, 0.052f, 0.064f, -0.016f),
                    new Ring(0.279f - thin, 0.020f, 0.026f, -0.016f),
                };
                ShapeMesh.Spawn(head, "Cheveux", ShapeMesh.Loft(thin > 0f ? "cheveux ras" : "cheveux", cap, 24), hair, Vector3.zero);
            }

            switch (style)
            {
                case HairStyle.Short when skin.Headgear != Headgear.Cap:
                    Sphere(head, "Mèche", new Vector3(0.012f, 0.238f, 0.05f), new Vector3(0.135f, 0.05f, 0.085f), hair);
                    break;

                case HairStyle.Curly:
                    for (int i = 0; i < 26; i++)
                    {
                        // Boucles réparties sur le dessus et l'arrière du crâne.
                        float up = 1f - (i + 0.5f) / 26f * 1.15f;
                        float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                        float turn = i * 2.39996f;
                        var direction = new Vector3(Mathf.Cos(turn) * ring, up, Mathf.Sin(turn) * ring);
                        if (direction.z > 0.45f && direction.y < 0.62f)
                        {
                            continue;
                        }

                        var position = new Vector3(0f, 0.165f, -0.014f) + Vector3.Scale(direction, new Vector3(0.09f, 0.105f, 0.1f));
                        Sphere(head, "Boucle", position, Vector3.one * (0.068f + 0.012f * Mathf.Sin(i * 1.7f)), hair);
                    }

                    break;

                case HairStyle.Long:
                    ShapeMesh.Spawn(head, "Cheveux longs", ShapeMesh.Loft("cheveux longs", new[]
                    {
                        new Ring(-0.14f, 0.070f, 0.030f, -0.082f),
                        new Ring(-0.05f, 0.088f, 0.042f, -0.076f),
                        new Ring(0.05f, 0.094f, 0.062f, -0.056f),
                        new Ring(0.14f, 0.095f, 0.082f, -0.040f),
                        new Ring(0.21f, 0.090f, 0.092f, -0.026f),
                    }, 20), hair, Vector3.zero);
                    break;

                case HairStyle.Bob:
                    ShapeMesh.Spawn(head, "Carré", ShapeMesh.Loft("carre", new[]
                    {
                        new Ring(0.005f, 0.090f, 0.068f, -0.036f),
                        new Ring(0.05f, 0.097f, 0.086f, -0.026f),
                        new Ring(0.12f, 0.096f, 0.096f, -0.022f),
                        new Ring(0.19f, 0.092f, 0.100f, -0.018f),
                    }, 20), hair, Vector3.zero);
                    Sphere(head, "Frange", new Vector3(-0.01f, 0.226f, 0.058f), new Vector3(0.15f, 0.05f, 0.08f), hair);
                    break;

                case HairStyle.Bun:
                    Sphere(head, "Chignon", new Vector3(0f, 0.245f, -0.092f), Vector3.one * 0.082f, hair);
                    break;

                case HairStyle.Ponytail:
                    var pivot = new GameObject("Queue de cheval").transform;
                    pivot.SetParent(head, false);
                    pivot.localPosition = new Vector3(0f, 0.215f, -0.108f);
                    Transform tail = ShapeMesh.Spawn(pivot, "Mèche", ShapeMesh.Limb("queue de cheval", 0.24f, 0.026f, 0.036f, 0.012f, 0.35f),
                        hair, Vector3.zero);
                    tail.localRotation = Quaternion.Euler(205f, 0f, 0f);
                    Sphere(pivot, "Élastique", Vector3.zero, Vector3.one * 0.05f, Palette.Mat(skin.Gear));
                    HairSway = pivot;
                    break;
            }

            if (skin.Beard)
            {
                Material beard = Palette.Mat(Color.Lerp(skin.Hair, skin.Tone, 0.12f));
                ShapeMesh.Spawn(head, "Barbe", ShapeMesh.Loft("barbe", new[]
                {
                    new Ring(-0.002f, 0.016f, 0.018f, 0.027f),
                    new Ring(0.006f, 0.043f, 0.044f, 0.023f),
                    new Ring(0.022f, 0.0575f, 0.0625f, 0.0185f),
                    new Ring(0.043f, 0.0695f, 0.0795f, 0.013f),
                    new Ring(0.060f, 0.0725f, 0.0855f, 0.010f),
                    new Ring(0.095f, 0.0805f, 0.060f, -0.022f),
                }, 24), beard, Vector3.zero);
                foreach (float side in new[] { -1f, 1f })
                {
                    Transform half = CourtBuilder.Primitive(PrimitiveType.Capsule, head, "Moustache", Vector3.zero,
                        Quaternion.identity, Vector3.one, beard);
                    Place(half, new Vector3(side * 0.003f, 0.087f, FrontZ(0.003f, 0.087f) + 0.002f),
                        new Vector3(side * 0.03f, 0.079f, FrontZ(0.03f, 0.079f) + 0.001f), 0.011f);
                    half.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            Material gear = Palette.Mat(skin.Gear);
            switch (skin.Headgear)
            {
                case Headgear.Headband:
                case Headgear.Bandana:
                    bool wide = skin.Headgear == Headgear.Bandana;
                    ShapeMesh.Spawn(head, "Bandeau", ShapeMesh.Loft(wide ? "bandana" : "bandeau", new[]
                    {
                        new Ring(wide ? 0.186f : 0.192f, 0.0945f, 0.1085f, -0.0095f),
                        new Ring(wide ? 0.236f : 0.218f, wide ? 0.086f : 0.0925f, wide ? 0.101f : 0.1065f, -0.0115f),
                    }, 24, false, false), gear, Vector3.zero);
                    if (wide)
                    {
                        foreach (float side in new[] { -1f, 1f })
                        {
                            Transform tie = ShapeMesh.Spawn(head, "Nœud", ShapeMesh.Limb("noeud", 0.085f, 0.016f, 0.02f, 0.008f), gear,
                                new Vector3(0f, 0.205f, -0.118f));
                            tie.localRotation = Quaternion.Euler(215f, 0f, side * 24f);
                        }
                    }

                    break;

                case Headgear.Visor:
                case Headgear.Cap:
                    if (skin.Headgear == Headgear.Cap)
                    {
                        ShapeMesh.Spawn(head, "Casquette", ShapeMesh.Loft("casquette", new[]
                        {
                            new Ring(0.192f, 0.0955f, 0.1095f, -0.0105f),
                            new Ring(0.234f, 0.093f, 0.108f, -0.013f),
                            new Ring(0.266f, 0.076f, 0.09f, -0.014f),
                            new Ring(0.288f, 0.04f, 0.048f, -0.015f),
                            new Ring(0.296f, 0.012f, 0.014f, -0.015f),
                        }, 24, false, true), gear, Vector3.zero);
                    }
                    else
                    {
                        ShapeMesh.Spawn(head, "Tour de visière", ShapeMesh.Loft("tour de visiere", new[]
                        {
                            new Ring(0.192f, 0.0945f, 0.1085f, -0.0095f),
                            new Ring(0.22f, 0.0925f, 0.1065f, -0.0115f),
                        }, 24, false, false), gear, Vector3.zero);
                    }

                    Transform brim = ShapeMesh.Spawn(head, "Visière", ShapeMesh.Loft("visiere", new[]
                    {
                        new Ring(-0.003f, 0.088f, 0.072f),
                        new Ring(0.003f, 0.088f, 0.072f),
                    }, 24), gear, new Vector3(0f, 0.2f, 0.108f));
                    brim.localRotation = Quaternion.Euler(9f, 0f, 0f);
                    break;
            }
        }

        /// <summary>Place une capsule entre deux points.</summary>
        static void Place(Transform part, Vector3 from, Vector3 to, float thickness)
        {
            Vector3 direction = to - from;
            float length = direction.magnitude;
            part.localPosition = (from + to) * 0.5f;
            part.localRotation = Quaternion.FromToRotation(Vector3.up, direction / Mathf.Max(length, 1e-5f));
            part.localScale = new Vector3(thickness, length * 0.5f + thickness * 0.25f, thickness);
        }

        // ---------------------------------------------------------------- Animation

        /// <summary>Fait vivre le visage : expression, clignement, regard.</summary>
        /// <param name="gaze">Direction du regard par rapport à la tête, en degrés (x : côté, y : hauteur).</param>
        public void Update(float deltaTime, Vector2 gaze)
        {
            current = Look.Lerp(current, Looks[(int)mood], 1f - Mathf.Exp(-13f * deltaTime));

            blinkIn -= deltaTime;
            if (blinkIn <= 0f)
            {
                blinkIn = Random.Range(1.8f, 5f);
                blinkAge = 0f;
            }

            blinkAge += deltaTime;
            float blink = blinkAge < BlinkDuration ? Mathf.Sin(Mathf.PI * blinkAge / BlinkDuration) : 0f;
            Apply(blink);

            Quaternion look = Quaternion.Euler(-Mathf.Clamp(gaze.y, -14f, 14f), Mathf.Clamp(gaze.x, -18f, 18f), 0f);
            eyes[0].localRotation = look;
            eyes[1].localRotation = look;
        }

        void Apply(float blink)
        {
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                lids[i].localRotation = Quaternion.Euler(Mathf.Lerp(current.Lid, 84f, blink), 0f, 0f);
                lowerLids[i].localRotation = Quaternion.Euler(current.LowerLid, 0f, 0f);

                float y = BrowY + current.BrowLift;
                var inner = new Vector3(side * 0.014f, y + current.BrowInner, 0f);
                var outer = new Vector3(side * 0.054f, y - current.BrowInner * 0.4f - 0.002f, 0f);
                inner.z = FrontZ(inner.x, inner.y) + 0.0035f;
                outer.z = FrontZ(outer.x, outer.y) + 0.0035f;
                Place(brows[i], inner, outer, 0.0068f);
            }

            float signature = current.Smile * 13f + current.Open * 7f + current.Width;
            if (Mathf.Abs(signature - mouthDrawn) > 0.002f)
            {
                mouthDrawn = signature;
                DrawMouth();
            }
        }

        /// <summary>Redessine la bouche : deux lèvres, l'intérieur, et les dents quand elle s'ouvre.</summary>
        void DrawMouth()
        {
            float width = 0.0245f * current.Width;
            float lift = current.Smile * 0.011f;
            float gap = current.Open * 0.016f;
            var inside = new Color(0.23f, 0.07f, 0.08f);
            Color teeth = Palette.Hex(0xF6F2E8);

            mouthVertices.Clear();
            var colors = new List<Color>();
            var triangles = new List<int>();

            // Quatre bandes de la commissure gauche à la droite : lèvre du haut, dents, intérieur, lèvre du bas.
            for (int band = 0; band < 4; band++)
            {
                Color color = band == 0 || band == 3 ? lipColor : (band == 1 ? teeth : inside);
                int start = mouthVertices.Count;
                for (int i = 0; i <= MouthColumns; i++)
                {
                    float u = -1f + 2f * i / MouthColumns;
                    float bow = 1f - u * u;
                    float x = u * width;
                    float line = MouthY + lift * (u * u - 0.35f);
                    float top = line + 0.0018f * current.Open * bow;
                    float bottom = line - (0.0006f + gap) * Mathf.Pow(bow, 0.8f);
                    float teethBottom = top - Mathf.Min(top - bottom, 0.0075f) * 0.92f;
                    float high;
                    float low;
                    float forward = 0.0014f;
                    switch (band)
                    {
                        case 0: high = top + 0.0036f * (0.25f + 0.75f * bow); low = top; forward = 0.002f; break;
                        case 1: high = top; low = teethBottom; forward = 0.0012f; break;
                        case 2: high = top; low = bottom; forward = 0.0006f; break;
                        default: high = bottom; low = bottom - 0.0046f * (0.2f + 0.8f * bow); forward = 0.002f; break;
                    }

                    mouthVertices.Add(new Vector3(x, high, FrontZ(x, high) + forward));
                    mouthVertices.Add(new Vector3(x, low, FrontZ(x, low) + forward));
                    colors.Add(color);
                    colors.Add(color);
                }

                for (int i = 0; i < MouthColumns; i++)
                {
                    int a = start + i * 2;
                    triangles.Add(a); triangles.Add(a + 2); triangles.Add(a + 1);
                    triangles.Add(a + 1); triangles.Add(a + 2); triangles.Add(a + 3);
                }
            }

            mouth.Clear();
            mouth.SetVertices(mouthVertices);
            mouth.SetColors(colors);
            mouth.SetTriangles(triangles, 0);
            mouth.RecalculateNormals();
            if (mouth.normals.Length > 0 && mouth.normals[0].z < 0f)
            {
                triangles.Reverse();
                mouth.SetTriangles(triangles, 0);
                mouth.RecalculateNormals();
            }
        }
    }
}
