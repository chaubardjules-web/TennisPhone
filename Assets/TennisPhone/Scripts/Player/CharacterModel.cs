using UnityEngine;
using UnityEngine.Rendering;

namespace TennisPhone
{
    /// <summary>
    /// Un joueur : corps aux proportions humaines fait de maillages lisses (torse, bassin, membres,
    /// chaussures), tête expressive (FaceModel), tenue et coiffure données par son personnage
    /// (Skin). Dessin original : il ne reprend aucun personnage existant.
    /// Origine entre les pieds, au sol. Il regarde vers +z, ou vers -z de l'autre côté du filet.
    /// Tout bouge par le code : jambes qui courent (genoux articulés), appuis sautillants en
    /// attente, buste qui tourne avec la raquette, bras articulés, tête qui suit la balle,
    /// visage qui change avec le point.
    /// </summary>
    public sealed class CharacterModel
    {
        float HipHeight = 0.93f;
        float HipHalf = 0.095f;
        float Thigh = 0.43f;
        float Shin = 0.42f;
        float Ankle = 0.085f;
        float WaistUp = 0.13f;
        float ShoulderUp = 0.375f;
        float UpperArm = 0.285f;
        float Forearm = 0.275f;
        float NeckUp = 0.442f;
        const float HeadScale = 0.98f;

        const float RunLeanDegrees = 7f;

        /// <summary>Teintes de peau du public et des joueurs.</summary>
        public static readonly Color[] SkinTones =
        {
            Palette.Hex(0xF3CDA6), Palette.Hex(0xE2B88A), Palette.Hex(0xC68E5F), Palette.Hex(0x9A6540), Palette.Hex(0x6B4429),
        };

        /// <summary>Couleurs de cheveux. Aucune dans les jaunes-verts de la balle.</summary>
        public static readonly Color[] HairTones =
        {
            Palette.Hex(0x2B2422), Palette.Hex(0x5A3F2C), Palette.Hex(0x8A5A34), Palette.Hex(0xC98F58), Palette.Hex(0xB9B4AE), Palette.PruneNuit,
        };


        // Proportions : celles du personnage en formes simples, remplacées par celles du modèle s'il y en a un.
        float ShoulderBack;
        Vector3 faceCenter = new Vector3(0f, 0.17f, 0.06f);
        bool modelled;
        string look = string.Empty;
        Mood mood;

        readonly Transform root;
        Transform body;
        Transform pelvis;
        Transform upper;
        Transform headPivot;
        FaceModel face;
        readonly Transform[] thighs = new Transform[2];
        readonly Transform[] shins = new Transform[2];
        readonly Transform[] feet = new Transform[2];
        Transform racketUpperArm;
        Transform racketForearm;
        Transform racketHand;
        Transform freeUpperArm;
        Transform freeForearm;
        Transform freeHand;

        /// <summary>+1 si la raquette est tenue de la main droite, -1 de la gauche.</summary>
        readonly float dominant;
        float shoulderHalf;

        Vector3 run;
        float running;
        float stride;
        float phase;
        float alertBlend;
        float twist;
        float headYaw;
        float headPitch;
        float lastDeltaTime = 0.016f;
        Vector2 sway;

        public Transform Root => root;

        /// <summary>Vrai pendant l'échange : jambes fléchies, il sautille sur ses appuis.</summary>
        public bool Alert;

        /// <summary>0 : droit ; 1 : épaules et tête basses (point perdu).</summary>
        public float Slump;

        /// <summary>Point du monde que la tête et les yeux suivent, et à quel point (0 à 1).</summary>
        public Vector3 LookTarget;
        public float LookWeight;

        public Mood Mood
        {
            get => mood;
            set
            {
                mood = value;
                if (face != null)
                {
                    face.Mood = value;
                }
            }
        }

        // ---------------------------------------------------------------- Visage du modèle

        static readonly int FaceAId = Shader.PropertyToID("_FaceA");
        static readonly int FaceBId = Shader.PropertyToID("_FaceB");

        /// <summary>Durée d'un clignement d'yeux, en secondes.</summary>
        const float BlinkDuration = 0.16f;

        /// <summary>Humeur imposée à tous les visages, pour les essayer (null : celle du match).</summary>
        public static Mood? ForcedExpression;

        Material skinMaterial;
        Vector4 faceA;
        float squint;
        float nextBlink;
        float blinkLeft;
        float expressionTime;

