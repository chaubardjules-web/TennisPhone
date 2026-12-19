using System.Collections.Generic;
using UnityEngine;

namespace TennisPhone
{
    /// <summary>Ce que l'animation du décor a besoin de retrouver.</summary>
    public sealed class DecorVisual
    {
        public Transform Root;

        /// <summary>Points d'accroche des lampions : chacun se balance autour du sien.</summary>
        public readonly List<Transform> LanternPivots = new List<Transform>();

        /// <summary>Un matériau lumineux par couleur de lampion, et sa couleur.</summary>
        public Material[] LanternMaterials;

        public Color[] LanternColors;

        /// <summary>Émission d'un lampion au repos, en part de sa couleur.</summary>
        public float LanternGlow;

        /// <summary>Spectateurs assis dans les tribunes : ils sautent de joie à la fin d'un point.</summary>
        public readonly List<Transform> Spectators = new List<Transform>();

        /// <summary>Bras levés du public, un objet par groupe : montrés seulement quand il s'exclame fort.</summary>
        public readonly List<GameObject> CrowdArms = new List<GameObject>();
        public readonly List<GameObject> CrowdRestArms = new List<GameObject>();

        /// <summary>Pancartes tenues par le public : elles se lèvent quand il s'exclame.</summary>
        public readonly List<Transform> Signs = new List<Transform>();
    }

    /// <summary>
    /// Décor du court, en deux ambiances.
    /// « Soir des lampions » : pré, haies, peupliers, tilleuls, gradins vides, parasols.
    /// « Stade de jour » : tribunes en bois sur trois côtés, sièges de couleur, public, arbres, ciel bleu.
    /// Dans les deux : chaise d'arbitre, guirlandes de lampions, collines, nuages et ciel.
    /// Le décor est le même des deux côtés du filet : en écran scindé, chaque camp a sa vue.
    /// Le public est fait de personnages originaux en formes simples ; des bandeaux et des
    /// pancartes portent le nom « Deloitte Digital ». Tout est fait de formes simples sans
    /// collision : rien ne change à la physique de la balle.
    /// </summary>
    public static class DecorBuilder
    {
        const float GarlandHeight = 5.5f;
        const float LanternDrop = 0.22f;
        const float LanternDiameter = 0.34f;
        const int CableSegments = 8;

        /// <summary>Distance du filet aux haies du fond et aux tribunes du fond.</summary>
        const float BackHedgeZ = 25.4f;
        const float BackStandZ = 26.8f;

        /// <summary>Les deux bouts du court : le décor est construit de chaque côté du filet.</summary>
        static readonly float[] Ends = { -1f, 1f };

        public static DecorVisual Build(Ambiance ambiance)
        {
            bool day = ambiance == Ambiance.Jour;
            var decor = new DecorVisual { Root = new GameObject("Décor").transform };
            Transform root = decor.Root;

            CourtBuilder.Box(root, "Pré", new Vector3(0f, -0.11f, 0f), new Vector3(360f, 0.1f, 420f),
                day ? Palette.PreJour : Palette.Pre);

            // Le même stade le jour et le soir : tribunes en bois pleines de monde, arbres ronds.
            // Le soir, le ciel vire au bleu nuit, les lampions brillent et quatre mâts de
            // projecteurs éclairent le court.
            BuildHedges(Group(root, "Haies"), false);
            BuildStadium(decor, Group(root, "Tribunes"));
            BuildStadiumTrees(Group(root, "Arbres"));
            BuildBoards(Group(root, "Bandeaux"), true);
            BuildUmpireChair(Group(root, "Chaise d'arbitre"));
            decor.LanternGlow = day ? 0.25f : 1f;
            BuildLanterns(decor, Group(root, "Lampions"), 13.9f);
            if (!day)
            {
                BuildFloodlights(Group(root, "Projecteurs"));
            }

            BuildDistance(Group(root, "Lointain"), day);
            BuildSky(Group(root, "Ciel"), day);
            return decor;
        }