        /// <summary>
        /// Visage du modèle : l'humeur règle les sourcils, les yeux et la bouche, que le shader du
        /// personnage déplace dans l'image ; les yeux clignent de temps en temps.
        /// </summary>
        void UpdateExpression(float deltaTime)
        {
            if (skinMaterial == null)
            {
                return;
            }

            expressionTime += deltaTime;

            // Sourcils levés, sourcils froncés (négatif : implorants), sourire (négatif : moue), bouche ouverte.
            Vector4 target;
            float wantedSquint;
            switch (ForcedExpression ?? mood)
            {
                case Mood.Focus:
                    target = new Vector4(-0.25f, 0.5f, -0.1f, 0f);
                    wantedSquint = 0.2f;
                    break;
                case Mood.Effort:
                    target = new Vector4(-0.3f, 1f, -0.35f, 0.5f);
                    wantedSquint = 0.65f;
                    break;
                case Mood.Joy:
                    // Il crie sa joie : la bouche s'ouvre et se referme un peu, en rythme.
                    target = new Vector4(0.8f, -0.1f, 1f, 0.6f + 0.3f * Mathf.Sin(expressionTime * 7f));
                    wantedSquint = 0.3f;
                    break;
                case Mood.Sad:
                    target = new Vector4(0.35f, -1f, -1f, 0f);
                    wantedSquint = 0.15f;
                    break;
                case Mood.Surprise:
                    target = new Vector4(1f, 0f, 0f, 0.6f);
                    wantedSquint = 0f;
                    break;
                default:
                    target = new Vector4(0f, 0f, 0.15f, 0f);
                    wantedSquint = 0f;
                    break;
            }

            float blend = 1f - Mathf.Exp(-11f * deltaTime);
            faceA = Vector4.Lerp(faceA, target, blend);
            squint = Mathf.Lerp(squint, wantedSquint, blend);

            // Clignement : toutes les deux à cinq secondes, jamais pendant un cri de joie.
            nextBlink -= deltaTime;
            if (nextBlink <= 0f)
            {
                nextBlink = Random.Range(2.2f, 5f);
                blinkLeft = (ForcedExpression ?? mood) == Mood.Joy ? 0f : BlinkDuration;
            }

            float closed = 0f;
            if (blinkLeft > 0f)
            {
                blinkLeft -= deltaTime;
                closed = Mathf.Sin(Mathf.PI * Mathf.Clamp01(1f - blinkLeft / BlinkDuration));
            }

            skinMaterial.SetVector(FaceAId, faceA);
            skinMaterial.SetVector(FaceBId, new Vector4(closed, squint, 0f, 0f));
        }

        /// <summary>Où se trouve la main qui tient la raquette, dans le monde, après la dernière pose.</summary>
        public Vector3 Grip => racketHand.position;

        /// <summary>Centre du visage, dans le monde.</summary>
        public Vector3 FacePosition => headPivot.TransformPoint(faceCenter);

        /// <summary>Direction vers laquelle le visage est tourné, dans le monde.</summary>
        public Vector3 FaceForward => headPivot.forward;

        CharacterModel(string name, Skin skin, Color teamColor, Handedness handedness, bool facingBack)
        {
            dominant = handedness == Handedness.Right ? 1f : -1f;
            shoulderHalf = (skin.Feminine ? 0.165f : 0.185f) * skin.Build;
            float m = skin.Build;
            string shape = (skin.Feminine ? "f" : "m") + Mathf.RoundToInt(m * 100f);

            Material tone = Palette.Gloss(skin.Tone, 0.3f);
            Material top = Palette.Mat(skin.Top);
            Material trim = Palette.Mat(skin.Trim);
            Material bottom = Palette.Mat(skin.Bottom);
            Material team = Palette.Mat(teamColor);

            root = new GameObject(name).transform;
            if (facingBack)
            {
                // De l'autre côté du filet : tourné vers le camp d'en face.
                root.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            root.localScale = Vector3.one * (skin.Height > 0f ? skin.Height : 1f);
            look = skin.Look;
            CharacterMesh model = CharacterMesh.Load(skin.Model);
            if (model != null)
            {
                BuildFromModel(model, teamColor);
                LookTarget = root.position + root.forward * 10f;
                Move(Vector3.zero, Vector3.zero, 0.016f);
                Pose(root.TransformPoint(new Vector3(dominant * 0.33f, 1.05f, 0.25f)), 0f);
                return;
            }

            body = Group(root, "Corps", Vector3.zero);
            pelvis = Group(body, "Bassin", new Vector3(0f, HipHeight, 0f));
            upper = Group(pelvis, "Buste", new Vector3(0f, WaistUp, 0f));

            // Bassin : le short ou la culotte de la jupe.
            float hips = skin.Feminine ? 0.172f : 0.168f;
            ShapeMesh.Spawn(pelvis, "Hanches", ShapeMesh.Loft("hanches " + shape, new[]
            {
                new Ring(-0.10f, 0.07f, 0.07f),
                new Ring(-0.06f, hips - 0.018f, 0.110f),
                new Ring(0.02f, hips, 0.114f),
                new Ring(0.10f, skin.Feminine ? 0.142f : 0.154f, 0.102f),
                new Ring(0.15f, skin.Feminine ? 0.132f : 0.146f, 0.096f),
            }, 28), bottom, Vector3.zero);
            bool skirt = skin.BottomStyle == BottomStyle.Skirt;
            if (skirt)
            {
                ShapeMesh.Spawn(pelvis, "Jupe", ShapeMesh.Loft("jupe", new[]
                {
                    new Ring(0.11f, 0.146f, 0.104f),
                    new Ring(0.04f, 0.186f, 0.14f),
                    new Ring(-0.07f, 0.23f, 0.186f),
                    new Ring(-0.19f, 0.256f, 0.212f),
                }, 32, false, false), bottom, Vector3.zero);
            }

            // Buste : le haut de la tenue, en un seul maillage. Son ourlet reste sur les hanches,
            // le reste tourne et se penche avec les épaules.
            float hem = skirt ? -0.045f : -0.075f;
            Ring[] torso = skin.Feminine
                ? new[]
                {
                    new Ring(hem, skirt ? 0.172f : 0.181f, skirt ? 0.118f : 0.123f), new Ring(-0.01f, 0.158f, 0.110f),
                    new Ring(0.06f, 0.136f, 0.097f),
                    new Ring(0.16f, 0.150f * m, 0.108f, 0.010f), new Ring(0.25f, 0.166f * m, 0.122f, 0.018f),
                    new Ring(0.33f, 0.172f * m, 0.104f, 0.004f), new Ring(0.368f, 0.17f * m, 0.094f, -0.002f),
                    new Ring(0.396f, 0.135f * m, 0.08f, -0.004f),
                    new Ring(0.418f, 0.075f, 0.064f, -0.006f), new Ring(0.435f, 0.055f, 0.054f, -0.006f),
                }
                : new[]
                {
                    new Ring(hem, 0.177f, 0.121f), new Ring(-0.02f, 0.168f, 0.115f), new Ring(0.06f, 0.160f, 0.109f),
                    new Ring(0.17f, 0.176f * m, 0.118f, 0.006f), new Ring(0.27f, 0.190f * m, 0.122f, 0.008f),
                    new Ring(0.34f, 0.192f * m, 0.110f, 0.002f), new Ring(0.368f, 0.19f * m, 0.098f, -0.002f),
                    new Ring(0.398f, 0.15f * m, 0.084f, -0.004f),
                    new Ring(0.418f, 0.085f, 0.07f, -0.006f), new Ring(0.435f, 0.06f, 0.058f, -0.006f),
                };
            string torsoKey = "torse " + shape + (skirt ? " jupe" : string.Empty);
            Mesh torsoMesh = ShapeMesh.TwoBones(torsoKey + " os", ShapeMesh.Loft(torsoKey, torso, 28), 0.05f, 0.11f,
                Matrix4x4.Translate(new Vector3(0f, WaistUp, 0f)), Matrix4x4.identity);
            ShapeMesh.SpawnSkinned(body, "Torse", torsoMesh, top, pelvis, upper);
            ShapeMesh.Spawn(upper, "Cou", ShapeMesh.Limb("cou", 0.1f, 0.056f, 0.052f, 0.054f), tone, new Vector3(0f, 0.392f, -0.006f));
            if (skin.TopStyle != TopStyle.Tank)
            {
                bool polo = skin.TopStyle == TopStyle.Polo;
                ShapeMesh.Spawn(upper, "Col", ShapeMesh.Loft(polo ? "col polo" : "col", new[]
                {
                    new Ring(polo ? 0.412f : 0.418f, polo ? 0.094f : 0.089f, polo ? 0.078f : 0.075f, -0.006f),
                    new Ring(polo ? 0.452f : 0.436f, polo ? 0.064f : 0.068f, 0.061f, -0.006f),
                }, 24, false, false), trim, Vector3.zero);
            }

            // Tête.
            headPivot = Group(upper, "Cou et tête", new Vector3(0f, NeckUp, -0.004f));
            Transform head = Group(headPivot, "Tête", new Vector3(0f, 0.012f, 0.004f));
            head.localScale = Vector3.one * HeadScale;
            face = new FaceModel(head, skin);

            // Jambes : cuisse et tibia en un seul maillage, plié au genou par deux os.
            float limb = (skin.Feminine ? 0.9f : 1f) * Mathf.Lerp(1f, skin.Build, 0.6f);
            string limbKey = " " + Mathf.RoundToInt(limb * 100f);
            Mesh leg = ShapeMesh.TwoBones("jambe os" + limbKey, ShapeMesh.Loft("jambe" + limbKey, new[]
            {
                new Ring(0f, 0.03f, 0.03f), new Ring(0.014f, 0.064f * limb, 0.064f * limb),
                new Ring(0.06f, 0.08f * limb, 0.082f * limb), new Ring(0.16f, 0.076f * limb, 0.079f * limb, -0.002f),
                new Ring(0.30f, 0.061f * limb, 0.064f * limb), new Ring(0.39f, 0.052f * limb, 0.055f * limb, 0.003f),
                new Ring(Thigh, 0.049f * limb, 0.053f * limb, 0.005f), new Ring(0.475f, 0.046f * limb, 0.049f * limb, 0.001f),
                new Ring(0.56f, 0.051f * limb, 0.057f * limb, -0.012f), new Ring(0.66f, 0.043f * limb, 0.047f * limb, -0.009f),
                new Ring(0.78f, 0.033f * limb, 0.036f * limb, -0.002f), new Ring(0.842f, 0.031f * limb, 0.033f * limb),
                new Ring(0.854f, 0.014f, 0.014f),
            }, 18), Thigh, 0.055f, Matrix4x4.identity, Matrix4x4.Translate(new Vector3(0f, -Thigh, 0f)));
            float legSleeve = skirt ? 0.13f : 0.24f;
            for (int i = 0; i < 2; i++)
            {
                thighs[i] = Group(body, "Cuisse", Vector3.zero);
                shins[i] = Group(body, "Tibia", Vector3.zero);
                ShapeMesh.SpawnSkinned(body, "Jambe", leg, tone, thighs[i], shins[i]);
                ShapeMesh.Spawn(thighs[i], "Jambe du short", ShapeMesh.Loft("short " + legSleeve + limbKey, new[]
                {
                    new Ring(-0.01f, 0.05f, 0.05f), new Ring(0.02f, 0.088f * limb, 0.09f * limb),
                    new Ring(legSleeve * 0.6f, 0.087f * limb, 0.089f * limb, -0.001f),
                    new Ring(legSleeve, 0.079f * limb, 0.081f * limb, 0.001f),
                }, 18, true, false), bottom, Vector3.zero);
                ShapeMesh.Spawn(shins[i], "Chaussette", ShapeMesh.Limb("chaussette" + limbKey, 0.1f, 0.039f * limb, 0.038f * limb, 0.037f * limb),
                    Palette.Mat(Palette.Blanc), new Vector3(0f, 0.325f, 0f));
                feet[i] = Group(body, "Pied", Vector3.zero);
                BuildShoe(feet[i], skin.Shoes);
            }

            // Épaules : une rondeur fixe sous chaque manche, le bras s'y articule sans laisser de jour.
            foreach (float side in new[] { -1f, 1f })
            {
                bool bare = skin.TopStyle == TopStyle.Tank;
                Primitive(PrimitiveType.Sphere, upper, "Épaule", new Vector3(side * (shoulderHalf - 0.016f), ShoulderUp - 0.016f, 0f),
                    Vector3.one * (bare ? 0.092f : 0.1f), bare ? tone : top);
            }

            // Bras : bras et avant-bras en un seul maillage, plié au coude par deux os.
            Mesh arm = ShapeMesh.TwoBones("bras os" + limbKey, ShapeMesh.Loft("bras" + limbKey, new[]
            {
                new Ring(0f, 0.025f, 0.025f), new Ring(0.012f, 0.044f * limb, 0.044f * limb),
                new Ring(0.05f, 0.05f * limb, 0.051f * limb), new Ring(0.13f, 0.048f * limb, 0.05f * limb, 0.002f),
                new Ring(0.22f, 0.041f * limb, 0.042f * limb), new Ring(UpperArm, 0.037f * limb, 0.039f * limb),
                new Ring(0.335f, 0.04f * limb, 0.042f * limb, 0.001f), new Ring(0.39f, 0.038f * limb, 0.04f * limb),
                new Ring(0.48f, 0.029f * limb, 0.031f * limb), new Ring(0.545f, 0.026f * limb, 0.028f * limb),
                new Ring(0.56f, 0.014f, 0.014f),
            }, 16), UpperArm, 0.045f, Matrix4x4.identity, Matrix4x4.Translate(new Vector3(0f, -UpperArm, 0f)));
            racketUpperArm = BuildUpperArm(skin, top, trim, limb);
            racketForearm = BuildForearm(team, limb);
            ShapeMesh.SpawnSkinned(body, "Bras de la raquette", arm, tone, racketUpperArm, racketForearm);
            racketHand = BuildHand(tone, true);
            freeUpperArm = BuildUpperArm(skin, top, trim, limb);
            freeForearm = BuildForearm(team, limb);
            ShapeMesh.SpawnSkinned(body, "Bras libre", arm, tone, freeUpperArm, freeForearm);
            freeHand = BuildHand(tone, false);

            LookTarget = root.position + root.forward * 10f;
            Move(Vector3.zero, Vector3.zero, 0.016f);
            Pose(root.TransformPoint(new Vector3(dominant * 0.33f, 1.05f, 0.25f)), 0f);
        }

        /// <summary>Construit un joueur.</summary>
        /// <param name="teamColor">Couleur de son camp : bracelets.</param>
        /// <param name="facingBack">Vrai s'il joue du côté z positif : il regarde vers -z.</param>
        public static CharacterModel Build(string name, Skin skin, Color teamColor, Handedness handedness, bool facingBack)
        {
            return new CharacterModel(name, skin, teamColor, handedness, facingBack);
        }

        /// <summary>Retire le personnage de la scène.</summary>
        public void Destroy()
        {
            if (root != null)
            {
                Object.Destroy(root.gameObject);
            }
        }

        // ---------------------------------------------------------------- Personnage modelé

        /// <summary>
        /// Corps fait d'un seul maillage peint, plié par treize os. Les os sont les mêmes repères
        /// que ceux du personnage en formes simples : toute l'animation est commune.
        /// </summary>
        void BuildFromModel(CharacterMesh model, Color teamColor)
        {
            modelled = true;
            Vector3 hips = model.Joint("pelvis");
            Vector3 waist = model.Joint("waist");
            Vector3 neck = model.Joint("neck");
            HipHeight = hips.y;
            WaistUp = waist.y - hips.y;
            NeckUp = neck.y - waist.y;
            HipHalf = Average(model, "hip", p => Mathf.Abs(p.x));
            Ankle = Average(model, "ankle", p => p.y);
            ShoulderUp = Average(model, "shoulder", p => p.y) - waist.y;
            ShoulderBack = Average(model, "shoulder", p => p.z);
            shoulderHalf = Average(model, "shoulder", p => Mathf.Abs(p.x));
            Thigh = (Length(model, "hip", "knee", -1) + Length(model, "hip", "knee", 1)) / 2f;
            Shin = (Length(model, "knee", "ankle", -1) + Length(model, "knee", "ankle", 1)) / 2f;
            UpperArm = (Length(model, "shoulder", "elbow", -1) + Length(model, "shoulder", "elbow", 1)) / 2f;
            Forearm = (Length(model, "elbow", "palm", -1) + Length(model, "elbow", "palm", 1)) / 2f;
            faceCenter = new Vector3(0f, (model.Joint("headTop").y - neck.y) * 0.46f, 0.085f);

            body = Group(root, "Corps", Vector3.zero);
            pelvis = Group(body, "Bassin", new Vector3(0f, HipHeight, 0f));
            upper = Group(pelvis, "Buste", new Vector3(0f, WaistUp, 0f));
            headPivot = Group(upper, "Cou et tête", new Vector3(0f, NeckUp, -0.004f));
            var bones = new Transform[CharacterMesh.BoneCount];
            var rest = new Matrix4x4[CharacterMesh.BoneCount];
            bones[CharacterMesh.Pelvis] = pelvis;
            bones[CharacterMesh.Chest] = upper;
            bones[CharacterMesh.Head] = headPivot;
            rest[CharacterMesh.Pelvis] = Matrix4x4.Translate(new Vector3(0f, hips.y, 0f));
            rest[CharacterMesh.Chest] = Matrix4x4.Translate(new Vector3(0f, waist.y, 0f));
            rest[CharacterMesh.Head] = Matrix4x4.Translate(new Vector3(0f, neck.y, -0.004f));

            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                thighs[i] = Group(body, "Cuisse", Vector3.zero);
                shins[i] = Group(body, "Tibia", Vector3.zero);
                feet[i] = Group(body, "Pied", Vector3.zero);
                bones[CharacterMesh.ThighLeft + i] = thighs[i];
                bones[CharacterMesh.ShinLeft + i] = shins[i];
                bones[CharacterMesh.FootLeft + i] = feet[i];
                Vector3 hip = model.Side("hip", side), knee = model.Side("knee", side), ankle = model.Side("ankle", side);
                rest[CharacterMesh.ThighLeft + i] = Matrix4x4.TRS(hip, AimRotation(hip, knee, Vector3.forward), Vector3.one);
                rest[CharacterMesh.ShinLeft + i] = Matrix4x4.TRS(knee, AimRotation(knee, ankle, Vector3.forward), Vector3.one);
                rest[CharacterMesh.FootLeft + i] = Matrix4x4.TRS(new Vector3(ankle.x, 0f, ankle.z), Quaternion.Euler(0f, side * 9f, 0f), Vector3.one);

                // Bras : celui qui tient la raquette est du côté de la main dominante.
                bool racket = side == (dominant > 0f ? 1 : -1);
                Transform arm = Group(upper, "Bras", Vector3.zero);
                Transform forearm = Group(upper, "Avant-bras", Vector3.zero);
                Transform hand = Group(upper, racket ? "Main de la raquette" : "Main libre", Vector3.zero);
                if (racket)
                {
                    racketUpperArm = arm;
                    racketForearm = forearm;
                    racketHand = hand;
                }
                else
                {
                    freeUpperArm = arm;
                    freeForearm = forearm;
                    freeHand = hand;
                }

                bones[CharacterMesh.ArmLeft + i] = arm;
                bones[CharacterMesh.ForearmLeft + i] = forearm;
                Vector3 shoulder = model.Side("shoulder", side), elbow = model.Side("elbow", side), palm = model.Side("palm", side);
                Vector3 hint = -RestPole(side);
                rest[CharacterMesh.ArmLeft + i] = Matrix4x4.TRS(shoulder, AimRotation(shoulder, elbow, hint), Vector3.one);
                rest[CharacterMesh.ForearmLeft + i] = Matrix4x4.TRS(elbow, AimRotation(elbow, palm, hint), Vector3.one);
            }

            if (!model.Bound)
            {
                var bind = new Matrix4x4[rest.Length];
                for (int i = 0; i < rest.Length; i++)
                {
                    bind[i] = rest[i].inverse;
                }

                model.Mesh.bindposes = bind;
                model.Bound = true;
            }

            var skinObject = new GameObject("Modèle");
            skinObject.transform.SetParent(body, false);
            var renderer = skinObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = model.Mesh;
            // Une matière par joueur : le polo prend la couleur de son équipe.
            var material = new Material(model.MaterialFor(look));
            material.SetColor("_Team", Color.Lerp(Color.white, teamColor, 0.8f));
            renderer.sharedMaterial = material;
            skinMaterial = material;
            nextBlink = Random.Range(0.6f, 3f);
            renderer.bones = bones;
            renderer.rootBone = pelvis;
            renderer.quality = SkinQuality.Bone4;
            renderer.updateWhenOffscreen = true;
        }