        /// <summary>Quatre mâts aux coins du stade, chacun avec sa rampe de lampes tournée vers le court.</summary>
        static void BuildFloodlights(Transform parent)
        {
            Material lamp = Palette.NewLumineux(Palette.Hex(0xFFF3D0), Palette.Hex(0xFFF3D0) * 1.8f);
            Material halo = Palette.NewVoile(new Color(1f, 0.93f, 0.75f, 0.16f));
            foreach (float x in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -1f, 1f })
                {
                    var foot = new Vector3(x * 27f, 0f, z * 48f);
                    Transform mast = Group(parent, "Mât");
                    mast.localPosition = foot;
                    CourtBuilder.Box(mast, "Fût", new Vector3(0f, 5.2f, 0f), new Vector3(0.4f, 10.4f, 0.4f), Palette.Hex(0x9AA3AD));
                    Transform head = Group(mast, "Rampe");
                    head.localPosition = new Vector3(0f, 10.6f, 0f);
                    head.localRotation = Quaternion.LookRotation(new Vector3(-foot.x, -11f, -foot.z));
                    CourtBuilder.Box(head, "Cadre", Vector3.zero, new Vector3(4.6f, 2.6f, 0.3f), Palette.Encre);
                    for (int row = 0; row < 2; row++)
                    {
                        for (int column = 0; column < 4; column++)
                        {
                            CourtBuilder.Primitive(PrimitiveType.Sphere, head, "Lampe",
                                new Vector3(-1.65f + column * 1.1f, -0.6f + row * 1.2f, 0.2f), Quaternion.identity,
                                new Vector3(0.9f, 0.9f, 0.3f), lamp);
                        }
                    }

                    Transform glow = CourtBuilder.Primitive(PrimitiveType.Quad, head, "Halo", new Vector3(0f, 0f, 0.4f),
                        Quaternion.LookRotation(Vector3.back), new Vector3(9f, 6f, 1f), halo);
                    Palette.AsVeil(glow.GetComponent<Renderer>(), halo);
                }
            }
        }

        static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        static Transform Part(PrimitiveType type, Transform parent, string name, Vector3 position, Vector3 scale, Color color)
        {
            return CourtBuilder.Primitive(type, parent, name, position, Quaternion.identity, scale, color);
        }

        // ---------------------------------------------------------------- Fond sombre

        /// <summary>Les haies du fond sont le fond sombre sur lequel la balle se détache, dans chaque vue.</summary>
        static void BuildHedges(Transform parent, bool sides)
        {
            foreach (float end in Ends)
            {
                CourtBuilder.Box(parent, "Haie du fond", new Vector3(0f, 1.3f, end * BackHedgeZ), new Vector3(30f, 2.6f, 1.4f), Palette.Haie);
                CourtBuilder.Box(parent, "Dessus de la haie du fond", new Vector3(0f, 2.63f, end * BackHedgeZ), new Vector3(30f, 0.06f, 1.4f), Palette.HaieClaire);
            }

            if (!sides)
            {
                return;
            }

            foreach (float side in new[] { -1f, 1f })
            {
                CourtBuilder.Box(parent, "Haie de côté", new Vector3(side * 12.6f, 0.9f, 0f), new Vector3(1.2f, 1.8f, 52f), Palette.Haie);
                CourtBuilder.Box(parent, "Dessus de la haie de côté", new Vector3(side * 12.6f, 1.83f, 0f), new Vector3(1.2f, 0.06f, 52f), Palette.HaieClaire);
            }
        }

        /// <summary>
        /// Bandeaux bas le long du court, comme autour d'un court de tournoi : panneaux sombres,
        /// texte clair. Ceux du fond restent dans les coins, hors du trajet de la balle à l'écran.
        /// </summary>
        static void BuildBoards(Transform parent, bool day)
        {
            Color board = Palette.Encre;
            Color text = Palette.Creme;
            var size = new Vector2(5.2f, 0.8f);
            float x = day ? 7.75f : 8.05f;
            foreach (float side in new[] { -1f, 1f })
            {
                // Face avant tournée vers le court.
                Quaternion rotation = Quaternion.LookRotation(Vector3.right * side);
                foreach (float z in new[] { -13.5f, -4.5f, 4.5f, 13.5f })
                {
                    SignBuilder.Board(parent, "Bandeau de côté", new Vector3(side * x, 0.45f, z), rotation, size,
                        SignBuilder.DeloitteDigital, board, text);
                }
            }

            foreach (float end in Ends)
            {
                Quaternion rotation = Quaternion.LookRotation(Vector3.forward * end);
                foreach (float corner in new[] { -1f, 1f })
                {
                    SignBuilder.Board(parent, "Bandeau du fond", new Vector3(corner * 10.2f, 1.25f, end * (BackHedgeZ - 0.74f)),
                        rotation, new Vector2(6f, 1f), SignBuilder.DeloitteDigital, board, text);
                }
            }
        }

        /// <summary>Rideau de peupliers en deux rangs décalés : il ferme le fond jusqu'en haut de l'écran.</summary>
        static void BuildPoplars(Transform parent)
        {
            // Graine fixe : le décor est identique à chaque lancement.
            var random = new System.Random(7);
            int index = 0;
            for (int row = 0; row < 4; row++)
            {
                float z = (row < 2 ? 1f : -1f) * (row % 2 == 0 ? 29.5f : 33.5f);
                float firstX = row % 2 == 0 ? -16f : -14f;
                int count = row % 2 == 0 ? 9 : 8;
                for (int i = 0; i < count; i++)
                {
                    float x = firstX + 4f * i;
                    float k = 0.92f + 0.16f * (float)random.NextDouble();
                    Part(PrimitiveType.Cylinder, parent, "Tronc", new Vector3(x, 1.2f, z), new Vector3(0.5f, 1.2f, 0.5f), Palette.Tronc);
                    Part(PrimitiveType.Capsule, parent, "Feuillage", new Vector3(x, 6.6f, z), new Vector3(3.4f, 4.6f * k, 3.4f),
                        index % 2 == 0 ? Palette.PeuplierSombre : Palette.Peuplier);
                    index++;
                }
            }
        }

        static void BuildLindens(Transform parent)
        {
            var spots = new[]
            {
                new Vector2(-19f, -4f), new Vector2(-21f, 9f), new Vector2(-19f, 21f),
                new Vector2(19f, 3f), new Vector2(21f, 15f),
                new Vector2(-20f, -17f), new Vector2(20f, -10f), new Vector2(19f, -23f),
            };

            foreach (Vector2 spot in spots)
            {
                Part(PrimitiveType.Cylinder, parent, "Tronc", new Vector3(spot.x, 1.5f, spot.y), new Vector3(0.6f, 1.5f, 0.6f), Palette.Tronc);
                Part(PrimitiveType.Sphere, parent, "Feuillage", new Vector3(spot.x, 5.5f, spot.y), new Vector3(6f, 5.5f, 6f), Palette.Tilleul);
            }
        }

        // ---------------------------------------------------------------- Stade de jour

        /// <summary>
        /// Tribunes en bois sur les deux côtés et au fond : des rangées de sièges de couleur,
        /// et un public assis. La tribune du fond est sombre, pour que la balle s'en détache.
        /// </summary>
        static void BuildStadium(DecorVisual decor, Transform parent)
        {
            var random = new System.Random(7);
            Color[] light = { Palette.BoisClair, Palette.BoisMiel };
            Color[] dark = { Palette.BoisFonce, Palette.TribuneSombre };

            Stand(decor, Group(parent, "Tribune de gauche"), new Vector3(-8.15f, 0f, 0f), Vector3.left, 40f, 5, 0f, 0.45f,
                light, Palette.BoisFonce, random);
            Stand(decor, Group(parent, "Tribune de droite"), new Vector3(8.15f, 0f, 0f), Vector3.right, 40f, 5, 0f, 0.45f,
                light, Palette.BoisFonce, random);

            // Posées sur un socle : seul ce qui dépasse de la haie du fond se voit.
            foreach (float end in Ends)
            {
                Stand(decor, Group(parent, "Tribune du fond"), new Vector3(0f, 0f, end * BackStandZ), Vector3.forward * end,
                    30f, 6, 2.4f, 0.5f, dark, Palette.TribuneSombre, random);
            }
        }

        /// <summary>Nombre de groupes de spectateurs par tribune : chacun saute à son rythme.</summary>
        const int CrowdGroups = 7;

        /// <summary>Hauteur d'une pancarte au repos, au-dessus du siège de celui qui la tient.</summary>
        public const float SignRestHeight = 0.62f;

        /// <summary>Textes des pancartes du public. Une sur deux porte le nom de la maison.</summary>
        static readonly string[] SignTexts =
        {
            SignBuilder.DeloitteDigital, "ALLEZ !", SignBuilder.DeloitteDigital, "QUEL POINT !",
            SignBuilder.DeloitteDigital, "#TeamDigital", SignBuilder.DeloitteDigital, "ON Y CROIT",
        };

        /// <summary>Une tribune : des marches qui montent vers l'extérieur, des sièges, un mur de fond.</summary>
        /// <param name="inner">Milieu du bord intérieur, au sol.</param>
        /// <param name="outward">Direction dans laquelle les marches montent.</param>
        static void Stand(DecorVisual decor, Transform parent, Vector3 inner, Vector3 outward, float length, int tiers,
            float baseHeight, float rise, Color[] tierColors, Color wallColor, System.Random random)
        {
            const float depth = 0.9f;
            const float seatSpacing = 0.9f;
            Color[] seatColors = { Palette.Corail, Palette.Turquoise, Palette.CremeChaude, Palette.Rose, Palette.Lavande };

            // Habits du public : jamais de jaune ni de vert, la balle reste seule dans ces teintes.
            Color[] clothes =
            {
                Palette.Corail, Palette.Turquoise, Palette.CremeChaude, Palette.Rose, Palette.Lavande,
                Palette.Framboise, Palette.Prune, Palette.Blanc, Palette.CielHaut, Palette.Encre,
            };

            Quaternion rotation = Quaternion.LookRotation(outward);
            Vector3 along = rotation * Vector3.right;
            int seats = Mathf.FloorToInt(length / seatSpacing) - 1;

            // Le public est fusionné en quelques groupes ; chacun saute d'un bloc quand il s'exclame.
            bool merged = CrowdMesh.Material != null;
            var crowd = new CrowdMesh[CrowdGroups];
            for (int i = 0; i < crowd.Length; i++)
            {
                crowd[i] = new CrowdMesh();
            }

            for (int tier = 0; tier < tiers; tier++)
            {
                float top = baseHeight + rise * (tier + 1);
                Vector3 center = inner + outward * (depth * (tier + 0.5f));
                CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Marche " + (tier + 1), center + Vector3.up * (top * 0.5f),
                    rotation, new Vector3(length, top, depth), tierColors[tier % tierColors.Length]);

                // Sièges par petits groupes de même couleur, avec quelques places vides.
                Color color = seatColors[0];
                for (int seat = 0; seat < seats; seat++)
                {
                    if (seat % 4 == 0)
                    {
                        color = seatColors[random.Next(seatColors.Length)];
                    }

                    if (random.Next(9) == 0)
                    {
                        continue;
                    }

                    Vector3 position = center + along * ((seat - (seats - 1) * 0.5f) * seatSpacing) + Vector3.up * (top + 0.035f);
                    Transform cushion = CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Siège", position, rotation,
                        new Vector3(0.42f, 0.07f, 0.38f), color);
                    cushion.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                    // Deux sièges sur trois sont occupés ; le spectateur regarde le court.
                    if (random.Next(Palette.Evening ? 12 : 3) != 0)
                    {
                        Color outfit = clothes[random.Next(clothes.Length)];
                        Color skin = CharacterModel.SkinTones[random.Next(CharacterModel.SkinTones.Length)];
                        Color hair = CharacterModel.HairTones[random.Next(CharacterModel.HairTones.Length)];
                        if (merged)
                        {
                            crowd[random.Next(crowd.Length)].AddSpectator(position + Vector3.up * 0.035f, -outward, outfit, skin, hair);
                        }
                        else
                        {
                            decor.Spectators.Add(CharacterModel.BuildSpectator(parent, position + Vector3.up * 0.035f, -outward,
                                outfit, skin, hair));
                        }

                        // De temps en temps, un spectateur tient une pancarte au-dessus de sa tête.
                        if (tier >= 1 && random.Next(11) == 0)
                        {
                            string text = SignTexts[decor.Signs.Count % SignTexts.Length];
                            bool brand = text == SignBuilder.DeloitteDigital;
                            Transform sign = SignBuilder.Board(parent, "Pancarte", position + Vector3.up * SignRestHeight,
                                Quaternion.LookRotation(outward), new Vector2(1.25f, 0.5f), text,
                                brand ? Palette.Encre : Palette.Blanc, brand ? Palette.Blanc : Palette.Encre);
                            decor.Signs.Add(sign);
                        }
                    }
                }
            }

            for (int i = 0; i < crowd.Length; i++)
            {
                Transform group = crowd[i].Build(parent, "Public " + (i + 1));
                if (group != null)
                {
                    decor.Spectators.Add(group);
                    decor.CrowdArms.Add(crowd[i].Arms);
                    decor.CrowdRestArms.Add(crowd[i].RestArms);
                }
            }

            float wallHeight = baseHeight + rise * tiers + 0.9f;
            CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Mur de fond",
                inner + outward * (depth * tiers + 0.1f) + Vector3.up * (wallHeight * 0.5f), rotation,
                new Vector3(length, wallHeight, 0.2f), wallColor);
        }

        /// <summary>Arbres ronds derrière les tribunes, avec quelques peupliers : le ciel reste visible entre eux.</summary>
        static void BuildStadiumTrees(Transform parent)
        {
            var lindens = new[]
            {
                new Vector2(-18f, -6f), new Vector2(-19.5f, 6f), new Vector2(-18f, 18f), new Vector2(-20f, 30f),
                new Vector2(18f, -1f), new Vector2(19.5f, 10f), new Vector2(18f, 21f), new Vector2(20f, 32f),
                new Vector2(-11f, 39f), new Vector2(-1f, 40f), new Vector2(9f, 39f),
                new Vector2(-19.5f, -18f), new Vector2(-18f, -30f), new Vector2(19f, -12f), new Vector2(18f, -24f),
                new Vector2(20f, -34f), new Vector2(-10f, -39f), new Vector2(0f, -40f), new Vector2(10f, -39f),
            };

            var random = new System.Random(7);
            foreach (Vector2 spot in lindens)
            {
                float k = 0.9f + 0.25f * (float)random.NextDouble();
                Part(PrimitiveType.Cylinder, parent, "Tronc", new Vector3(spot.x, 1.5f, spot.y), new Vector3(0.6f, 1.5f, 0.6f), Palette.Tronc);
                Part(PrimitiveType.Sphere, parent, "Feuillage", new Vector3(spot.x, 2.6f + 2.75f * k, spot.y),
                    new Vector3(6f * k, 5.5f * k, 6f * k), Palette.Tilleul);
            }

            foreach (float end in Ends)
            {
                foreach (float x in new[] { -15.5f, -6f, 4f, 14.5f })
                {
                    Part(PrimitiveType.Cylinder, parent, "Tronc", new Vector3(x, 1.2f, end * 44f), new Vector3(0.5f, 1.2f, 0.5f), Palette.Tronc);
                    Part(PrimitiveType.Capsule, parent, "Feuillage", new Vector3(x, 6f, end * 44f), new Vector3(3.2f, 4.2f, 3.2f), Palette.Peuplier);
                }
            }
        }

        // ---------------------------------------------------------------- Mobilier

        /// <summary>Trois marches en bois le long du court, sans spectateurs, avec des coussins.</summary>
        static void BuildBleachers(Transform parent)
        {
            float[] stepX = { -8.6f, -9.5f, -10.4f };
            float[] stepTop = { 0.45f, 0.9f, 1.35f };
            Color[] stepColors = { Palette.BoisClair, Palette.BoisMiel, Palette.BoisClair };
            for (int i = 0; i < 3; i++)
            {
                CourtBuilder.Box(parent, "Marche " + (i + 1), new Vector3(stepX[i], stepTop[i] * 0.5f, 0f),
                    new Vector3(0.9f, stepTop[i], 14f), stepColors[i]);
            }

            Color[] cushionColors = { Palette.Corail, Palette.Turquoise, Palette.CremeChaude, Palette.Rose, Palette.Lavande };
            var random = new System.Random(7);
            for (int i = 0; i < 16; i++)
            {
                int step = random.Next(3);
                CourtBuilder.Box(parent, "Coussin", new Vector3(stepX[step], stepTop[step] + 0.035f, -6.3f + 0.84f * i),
                    new Vector3(0.42f, 0.07f, 0.38f), cushionColors[i % cushionColors.Length]);
            }
        }

        static void BuildParasols(Transform parent)
        {
            const float x = 9.6f;
            float[] spots = { -5f, 1f, 7f };
            Color[] canvas = { Palette.Corail, Palette.CremeChaude, Palette.Turquoise };
            for (int i = 0; i < spots.Length; i++)
            {
                float z = spots[i];
                Part(PrimitiveType.Cylinder, parent, "Mât", new Vector3(x, 1.25f, z), new Vector3(0.07f, 1.25f, 0.07f), Palette.BoisFonce);
                Part(PrimitiveType.Cylinder, parent, "Toile basse", new Vector3(x, 2.42f, z), new Vector3(2.6f, 0.05f, 2.6f), canvas[i]);
                Part(PrimitiveType.Cylinder, parent, "Toile haute", new Vector3(x, 2.54f, z), new Vector3(1.5f, 0.07f, 1.5f), canvas[i]);
                Part(PrimitiveType.Sphere, parent, "Pommeau", new Vector3(x, 2.66f, z), Vector3.one * 0.16f, Palette.Creme);
                Part(PrimitiveType.Cylinder, parent, "Table", new Vector3(x, 0.74f, z), new Vector3(0.9f, 0.02f, 0.9f), Palette.BoisClair);
                Part(PrimitiveType.Cylinder, parent, "Tabouret", new Vector3(x, 0.225f, z - 0.75f), new Vector3(0.36f, 0.225f, 0.36f), Palette.BoisMiel);
                Part(PrimitiveType.Cylinder, parent, "Tabouret", new Vector3(x, 0.225f, z + 0.75f), new Vector3(0.36f, 0.225f, 0.36f), Palette.BoisMiel);
            }
        }

        /// <summary>Chaise d'arbitre vide, dans l'axe du filet.</summary>
        static void BuildUmpireChair(Transform parent)
        {
            const float x = 7.05f;
            foreach (float dx in new[] { -0.3f, 0.3f })
            {
                foreach (float dz in new[] { -0.3f, 0.3f })
                {
                    CourtBuilder.Box(parent, "Montant", new Vector3(x + dx, 0.95f, dz), new Vector3(0.06f, 1.9f, 0.06f), Palette.BoisClair);
                }
            }

            foreach (float y in new[] { 0.5f, 1f, 1.5f })
            {
                CourtBuilder.Box(parent, "Barreau", new Vector3(x, y, -0.3f), new Vector3(0.6f, 0.04f, 0.04f), Palette.BoisClair);
            }

            CourtBuilder.Box(parent, "Assise", new Vector3(x, 1.9f, 0f), new Vector3(0.7f, 0.06f, 0.7f), Palette.Creme);
            CourtBuilder.Box(parent, "Dossier", new Vector3(x + 0.32f, 2.25f, 0f), new Vector3(0.06f, 0.7f, 0.7f), Palette.Creme);
        }

        // ---------------------------------------------------------------- Lampions

        /// <summary>
        /// Guirlandes de lampions : des sphères émissives, aucune source de lumière réelle.
        /// Jamais de jaune ni de vert : la balle reste le seul objet jaune-vert de la scène.
        /// </summary>
        static void BuildLanterns(DecorVisual decor, Transform parent, float x)
        {
            // Le soir, une guirlande d'ampoules blanc chaud ; le jour, des lampions de couleur.
            Color warm = Palette.Hex(0xFFE2A6);
            Color[] colors = Palette.Evening
                ? new[] { warm, Palette.Hex(0xFFD98F), warm, Palette.Hex(0xFFEBC2) }
                : new[] { Palette.Corail, Palette.CremeChaude, Palette.Turquoise, Palette.Rose };
            decor.LanternColors = colors;
            decor.LanternMaterials = new Material[colors.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                // Un matériau par couleur, propre au décor : son émission pulse à la fin d'un set.
                // Plus le lampion éclaire, moins il renvoie la lumière du soleil : sa couleur reste franche.
                Color body = colors[i] * (1f - 0.85f * decor.LanternGlow);
                body.a = 1f;
                decor.LanternMaterials[i] = Palette.NewLumineux(body, colors[i] * decor.LanternGlow);
            }

            float[] postZ = { -19f, 0f, 19f };
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float z in postZ)
                {
                    Part(PrimitiveType.Cylinder, parent, "Poteau de guirlande", new Vector3(side * x, 2.8f, z),
                        new Vector3(0.14f, 2.8f, 0.14f), Palette.BoisFonce);
                }
            }

            int index = 0;
            foreach (float side in new[] { -1f, 1f })
            {
                for (int span = 0; span < 2; span++)
                {
                    Garland(decor, parent, new Vector3(side * x, GarlandHeight, postZ[span]),
                        new Vector3(side * x, GarlandHeight, postZ[span + 1]), 0.7f, 8, ref index);
                }
            }

            // Aucune guirlande en travers du court : elle couperait la vue de l'un des deux camps.
        }

        static void Garland(DecorVisual decor, Transform parent, Vector3 from, Vector3 to, float sag, int lanterns, ref int index)
        {
            // Câble : des segments droits tendus le long de la courbe.
            for (int i = 0; i < CableSegments; i++)
            {
                Vector3 a = CablePoint(from, to, sag, i / (float)CableSegments);
                Vector3 b = CablePoint(from, to, sag, (i + 1) / (float)CableSegments);
                CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Câble", (a + b) * 0.5f,
                    Quaternion.LookRotation(b - a), new Vector3(0.02f, 0.02f, (b - a).magnitude), Palette.Encre);
            }

            for (int i = 0; i < lanterns; i++)
            {
                var pivot = new GameObject("Lampion").transform;
                pivot.SetParent(parent, false);
                pivot.localPosition = CablePoint(from, to, sag, (i + 0.5f) / lanterns);

                Material material = decor.LanternMaterials[index % decor.LanternMaterials.Length];
                Transform globe = CourtBuilder.Primitive(PrimitiveType.Sphere, pivot, "Globe", new Vector3(0f, -LanternDrop, 0f),
                    Quaternion.identity, Vector3.one * LanternDiameter, material);
                globe.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Part(PrimitiveType.Cylinder, pivot, "Capuchon", new Vector3(0f, -LanternDrop + LanternDiameter * 0.5f + 0.015f, 0f),
                    new Vector3(0.1f, 0.03f, 0.1f), Palette.Encre);

                decor.LanternPivots.Add(pivot);
                index++;
            }
        }

        static Vector3 CablePoint(Vector3 from, Vector3 to, float sag, float u)
        {
            Vector3 point = Vector3.Lerp(from, to, u);
            point.y -= sag * 4f * u * (1f - u);
            return point;
        }

        // ---------------------------------------------------------------- Lointain et ciel

        static void BuildDistance(Transform parent, bool day)
        {
            // Les nuages sont au-delà de la brume : leur matériau ne doit pas la subir.
            Material cloud = Palette.Voile(day ? Palette.NuageJour : Palette.Nuage);
            Vector3[] centers = day
                ? new[]
                {
                    new Vector3(-70f, 13f, 125f), new Vector3(20f, 15f, 125f), new Vector3(80f, 12f, 125f),
                    new Vector3(-25f, 17f, 140f), new Vector3(52f, 18f, 145f),
                }
                : new[] { new Vector3(-70f, 12f, 125f), new Vector3(20f, 13f, 125f), new Vector3(80f, 11f, 125f) };
            var sizes = new[] { new Vector3(14f, 2.2f, 4f), new Vector3(20f, 3f, 4f), new Vector3(17f, 2.6f, 4f) };

            foreach (float end in Ends)
            {
                // Le paysage de l'autre bout est le même, retourné : chaque vue a ses collines à gauche et à droite.
                Part(PrimitiveType.Sphere, parent, "Colline proche", new Vector3(-55f * end, -2f, 110f * end), new Vector3(120f, 22f, 40f), Palette.CollineProche);
                Part(PrimitiveType.Sphere, parent, "Colline lointaine", new Vector3(45f * end, -3f, 120f * end), new Vector3(150f, 30f, 40f), Palette.CollineLointaine);

                foreach (Vector3 center in centers)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 position = center + new Vector3((i - 1) * 6f, i == 1 ? 0.6f : 0f, 0f);
                        Transform puff = CourtBuilder.Primitive(PrimitiveType.Sphere, parent, "Nuage",
                            new Vector3(position.x * end, position.y, position.z * end), Quaternion.identity, sizes[i], cloud);
                        Palette.AsVeil(puff.GetComponent<Renderer>(), cloud);
                    }
                }
            }
        }

        /// <summary>
        /// Ciel : un grand panneau dressé à chaque bout du paysage, peint d'un dégradé. Valable parce
        /// que les caméras regardent toujours dans l'axe du court ; l'horizon est à hauteur d'œil.
        /// </summary>
        static void BuildSky(Transform parent, bool day)
        {
            Color horizon = day ? Palette.CielJourHorizon : Palette.CrepusculeHorizon;
            Color middle = day ? Color.Lerp(Palette.CielJourHorizon, Palette.CielJourHaut, 0.45f) : Palette.CrepusculeMilieu;
            Color top = day ? Palette.CielJourHaut : Palette.CrepusculeHaut;

            // Un pixel par mètre de hauteur, de -40 m à 216 m.
            const int height = 256;
            const float bottom = -40f;
            var texture = new Texture2D(4, height, TextureFormat.RGBA32, false)
            {
                name = "Dégradé du ciel",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color[4 * height];
            for (int y = 0; y < height; y++)
            {
                float altitude = bottom + y;
                Color color = altitude <= 8f
                    ? horizon
                    : altitude <= 22f
                        ? Color.Lerp(horizon, middle, Mathf.InverseLerp(8f, 22f, altitude))
                        : Color.Lerp(middle, top, Mathf.InverseLerp(22f, 60f, altitude));
                for (int x = 0; x < 4; x++)
                {
                    pixels[y * 4 + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, true);

            Material material = Palette.NewVoile(Color.white);
            material.name = "Ciel";
            material.mainTexture = texture;

            // Dessiné en premier, derrière tout le reste.
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Background;

            foreach (float end in Ends)
            {
                Transform sky = CourtBuilder.Primitive(PrimitiveType.Quad, parent, "Ciel",
                    new Vector3(0f, bottom + height * 0.5f, end * SkyDistance),
                    Quaternion.LookRotation(Vector3.forward * end), new Vector3(900f, height, 1f), material);
                Palette.AsVeil(sky.GetComponent<Renderer>(), material);
            }
        }

        /// <summary>Distance du filet aux panneaux du ciel. Les caméras doivent voir au moins jusque-là.</summary>
        public const float SkyDistance = 156f;
    }

    /// <summary>
    /// Anime le décor : balancement des lampions, pulsation de leur lumière à la fin d'un set,
    /// public qui sautille et lève ses pancartes quand il s'exclame.
    /// </summary>
    public sealed class DecorAnimator : MonoBehaviour
    {
        const float SwayDegrees = 3f;
        const float SwayFrequency = 0.4f;
        const float PulseDuration = 1.5f;
        const float PulseGlow = 1.6f;

        const float CheerDuration = 1.4f;
        const float CheerHeight = 0.14f;

        DecorVisual decor;
        float pulseStart = -10f;
        bool pulsing;
        float[] seatHeights;
        float[] signHeights;
        float cheerStart = -10f;
        float cheerStrength = 1f;
        float cheerDuration = CheerDuration;
        bool cheering;

        public void Init(DecorVisual visual)
        {
            decor = visual;
            seatHeights = new float[decor.Spectators.Count];
            for (int i = 0; i < seatHeights.Length; i++)
            {
                seatHeights[i] = decor.Spectators[i].localPosition.y;
            }

            signHeights = new float[decor.Signs.Count];
            for (int i = 0; i < signHeights.Length; i++)
            {
                signHeights[i] = decor.Signs[i].localPosition.y;
            }
        }

        /// <summary>Le public s'exclame : il sautille et lève ses pancartes.</summary>
        /// <param name="strength">1 : fin d'un point ordinaire ; 2 et plus : gros point, jeu, set.</param>
        public void Cheer(float strength = 1f)
        {
            cheerStart = Time.time;
            cheerStrength = Mathf.Max(0.2f, strength);
            cheerDuration = CheerDuration * Mathf.Lerp(0.85f, 1.9f, Mathf.InverseLerp(1f, 3f, cheerStrength));
            cheering = true;

            // Gros point : les bras se lèvent.
            ShowArms(cheerStrength >= ArmsStrength);
        }

        /// <summary>Force d'exclamation à partir de laquelle le public lève les bras.</summary>
        const float ArmsStrength = 1.9f;

        bool armsShown;

        void ShowArms(bool shown)
        {
            if (shown == armsShown)
            {
                return;
            }

            armsShown = shown;
            foreach (GameObject arms in decor.CrowdArms)
            {
                arms.SetActive(shown);
            }

            foreach (GameObject arms in decor.CrowdRestArms)
            {
                arms.SetActive(!shown);
            }
        }

        /// <summary>Écourte l'exclamation en cours (la célébration a été passée, ou le point suivant commence).</summary>
        public void Calm()
        {
            if (cheering)
            {
                cheerDuration = Mathf.Min(cheerDuration, Time.time - cheerStart + 0.35f);
            }
        }

        /// <summary>Fait pulser la lumière de tous les lampions trois fois en 1,5 s.</summary>
        public void Pulse()
        {
            pulseStart = Time.time;
            pulsing = true;
        }

        void Update()
        {
            if (decor == null)
            {
                return;
            }

            float time = Time.time;
            for (int i = 0; i < decor.LanternPivots.Count; i++)
            {
                float angle = SwayDegrees * Mathf.Sin(2f * Mathf.PI * SwayFrequency * time + i * 1.7f);
                decor.LanternPivots[i].localRotation = Quaternion.Euler(angle, 0f, angle * 0.6f);
            }

            if (cheering)
            {
                // Chaque spectateur sautille à son rythme ; le mouvement s'éteint doucement.
                float elapsed = time - cheerStart;
                float cheer = elapsed / cheerDuration;
                cheering = cheer < 1f;
                if (cheer > 0.8f)
                {
                    ShowArms(false);
                }

                float fade = cheering ? Mathf.Clamp01((1f - cheer) * 2.5f) : 0f;
                float jump = CheerHeight * Mathf.Min(cheerStrength, 2.6f) * fade;
                for (int i = 0; i < seatHeights.Length; i++)
                {
                    Transform spectator = decor.Spectators[i];
                    Vector3 position = spectator.localPosition;
                    position.y = seatHeights[i] + jump * Mathf.Abs(Mathf.Sin(elapsed * (7f + i % 5) + i * 0.9f));
                    spectator.localPosition = position;
                }

                // Les pancartes montent au-dessus des têtes et s'agitent.
                float raise = Mathf.Clamp01(elapsed / 0.25f) * fade;
                for (int i = 0; i < signHeights.Length; i++)
                {
                    Transform sign = decor.Signs[i];
                    Vector3 position = sign.localPosition;
                    position.y = signHeights[i] + raise * (0.75f + 0.12f * Mathf.Sin(elapsed * 9f + i * 1.3f));
                    sign.localPosition = position;
                }
            }

            if (!pulsing)
            {
                return;
            }

            float progress = (time - pulseStart) / PulseDuration;
            pulsing = progress < 1f;
            float wave = pulsing ? 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * 3f * progress) : 0f;
            SetGlow(Mathf.Lerp(decor.LanternGlow, PulseGlow, wave));
        }

        void SetGlow(float glow)
        {
            for (int i = 0; i < decor.LanternMaterials.Length; i++)
            {
                decor.LanternMaterials[i].SetColor("_EmissionColor", decor.LanternColors[i] * glow);
            }
        }
    }
}