        /// <summary>Côté vers lequel pointe le coude d'un bras au repos : dehors, en bas, en arrière.</summary>
        static Vector3 RestPole(int side)
        {
            return new Vector3(side * 0.65f, -0.65f, -0.45f);
        }

        static float Average(CharacterMesh model, string joint, System.Func<Vector3, float> value)
        {
            return (value(model.Side(joint, -1)) + value(model.Side(joint, 1))) / 2f;
        }

        static float Length(CharacterMesh model, string from, string to, int side)
        {
            return Vector3.Distance(model.Side(from, side), model.Side(to, side));
        }

        static Quaternion AimRotation(Vector3 from, Vector3 to, Vector3 hint)
        {
            Vector3 direction = (to - from).normalized;
            Vector3 forward = hint - direction * Vector3.Dot(hint, direction);
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = Vector3.Cross(direction, Vector3.right);
            }

            return Quaternion.LookRotation(forward.normalized, direction);
        }

        // ---------------------------------------------------------------- Construction

        /// <summary>Os du bras, avec la manche qui le suit.</summary>
        Transform BuildUpperArm(Skin skin, Material top, Material trim, float limb)
        {
            Transform arm = Group(upper, "Bras", Vector3.zero);
            if (skin.TopStyle != TopStyle.Tank)
            {
                ShapeMesh.Spawn(arm, "Manche", ShapeMesh.Limb("manche " + limb, 0.15f, 0.054f * limb, 0.0545f * limb, 0.052f * limb), top,
                    Vector3.zero);
                ShapeMesh.Spawn(arm, "Revers", ShapeMesh.Limb("revers " + limb, 0.028f, 0.056f * limb, 0.0575f * limb, 0.056f * limb), trim,
                    new Vector3(0f, 0.128f, 0f));
            }

            return arm;
        }

        /// <summary>Os de l'avant-bras, avec le bracelet à la couleur du camp.</summary>
        Transform BuildForearm(Material team, float limb)
        {
            Transform arm = Group(upper, "Avant-bras", Vector3.zero);
            ShapeMesh.Spawn(arm, "Bracelet", ShapeMesh.Limb("bracelet " + limb, 0.05f, 0.0345f * limb, 0.0355f * limb, 0.0335f * limb), team,
                new Vector3(0f, 0.195f, 0f));
            return arm;
        }

        /// <summary>Main : poing fermé sur le manche, ou main ouverte.</summary>
        Transform BuildHand(Material tone, bool fist)
        {
            Transform hand = Group(upper, fist ? "Main de la raquette" : "Main libre", Vector3.zero);
            if (fist)
            {
                Primitive(PrimitiveType.Sphere, hand, "Poing", new Vector3(0f, 0.01f, 0f), new Vector3(0.074f, 0.09f, 0.082f), tone);
                Primitive(PrimitiveType.Sphere, hand, "Pouce", new Vector3(0f, 0.03f, 0.04f), new Vector3(0.03f, 0.05f, 0.03f), tone);
            }
            else
            {
                Primitive(PrimitiveType.Sphere, hand, "Paume", new Vector3(0f, 0.025f, 0f), new Vector3(0.078f, 0.09f, 0.034f), tone);
                for (int i = 0; i < 4; i++)
                {
                    Transform finger = Primitive(PrimitiveType.Capsule, hand, "Doigt", new Vector3(-0.027f + 0.018f * i, 0.092f, 0.004f),
                        new Vector3(0.017f, 0.034f + (i == 1 || i == 2 ? 0.004f : 0f), 0.017f), tone);
                    finger.localRotation = Quaternion.Euler(14f, 0f, (i - 1.5f) * -5f);
                }

                Transform thumb = Primitive(PrimitiveType.Capsule, hand, "Pouce", new Vector3(dominant * 0.044f, 0.035f, 0.006f),
                    new Vector3(0.02f, 0.03f, 0.02f), tone);
                thumb.localRotation = Quaternion.Euler(0f, 0f, dominant * -38f);
            }

            return hand;
        }

        /// <summary>Chaussure : tige de couleur, semelle blanche. Origine sous le talon, pointe vers +z.</summary>
        static void BuildShoe(Transform foot, Color color)
        {
            var rings = new[]
            {
                new Ring(-0.078f, 0.018f, 0.02f, -0.02f), new Ring(-0.062f, 0.04f, 0.04f, -0.04f),
                new Ring(-0.02f, 0.047f, 0.052f, -0.052f), new Ring(0.05f, 0.05f, 0.04f, -0.04f),
                new Ring(0.12f, 0.053f, 0.031f, -0.031f), new Ring(0.17f, 0.043f, 0.025f, -0.025f),
                new Ring(0.192f, 0.02f, 0.014f, -0.014f),
            };
            Mesh mesh = ShapeMesh.Loft("chaussure", rings, 16);
            Transform shoe = ShapeMesh.Spawn(foot, "Chaussure", mesh, Palette.Gloss(color, 0.3f), new Vector3(0f, 0.012f, 0f));
            shoe.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Transform sole = ShapeMesh.Spawn(foot, "Semelle", mesh, Palette.Mat(Palette.Hex(0xF2F0EA)), Vector3.zero);
            sole.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sole.localScale = new Vector3(1.09f, 1.03f, 0.3f);
        }

        /// <summary>
        /// Un spectateur assis, dans le même style que les joueurs, en trois formes : corps,
        /// tête et cheveux. Renvoie sa racine, posée sur le siège et tournée vers « facing ».
        /// </summary>
        public static Transform BuildSpectator(Transform parent, Vector3 seat, Vector3 facing, Color clothes, Color skin, Color hair)
        {
            var spectator = new GameObject("Spectateur").transform;
            spectator.SetParent(parent, false);
            spectator.localPosition = seat;
            spectator.localRotation = Quaternion.LookRotation(facing);

            Transform torso = Part(PrimitiveType.Capsule, spectator, "Corps", new Vector3(0f, 0.25f, 0f), new Vector3(0.36f, 0.25f, 0.3f), clothes);
            Transform head = Part(PrimitiveType.Sphere, spectator, "Tête", new Vector3(0f, 0.62f, 0.02f), new Vector3(0.34f, 0.32f, 0.34f), skin);
            Transform top = Part(PrimitiveType.Sphere, spectator, "Cheveux", new Vector3(0f, 0.66f, -0.02f), new Vector3(0.36f, 0.3f, 0.34f), hair);
            foreach (Transform part in new[] { torso, head, top })
            {
                part.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            return spectator;
        }


        // ---------------------------------------------------------------- Mouvement

        /// <summary>
        /// Place le joueur et anime ses jambes : appuis fléchis qui sautillent en attente, foulées
        /// dans le sens du déplacement en course, corps penché vers là où il va.
        /// </summary>
        /// <param name="position">Position des pieds.</param>
        /// <param name="velocity">Vitesse de déplacement, en m/s.</param>
        /// <param name="hop">Hauteur d'un saut de joie, en mètres (0 : au sol).</param>
        public void Move(Vector3 position, Vector3 velocity, float deltaTime, float hop = 0f)
        {
            UpdateExpression(deltaTime);
            hop = Mathf.Max(0f, hop);
            root.position = position + new Vector3(0f, hop, 0f);
            lastDeltaTime = deltaTime;
            phase += deltaTime;

            velocity.y = 0f;
            float speed = velocity.magnitude;
            Vector3 target = speed > 0.4f ? velocity / speed : Vector3.zero;
            run = Vector3.Lerp(run, target, 1f - Mathf.Exp(-10f * deltaTime));
            running = Mathf.Clamp01(run.magnitude);
            alertBlend = Mathf.MoveTowards(alertBlend, Alert ? 1f : 0f, deltaTime * 4f);

            Quaternion lean = running > 0.01f
                ? Quaternion.AngleAxis(RunLeanDegrees * running, Vector3.Cross(Vector3.up, run.normalized))
                : Quaternion.identity;
            body.rotation = lean * root.rotation;

            // Foulée : d'autant plus rapide et longue que le joueur va vite.
            float cadence = 1.5f + 0.2f * speed;
            stride += deltaTime * 2f * Mathf.PI * cadence * Mathf.Clamp01(running * 2f);
            float reach = Mathf.Min(0.36f, 0.4f * speed / cadence) * running;
            Vector3 along = running > 0.01f ? Quaternion.Inverse(root.rotation) * run.normalized : Vector3.forward;

            float still = 1f - running;
            float bounce = alertBlend * still * 0.014f * Mathf.Abs(Mathf.Sin(Mathf.PI * 1.25f * phase));
            float crouch = Mathf.Lerp(0.012f, 0.05f, alertBlend) + running * 0.02f + Mathf.Min(hop, 0.2f) * 0.3f;
            float bob = running * 0.028f * Mathf.Abs(Mathf.Sin(stride));
            pelvis.localPosition = new Vector3(0f, HipHeight - crouch + bob + bounce, 0f);

            float stance = Mathf.Lerp(Mathf.Lerp(0.115f, 0.2f, alertBlend), 0.1f, running);
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float cycle = stride + (i == 0 ? 0f : Mathf.PI);
                float swing = Mathf.Max(0f, Mathf.Cos(cycle)) * running;
                var ankle = new Vector3(side * stance, Ankle + 0.15f * swing + Mathf.Min(hop, 0.25f) * 0.35f, 0f)
                    + along * (reach * Mathf.Sin(cycle));

                // En l'air pendant un saut de joie, les pieds pendent pointe en bas.
                float pitch = 30f * swing + Mathf.Clamp01(hop * 6f) * 22f;
                SolveLeg(i, pelvis.localPosition + new Vector3(side * HipHalf, 0f, 0f), ankle, side, pitch);
            }

            // La queue de cheval suit avec un temps de retard.
            if (face != null && face.HairSway != null)
            {
                Vector3 local = Quaternion.Inverse(root.rotation) * velocity;
                var wanted = new Vector2(Mathf.Clamp(local.z * 7f + bob * 500f, -40f, 40f), Mathf.Clamp(-local.x * 7f, -35f, 35f));
                sway = Vector2.Lerp(sway, wanted, 1f - Mathf.Exp(-6f * deltaTime));
                face.HairSway.localRotation = Quaternion.Euler(sway.x, 0f, sway.y);
            }
        }

        /// <summary>Jambe à deux os : hanche, genou vers l'avant, cheville sur sa cible.</summary>
        void SolveLeg(int index, Vector3 hip, Vector3 ankle, float side, float footPitch)
        {
            Vector3 knee = Bend(hip, ref ankle, Thigh, Shin, new Vector3(side * 0.12f, 0f, 1f));
            Aim(thighs[index], hip, knee, Vector3.forward);
            Aim(shins[index], knee, ankle, Vector3.forward);
            Quaternion rotation = Quaternion.Euler(footPitch, side * 9f, 0f);
            feet[index].localRotation = rotation;
            feet[index].localPosition = ankle + rotation * new Vector3(0f, -Ankle, 0f);
        }

        /// <summary>
        /// Articulation du milieu d'un membre à deux os. La cible est ramenée à portée si elle
        /// est trop loin ; « pole » dit de quel côté plie le coude ou le genou.
        /// </summary>
        static Vector3 Bend(Vector3 start, ref Vector3 end, float first, float second, Vector3 pole)
        {
            Vector3 reach = end - start;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(first - second) + 0.02f, first + second - 0.002f);
            Vector3 direction = reach.sqrMagnitude > 1e-8f ? reach.normalized : Vector3.down;
            end = start + direction * distance;

            float along = (first * first - second * second + distance * distance) / (2f * distance);
            float height = Mathf.Sqrt(Mathf.Max(0f, first * first - along * along));
            pole -= direction * Vector3.Dot(pole, direction);
            pole = pole.sqrMagnitude > 1e-8f ? pole.normalized : Vector3.Cross(direction, Vector3.right).normalized;
            return start + direction * along + pole * height;
        }

        /// <summary>Pose une pièce à « from », son axe y pointé vers « to », son avant vers « hint ».</summary>
        static void Aim(Transform part, Vector3 from, Vector3 to, Vector3 hint)
        {
            part.localPosition = from;
            part.localRotation = AimRotation(from, to, hint);
        }

        /// <summary>Tend le bras de la raquette vers la main ; l'autre bras est au repos ou se lève.</summary>
        public void Pose(Vector3 racketGrip, float freeLift = 0f)
        {
            Pose(racketGrip, freeLift, Vector3.zero, 0f);
        }

        /// <summary>
        /// Place le haut du corps : le buste tourne avec la raquette, le bras qui la tient va
        /// jusqu'à la main, l'autre bras rejoint « freeTarget » (le cœur de la raquette en attente)
        /// ou se lève, et la tête suit ce qu'elle regarde.
        /// </summary>
        /// <param name="racketGrip">Position du bout du manche de la raquette, dans le monde.</param>
        /// <param name="freeLift">Bras libre : 0 au repos, 1 levé au-dessus de la tête (lancer, joie).</param>
        /// <param name="freeTarget">Où va la main libre, dans le monde.</param>
        /// <param name="freeWeight">Part de « freeTarget » dans la place de la main libre (0 à 1).</param>
        public void Pose(Vector3 racketGrip, float freeLift, Vector3 freeTarget, float freeWeight)
        {
            float blend = 1f - Mathf.Exp(-16f * lastDeltaTime);
            float slump = Mathf.Clamp01(Slump);

            // Le buste se tourne du côté où part la raquette, et revient avec elle.
            Vector3 fromBody = body.InverseTransformPoint(racketGrip);
            float wanted = 0.6f * Mathf.Rad2Deg * Mathf.Atan2(fromBody.x - dominant * 0.3f, 0.55f + Mathf.Max(-0.3f, fromBody.z));
            twist = Mathf.Lerp(twist, Mathf.Clamp(wanted, -42f, 42f), blend);
            upper.localRotation = Quaternion.Euler(slump * 9f + running * 4f + alertBlend * 5f, twist, 0f);

            Vector3 grip = upper.InverseTransformPoint(racketGrip);
            var shoulder = new Vector3(dominant * shoulderHalf, ShoulderUp, ShoulderBack);
            float crossing = Mathf.Clamp01((0.05f - grip.x * dominant) / 0.3f);
            SolveArm(racketUpperArm, racketForearm, racketHand, shoulder, grip,
                new Vector3(dominant * 0.6f * (1f - crossing), -0.7f, -0.5f + 1.3f * crossing));

            var freeShoulder = new Vector3(-dominant * shoulderHalf, ShoulderUp, ShoulderBack);
            // Au repos le bras pend ; en plein échange il s'écarte, pour l'équilibre.
            var hang = new Vector3(-dominant * 0.235f, -0.15f, 0.04f);
            var rest = Vector3.Lerp(hang, new Vector3(-dominant * 0.4f, 0.1f, 0.16f), alertBlend);
            var raised = new Vector3(-dominant * 0.27f, 0.87f, 0.13f);
            Vector3 hand = Vector3.Lerp(rest, hang, slump);
            if (freeWeight > 0f)
            {
                hand = Vector3.Lerp(hand, upper.InverseTransformPoint(freeTarget), Mathf.Clamp01(freeWeight) * (1f - slump));
            }

            hand = Vector3.Lerp(hand, raised, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(freeLift)));
            SolveArm(freeUpperArm, freeForearm, freeHand, freeShoulder, hand, new Vector3(-dominant * 0.7f, -0.6f, -0.4f));

            // Tête : elle regarde sa cible, quel que soit le sens où le buste est tourné.
            Vector3 toTarget = upper.InverseTransformDirection(LookTarget - headPivot.position);
            float weight = Mathf.Clamp01(LookWeight);
            float yaw = toTarget.sqrMagnitude > 1e-6f ? Mathf.Rad2Deg * Mathf.Atan2(toTarget.x, toTarget.z) : 0f;
            float pitch = toTarget.sqrMagnitude > 1e-6f ? Mathf.Rad2Deg * Mathf.Asin(Mathf.Clamp(toTarget.normalized.y, -1f, 1f)) : 0f;
            float wantedYaw = Mathf.Lerp(-twist * 0.85f, Mathf.Clamp(yaw, -62f, 62f), weight);
            float wantedPitch = Mathf.Lerp(0f, Mathf.Clamp(pitch, -28f, 38f), weight) - slump * 24f - alertBlend * 4f;
            headYaw = Mathf.Lerp(headYaw, wantedYaw, blend * 0.7f);
            headPitch = Mathf.Lerp(headPitch, wantedPitch, blend * 0.7f);
            headPivot.localRotation = Quaternion.Euler(-headPitch, headYaw, 0f);
            if (face != null)
            {
                face.Update(lastDeltaTime, weight > 0f ? new Vector2(yaw - headYaw, pitch - headPitch) : Vector2.zero);
            }
        }

        void SolveArm(Transform upperArm, Transform forearm, Transform hand, Vector3 shoulder, Vector3 target, Vector3 pole)
        {
            Vector3 elbow = Bend(shoulder, ref target, UpperArm, Forearm, pole);
            // Modèle peint : le bras garde son orientation autour de son axe, réglée sur le coude.
            Vector3 hint = modelled ? -pole : Vector3.forward;
            Aim(upperArm, shoulder, elbow, hint);
            Aim(forearm, elbow, target, hint);
            hand.localPosition = target;
            hand.localRotation = forearm.localRotation;
        }

        static Transform Group(Transform parent, string name, Vector3 position)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            group.localPosition = position;
            return group;
        }

        static Transform Primitive(PrimitiveType type, Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            return CourtBuilder.Primitive(type, parent, name, position, Quaternion.identity, scale, material);
        }

        static Transform Part(PrimitiveType type, Transform parent, string name, Vector3 position, Vector3 scale, Color color)
        {
            return CourtBuilder.Primitive(type, parent, name, position, Quaternion.identity, scale, color);
        }
    }
}
