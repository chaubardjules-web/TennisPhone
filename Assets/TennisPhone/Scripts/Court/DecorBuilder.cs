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

        /// <summary>Matière des ampoules des guirlandes du soir : leur force pulse à la fin d'un set.</summary>
        public Material BulbMaterial;

        /// <summary>Émission d'un lampion au repos, en part de sa couleur.</summary>
        public float LanternGlow;

        /// <summary>Spectateurs assis dans les tribunes : ils sautent de joie à la fin d'un point.</summary>
        public readonly List<Transform> Spectators = new List<Transform>();

        /// <summary>Bras levés du public, un objet par groupe : montrés seulement quand il s'exclame fort.</summary>
        public readonly List<GameObject> CrowdArms = new List<GameObject>();
        public readonly List<GameObject> CrowdRestArms = new List<GameObject>();

        /// <summary>Pancartes tenues par le public : elles se lèvent quand il s'exclame.</summary>
        public readonly List<Transform> Signs = new List<Transform>();

        /// <summary>Éclairs d'appareils photo : quelques halos, déplacés et allumés un instant dans le public.</summary>
        public readonly List<GameObject> Flashes = new List<GameObject>();

        /// <summary>Places du public où un éclair peut partir.</summary>
        public readonly List<Vector3> FlashSpots = new List<Vector3>();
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

            if (!day && BuildNight(decor, root))
            {
                return decor;
            }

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
                BuildSimpleFloodlights(Group(root, "Projecteurs"));
            }

            BuildDistance(Group(root, "Lointain"), day);
            BuildSky(Group(root, "Ciel"), day);
            return decor;
        }

        // ---------------------------------------------------------------- Stade de nuit

        /// <summary>Écart entre deux spectateurs d'un même rang, et taille de leur silhouette.</summary>
        const float SeatPitch = 0.3f;
        const float SpectatorHeight = 0.86f;
        const float SpectatorWidth = 0.344f;

        /// <summary>Cases de l'image du public : 10 par rangée, 2 rangées, 204 points de large sur 2048.</summary>
        const int CrowdColumns = 10;
        const int CrowdRows = 2;
        const float CrowdCellWidth = 204f / 2048f;

        /// <summary>Part basse de la case occupée par un spectateur assis (le haut sert aux bras levés).</summary>
        const float SeatedPart = 0.79f;

        /// <summary>
        /// Le stade validé : tribunes en bois pleines de monde sur les quatre côtés, mur de toile
        /// verte et rambarde au pied, guirlandes d'ampoules en haut, rideau d'arbres, ciel de
        /// crépuscule et quatre mâts de projecteurs. Renvoie false si les images du public
        /// manquent : le décor simple prend alors le relais.
        /// </summary>
        static bool BuildNight(DecorVisual decor, Transform root)
        {
            Texture2D seatedImage = Textures.Load("public_assis", false);
            Texture2D crowdImage = Textures.Load("public", false);
            Material seated = Palette.NewSprite(seatedImage, Palette.Hex(0xC9AE92), 0.35f, 0.72f);
            Material crowd = Palette.NewCrowd(crowdImage, Palette.Hex(0xC9AE92), 0.35f, 0.72f);
            if (seated == null || crowd == null)
            {
                return false;
            }

            seated.SetFloat("_Saturation", 0.62f);
            crowd.SetFloat("_Saturation", 0.66f);
            crowd.SetFloat("_SeatedPart", SeatedPart);
            crowd.SetFloat("_CellHeight", 1f / CrowdRows);
            Material crowdBody = Palette.NewCrowdBody(crowdImage, Palette.Hex(0xC9AE92), 0.35f, 0.45f);
            if (crowdBody != null)
            {
                crowdBody.SetFloat("_Saturation", 0.66f);
            }


            decor.LanternMaterials = new Material[0];
            decor.LanternColors = new Color[0];
            decor.LanternGlow = 1f;

            Material wood = Palette.NewWorldTex(Palette.Hex(0xC98F58), Textures.Wood, 1f);
            Material darkWood = Palette.NewWorldTex(Palette.Hex(0x8A5D3A), Textures.Wood, 1f);
            Material canvas = Palette.NewWorldTex(Palette.Hex(0x23624B), Textures.Canvas, 5f);
            var night = new NightParts
            {
                Wood = wood, DarkWood = darkWood, Canvas = canvas, Seated = seated, Crowd = crowd, CrowdBody = crowdBody,
                Stairs = Palette.NewWorldTex(Palette.Hex(0xE2B27C), Textures.Wood, 1f),
            };

            // Sol : le gazon jusqu'au pied des tribunes, puis un pré sombre.
            Transform lawn = CourtBuilder.Box(root, "Gazon", new Vector3(0f, -0.07f, 0f), new Vector3(34f, 0.1f, 58f), Palette.Court);
            lawn.GetComponent<Renderer>().sharedMaterial = Palette.Ground;
            CourtBuilder.Box(root, "Pré", new Vector3(0f, -0.13f, 0f), new Vector3(360f, 0.1f, 420f), Palette.Hex(0x16301F));

            var random = new System.Random(7);
            Transform stands = Group(root, "Tribunes");
            foreach (float side in new[] { -1f, 1f })
            {
                NightStand(decor, night, Group(stands, side < 0f ? "Tribune de gauche" : "Tribune de droite"),
                    new Vector3(side * 8.15f, 0f, 0f), Vector3.right * side, 46f, 8, 1.05f, new[] { -11.5f, 11.5f }, 1f, random);
            }

            foreach (float end in Ends)
            {
                NightStand(decor, night, Group(stands, "Tribune du fond"), new Vector3(0f, 0f, end * BackHedgeZ),
                    Vector3.forward * end, 37f, 7, 2.3f, new[] { 0f }, 0.84f, random);
            }

            Material rail = Palette.NewSprite(Textures.Railing, Palette.Hex(0xC98445), 0.5f, 0f);
            night.Rails.Build(root, "Rambardes", rail, 1f);

            BuildBoards(Group(root, "Bandeaux"), true);
            Transform courtside = Group(root, "Bord du court");
            BuildCourtside(night, courtside);
            BuildTreeLine(Group(root, "Arbres"));
            BuildNightSky(Group(root, "Ciel"));
            BuildFloodlights(Group(root, "Projecteurs"), night.Lamps);

            decor.BulbMaterial = Palette.NewGlow(BulbIntensity);
            night.Bulbs.Build(root, "Ampoules", decor.BulbMaterial, 1f);
            night.Lamps.Build(root, "Lampes des projecteurs", Palette.NewGlow(3f), 12f);

            BuildFlags(Group(root, "Drapeaux"));

            // Éclairs d'appareils photo, éteints au repos.
            Material flash = Palette.NewGlow(5f);
            Transform flashes = Group(root, "Eclairs");
            for (int i = 0; i < FlashCount && flash != null; i++)
            {
                var one = new SpriteMesh();
                one.AddDisc(Vector3.zero, 1f, new Color(1f, 0.97f, 0.9f, 1f));
                Transform holder = one.Build(flashes, "Eclair " + (i + 1), flash, 1f);
                holder.gameObject.SetActive(false);
                decor.Flashes.Add(holder.gameObject);
            }

            // Seul ce qui est posé sur le court porte une ombre (chaise d'arbitre, bancs, juges) :
            // les ombres des tribunes coûteraient cher sans rien montrer.
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            foreach (MeshRenderer renderer in courtside.GetComponentsInChildren<MeshRenderer>())
            {
                bool flat = renderer.sharedMaterial != null && renderer.sharedMaterial.shader.name == "TennisPhone/Sprite";
                bool tent = renderer.transform.parent != null && renderer.transform.parent.name == "Tente";
                if (!flat && !tent)
                {
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }

            return true;
        }

        /// <summary>Force des ampoules des guirlandes au repos.</summary>
        public const float BulbIntensity = 1.5f;

        /// <summary>
        /// Drapeaux aux couleurs des deux camps, en haut du mur de fond des quatre tribunes : ils
        /// claquent dans le vent (shader « TennisPhone/Flag »).
        /// </summary>
        static void BuildFlags(Transform parent)
        {
            Shader shader = Shader.Find("TennisPhone/Flag");
            if (shader == null)
            {
                return;
            }

            const int columns = 14;
            const int rows = 5;
            const float width = 1.5f;
            const float height = 0.95f;
            var vertices = new Vector3[(columns + 1) * (rows + 1)];
            var uvs = new Vector2[vertices.Length];
            for (int c = 0; c <= columns; c++)
            {
                for (int r = 0; r <= rows; r++)
                {
                    int index = c * (rows + 1) + r;
                    vertices[index] = new Vector3(width * c / columns, height * r / rows, 0f);
                    uvs[index] = new Vector2(c / (float)columns, r / (float)rows);
                }
            }

            var triangles = new int[columns * rows * 6];
            int t = 0;
            for (int c = 0; c < columns; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    int a = c * (rows + 1) + r;
                    int b = a + rows + 1;
                    triangles[t++] = a;
                    triangles[t++] = a + 1;
                    triangles[t++] = b;
                    triangles[t++] = b;
                    triangles[t++] = a + 1;
                    triangles[t++] = b + 1;
                }
            }

            var mesh = new Mesh { name = "Drapeau", vertices = vertices, uv = uvs, triangles = triangles };
            mesh.RecalculateBounds();
            Bounds bounds = mesh.bounds;
            bounds.Expand(0.6f);
            mesh.bounds = bounds;

            Color[] cloths = { Palette.Framboise, Palette.Lavande, Palette.Creme, Palette.Moutarde };
            Color[] stripes = { Palette.Creme, Palette.Creme, Palette.Framboise, Palette.Encre };
            var materials = new Material[cloths.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = new Material(shader) { name = "Drapeau " + (i + 1) };
                materials[i].SetColor("_Color", cloths[i] * 0.9f);
                materials[i].SetColor("_Stripe", stripes[i] * 0.9f);
                materials[i].SetFloat("_Phase", i * 1.7f);
            }

            // Mâts : en haut du mur de fond des tribunes de côté (x = ±14,6) et de bout (z = ±31,1).
            var spots = new List<Vector3>();
            foreach (float side in new[] { -1f, 1f })
            {
                for (float z = -20f; z <= 20.01f; z += 8f)
                {
                    spots.Add(new Vector3(side * 14.6f, 5.35f, z));
                }

                for (float x = -15f; x <= 15.01f; x += 7.5f)
                {
                    spots.Add(new Vector3(x, 6.2f, side * 31.1f));
                }
            }

            Material pole = Palette.Mat(Palette.Hex(0xD9D2C2));
            for (int i = 0; i < spots.Count; i++)
            {
                const float mast = 2.6f;
                CourtBuilder.Primitive(PrimitiveType.Cylinder, parent, "Mât", spots[i] + Vector3.up * (mast * 0.5f), Quaternion.identity,
                    new Vector3(0.05f, mast * 0.5f, 0.05f), pole).GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var flag = new GameObject("Drapeau");
                flag.transform.SetParent(parent, false);
                flag.transform.localPosition = spots[i] + Vector3.up * (mast - height - 0.05f);

                // Le vent souffle du même côté pour tous : ils flottent vers +x, un peu de biais.
                flag.transform.localRotation = Quaternion.Euler(0f, -18f + (i % 3) * 6f, 0f);
                flag.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = flag.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[i % materials.Length];
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        /// <summary>Nombre d'éclairs d'appareils photo visibles au même instant, au plus.</summary>
        const int FlashCount = 16;

        /// <summary>
        /// Vrai : le public est fait de petits corps en relief (CrowdBodies) ; faux : de silhouettes
        /// plates tournées vers la caméra (SpriteMesh et shader « TennisPhone/Crowd »).
        /// </summary>
        public static bool CrowdInVolume = true;

        /// <summary>Ce que les tribunes de nuit partagent : matières et maillages communs.</summary>
        sealed class NightParts
        {
            public Material Wood;
            public Material DarkWood;
            public Material Canvas;
            public Material Stairs;
            /// <summary>Silhouettes fixes : arbitre, juges de ligne.</summary>
            public Material Seated;

            /// <summary>Le public des tribunes en silhouettes plates, animé par son shader.</summary>
            public Material Crowd;

            /// <summary>Le public des tribunes en volume ; null si son shader manque : les silhouettes le remplacent.</summary>
            public Material CrowdBody;
            public readonly SpriteMesh Rails = new SpriteMesh();
            public readonly SpriteMesh Bulbs = new SpriteMesh();
            public readonly SpriteMesh Lamps = new SpriteMesh();
        }

        /// <summary>
        /// Une tribune de nuit : mur de toile et rambarde au pied, marches en bois, un spectateur
        /// par place (une silhouette assise, et sa jumelle bras levés pour les gros points),
        /// des escaliers, un mur de fond et une guirlande d'ampoules au-dessus.
        /// </summary>
        static void NightStand(DecorVisual decor, NightParts night, Transform parent, Vector3 inner, Vector3 outward,
            float length, int tiers, float baseHeight, float[] aisles, float light, System.Random random)
        {
            const float depth = 0.78f;
            const float rise = 0.42f;
            Quaternion rotation = Quaternion.LookRotation(outward);
            Vector3 along = rotation * Vector3.right;

            // Mur de toile au pied, coiffé d'une lisse en bois, et rambarde devant le premier rang.
            Transform wall = CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Mur de toile",
                inner - outward * 0.1f + Vector3.up * (baseHeight * 0.5f), rotation, new Vector3(length, baseHeight, 0.2f), night.Canvas);
            wall.GetComponent<Renderer>().sharedMaterial = night.Canvas;
            Transform cap = CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Lisse", inner - outward * 0.1f + Vector3.up * (baseHeight + 0.03f),
                rotation, new Vector3(length, 0.06f, 0.3f), night.Wood);
            cap.GetComponent<Renderer>().sharedMaterial = night.Wood;
            Vector3 railFrom = inner - along * (length * 0.5f) + Vector3.up * (baseHeight + 0.06f) - outward * 0.02f;
            night.Rails.AddWall(railFrom, railFrom + along * length, 0.5f, new Rect(0f, 0f, length, 1f), Color.white);

            // Le public est découpé en tronçons le long de la tribune : ceux qui sont hors du
            // champ ne sont pas dessinés.
            var groups = new SpriteMesh[CrowdGroups];
            var bodies = new CrowdBodies[CrowdGroups];
            for (int i = 0; i < CrowdGroups; i++)
            {
                groups[i] = new SpriteMesh();
                bodies[i] = new CrowdBodies();
            }

            bool volume = CrowdInVolume && night.CrowdBody != null;

            int seats = Mathf.FloorToInt(length / SeatPitch) - 1;
            for (int tier = 0; tier < tiers; tier++)
            {
                float top = baseHeight + rise * (tier + 1);
                Vector3 center = inner + outward * (depth * (tier + 0.5f));
                Transform step = CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Marche " + (tier + 1), center + Vector3.up * (top * 0.5f),
                    rotation, new Vector3(length, top, depth), night.Wood);
                step.GetComponent<Renderer>().sharedMaterial = tier % 2 == 0 ? night.Wood : night.DarkWood;

                foreach (float a in aisles)
                {
                    Transform tread = CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Marche d'escalier",
                        center + along * a + outward * (depth * 0.25f) + Vector3.up * (top + rise * 0.25f), rotation,
                        new Vector3(1.1f, rise * 0.5f, depth * 0.5f), night.Wood);
                    tread.GetComponent<Renderer>().sharedMaterial = night.Stairs;
                }

                // Plus on monte, moins les projecteurs éclairent le public.
                float shade = light * Mathf.Lerp(1f, 0.74f, tier / (float)(tiers - 1));
                for (int seat = 0; seat < seats; seat++)
                {
                    float offset = (seat - (seats - 1) * 0.5f) * SeatPitch;
                    bool aisle = false;
                    foreach (float a in aisles)
                    {
                        aisle |= Mathf.Abs(offset - a) < 0.6f;
                    }

                    // Les escaliers restent libres ; une place sur quinze est vide.
                    if (aisle || random.Next(15) == 0)
                    {
                        continue;
                    }

                    // Un rang sur deux est décalé d'une demi-place, et chaque voisin d'un rien en profondeur.
                    Vector3 foot = center + along * (offset + (tier % 2) * SeatPitch * 0.5f) + Vector3.up * top
                        + outward * (-0.12f + (seat % 2) * 0.05f);
                    int person = random.Next(CrowdColumns * CrowdRows);
                    var cell = new Rect((person % CrowdColumns) * CrowdCellWidth, (CrowdRows - 1 - person / CrowdColumns) / (float)CrowdRows,
                        CrowdCellWidth, 1f / CrowdRows);
                    Rect plain = cell;
                    bool mirrored = random.Next(2) == 0;
                    if (mirrored)
                    {
                        cell = new Rect(cell.xMax, cell.y, -cell.width, cell.height);
                    }

                    float tone = shade * (0.9f + 0.14f * (float)random.NextDouble());
                    float size = 0.94f + 0.12f * (float)random.NextDouble();
                    var color = new Color(tone, tone * 0.98f, tone * 0.95f, 1f);

                    // Son tempérament : son rythme, et le bruit qu'il faut pour qu'il se lève.
                    float seed = (float)random.NextDouble();
                    float eager = 0.06f + 0.92f * (float)random.NextDouble();
                    int group = Mathf.Min(CrowdGroups - 1, seat * CrowdGroups / seats);
                    if (volume)
                    {
                        // En volume, chacun est tourné à sa façon, de quelques degrés.
                        Vector3 facing = Quaternion.Euler(0f, -12f + 24f * (float)random.NextDouble(), 0f) * -outward;
                        bodies[group].Add(foot, facing, size, plain, mirrored, tone, seed, eager);
                    }
                    else
                    {
                        groups[group].AddSpectator(foot, -outward, SpectatorWidth * size, SpectatorHeight * size, cell, color, seed, eager);
                    }

                    if ((seat * 7 + tier * 13) % 23 == 0)
                    {
                        // Un spectateur sur vingt-trois a un appareil photo.
                        decor.FlashSpots.Add(foot + Vector3.up * 0.62f - outward * 0.15f);
                    }

                    // De temps en temps, un spectateur tient une pancarte au-dessus de sa tête.
                    if (tier >= 2 && random.Next(70) == 0)
                    {
                        string text = SignTexts[decor.Signs.Count % SignTexts.Length];
                        bool brand = SignBuilder.IsBrand(text);
                        Transform sign = SignBuilder.Board(parent, "Pancarte", foot + Vector3.up * 0.95f,
                            Quaternion.LookRotation(outward), new Vector2(1.25f, 0.5f), text,
                            brand ? Palette.Encre : Palette.Blanc, brand ? Palette.Blanc : Palette.Encre);
                        decor.Signs.Add(sign);
                    }
                }
            }

            for (int i = 0; i < CrowdGroups; i++)
            {
                // Marge : un spectateur debout dépasse sa place en sautant.
                groups[i].Build(parent, "Public " + (i + 1), night.Crowd, 2.4f);
                bodies[i].Build(parent, "Public en volume " + (i + 1), night.CrowdBody);
            }

            // Mur de fond, puis la guirlande : des poteaux, un câble qui pend, une ampoule tous les 60 cm.
            float wallHeight = baseHeight + rise * tiers + 1f;
            Vector3 back = inner + outward * (depth * tiers + 0.1f);
            Transform backWall = CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Mur de fond", back + Vector3.up * (wallHeight * 0.5f),
                rotation, new Vector3(length, wallHeight, 0.2f), night.DarkWood);
            backWall.GetComponent<Renderer>().sharedMaterial = night.DarkWood;

            const float postHeight = 1.5f;
            int spans = Mathf.Max(1, Mathf.RoundToInt(length / 7.6f));
            float span = length / spans;
            var warm = new Color(1f, 0.82f, 0.5f, 1f);
            for (int i = 0; i <= spans; i++)
            {
                Vector3 foot = back + along * (-length * 0.5f + i * span) + Vector3.up * wallHeight;
                CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Poteau de guirlande", foot + Vector3.up * (postHeight * 0.5f),
                    rotation, new Vector3(0.09f, postHeight, 0.09f), Palette.BoisFonce);
                if (i == spans)
                {
                    break;
                }

                Vector3 from = foot + Vector3.up * postHeight;
                Vector3 to = from + along * span;
                int bulbs = Mathf.RoundToInt(span / 0.95f);
                for (int b = 0; b < bulbs; b++)
                {
                    night.Bulbs.AddDisc(CablePoint(from, to, 0.55f, (b + 0.5f) / bulbs), 1.15f, warm);
                }

                for (int c = 0; c < CableSegments; c++)
                {
                    Vector3 a = CablePoint(from, to, 0.55f, c / (float)CableSegments);
                    Vector3 b = CablePoint(from, to, 0.55f, (c + 1) / (float)CableSegments);
                    CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Câble", (a + b) * 0.5f + Vector3.up * 0.05f,
                        Quaternion.LookRotation(b - a), new Vector3(0.02f, 0.02f, (b - a).magnitude), Palette.Encre);
                }
            }
        }

        /// <summary>Poutre droite entre deux points.</summary>
        static Transform Beam(Transform parent, string name, Vector3 from, Vector3 to, float thickness, Material material)
        {
            return CourtBuilder.Primitive(PrimitiveType.Cube, parent, name, (from + to) * 0.5f,
                Quaternion.LookRotation(to - from), new Vector3(thickness, thickness, (to - from).magnitude), material);
        }

        static Transform Block(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            return CourtBuilder.Primitive(PrimitiveType.Cube, parent, name, center, Quaternion.identity, size, material);
        }

        /// <summary>Case de l'image du public pour le spectateur numéro « person ».</summary>
        static Rect CrowdCell(int person)
        {
            return new Rect((person % CrowdColumns) * CrowdCellWidth, (CrowdRows - 1 - person / CrowdColumns) / (float)CrowdRows,
                CrowdCellWidth, 1f / CrowdRows);
        }

        /// <summary>
        /// Ce qui entoure le court pendant un vrai match : la chaise d'arbitre et son arbitre,
        /// les bancs des joueurs avec leurs sacs, les juges de ligne au pied du mur du fond,
        /// une tente blanche dans chaque tribune de côté.
        /// </summary>
        static void BuildCourtside(NightParts night, Transform parent)
        {
            Material wood = night.Wood;
            Material trousers = Palette.Mat(Palette.Hex(0x1E2A44));
            Material white = Palette.Mat(Palette.Hex(0xF4F1EA));
            var people = new SpriteMesh();

            // Chaise d'arbitre : haute, en bois, pieds écartés, échelle derrière, dans l'axe du filet.
            Transform chair = Group(parent, "Chaise d'arbitre");
            var c = new Vector3(7.08f, 0f, 0f);
            const float seat = 1.86f;
            foreach (float dz in new[] { -1f, 1f })
            {
                Vector3 frontFoot = c + new Vector3(-0.56f, 0f, dz * 0.47f);
                Vector3 backFoot = c + new Vector3(0.5f, 0f, dz * 0.47f);
                Vector3 frontTop = c + new Vector3(-0.3f, seat, dz * 0.35f);
                Vector3 backTop = c + new Vector3(0.32f, seat, dz * 0.35f);
                Beam(chair, "Pied", frontFoot, frontTop, 0.075f, wood);
                Beam(chair, "Pied", backFoot, backTop, 0.075f, wood);
                Beam(chair, "Croisillon", Vector3.Lerp(frontFoot, frontTop, 0.12f), Vector3.Lerp(backFoot, backTop, 0.8f), 0.05f, wood);
                Beam(chair, "Traverse", Vector3.Lerp(frontFoot, frontTop, 0.5f), Vector3.Lerp(backFoot, backTop, 0.5f), 0.05f, wood);
                Beam(chair, "Accoudoir", c + new Vector3(-0.3f, seat + 0.3f, dz * 0.36f), c + new Vector3(0.34f, seat + 0.3f, dz * 0.36f), 0.06f, wood);
                Beam(chair, "Montant d'accoudoir", c + new Vector3(-0.28f, seat, dz * 0.36f), c + new Vector3(-0.28f, seat + 0.3f, dz * 0.36f), 0.05f, wood);
            }

            for (int rung = 1; rung <= 5; rung++)
            {
                float u = rung / 6f;
                float x = Mathf.Lerp(0.5f, 0.32f, u);
                float z = Mathf.Lerp(0.47f, 0.35f, u);
                Beam(chair, "Barreau d'échelle", c + new Vector3(x, seat * u, -z), c + new Vector3(x, seat * u, z), 0.05f, wood);
            }

            Block(chair, "Assise", c + new Vector3(0.01f, seat + 0.03f, 0f), new Vector3(0.7f, 0.07f, 0.78f), wood);
            Block(chair, "Dossier", c + new Vector3(0.35f, seat + 0.42f, 0f), new Vector3(0.06f, 0.74f, 0.78f), wood);
            Block(chair, "Repose-pieds", c + new Vector3(-0.42f, seat - 0.5f, 0f), new Vector3(0.32f, 0.05f, 0.78f), wood);
            Block(chair, "Tablette", c + new Vector3(-0.2f, seat + 0.32f, 0.44f), new Vector3(0.3f, 0.03f, 0.2f), white);

            // L'arbitre : une silhouette assise, ses jambes vers le court.
            people.AddStanding(c + new Vector3(0.08f, seat + 0.05f, 0f), Vector3.left, SpectatorWidth * 1.06f, SpectatorHeight * 1.06f,
                CrowdCell(3), new Color(0.92f, 0.9f, 0.86f, 1f));
            foreach (float dz in new[] { -0.11f, 0.11f })
            {
                Beam(chair, "Cuisse de l'arbitre", c + new Vector3(0.06f, seat + 0.14f, dz), c + new Vector3(-0.36f, seat + 0.12f, dz), 0.15f, trousers);
                Beam(chair, "Jambe de l'arbitre", c + new Vector3(-0.36f, seat + 0.12f, dz), c + new Vector3(-0.42f, seat - 0.44f, dz), 0.12f, trousers);
                Block(chair, "Chaussure de l'arbitre", c + new Vector3(-0.47f, seat - 0.44f, dz), new Vector3(0.24f, 0.08f, 0.1f), white);
            }

            // Bancs des joueurs, de chaque côté de la chaise, contre le mur : un sac, une serviette, une glacière.
            Color[] bags = { Palette.Hex(0xC6352F), Palette.Hex(0x274C9C) };
            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? -3.4f : 3.4f;
                Transform bench = Group(parent, "Banc");
                Block(bench, "Assise", new Vector3(7.42f, 0.45f, z), new Vector3(0.46f, 0.06f, 1.9f), wood);
                Block(bench, "Dossier", new Vector3(7.66f, 0.78f, z), new Vector3(0.06f, 0.36f, 1.9f), wood);
                foreach (float dz in new[] { -0.8f, 0.8f })
                {
                    Block(bench, "Pied", new Vector3(7.42f, 0.22f, z + dz), new Vector3(0.42f, 0.44f, 0.07f), wood);
                }

                Block(bench, "Sac", new Vector3(7.4f, 0.64f, z + 0.45f), new Vector3(0.36f, 0.32f, 0.72f), Palette.Mat(bags[i]));
                Block(bench, "Serviette", new Vector3(7.4f, 0.5f, z - 0.4f), new Vector3(0.4f, 0.05f, 0.5f), white);
                Block(bench, "Glacière", new Vector3(7.45f, 0.24f, z - (i == 0 ? -1.35f : 1.35f)), new Vector3(0.42f, 0.48f, 0.56f), white);
                Block(bench, "Couvercle", new Vector3(7.45f, 0.5f, z - (i == 0 ? -1.35f : 1.35f)), new Vector3(0.44f, 0.05f, 0.58f), Palette.Mat(Palette.Hex(0x2E63B8)));
            }

            // Juges de ligne : assis au pied du mur du fond, dans les coins, en tenue sombre.
            var uniform = new Color(0.34f, 0.4f, 0.62f, 1f);
            int judge = 0;
            foreach (float end in Ends)
            {
                foreach (float x in new[] { -7.2f, -5.9f, 5.9f, 7.2f })
                {
                    var foot = new Vector3(x, 0f, end * (BackHedgeZ - 0.62f));
                    Transform stool = Group(parent, "Juge de ligne");
                    Block(stool, "Chaise", foot + new Vector3(0f, 0.23f, 0f), new Vector3(0.42f, 0.46f, 0.42f), wood);
                    people.AddStanding(foot + new Vector3(0f, 0.44f, 0f), Vector3.back * end, SpectatorWidth, SpectatorHeight,
                        CrowdCell(5 + (judge++ * 3) % 12), uniform);
                    foreach (float dx in new[] { -0.1f, 0.1f })
                    {
                        Vector3 knee = foot + new Vector3(dx, 0.52f, -end * 0.4f);
                        Beam(stool, "Cuisse", foot + new Vector3(dx, 0.54f, 0f), knee, 0.14f, trousers);
                        Beam(stool, "Jambe", knee, knee + new Vector3(0f, -0.5f, 0f), 0.12f, trousers);
                    }
                }
            }

            people.Build(parent, "Arbitre et juges", night.Seated, 2f);

            // Tente blanche en haut de chaque tribune de côté, vers le camp de droite pour l'une, de gauche pour l'autre.
            foreach (float side in new[] { -1f, 1f })
            {
                Transform tent = Group(parent, "Tente");
                float z = -side * 15f;
                float front = side * 11.8f;
                float back = side * 14.3f;
                foreach (float dz in new[] { -2.1f, 2.1f })
                {
                    Beam(tent, "Poteau", new Vector3(front, 3.1f, z + dz), new Vector3(front, 6.5f, z + dz), 0.09f, white);
                    Beam(tent, "Poteau", new Vector3(back, 4.4f, z + dz), new Vector3(back, 6.5f, z + dz), 0.09f, white);
                }

                // Toit à deux pans.
                var ridge = new Vector3((front + back) * 0.5f, 7.35f, z);
                foreach (float edge in new[] { front - side * 0.3f, back + side * 0.3f })
                {
                    Vector3 low = new Vector3(edge, 6.5f, z);
                    Transform pan = CourtBuilder.Primitive(PrimitiveType.Cube, tent, "Pan de toit", (low + ridge) * 0.5f,
                        Quaternion.LookRotation(Vector3.forward, Vector3.Cross(Vector3.forward, ridge - low)),
                        new Vector3((ridge - low).magnitude, 0.07f, 4.8f), white);
                    pan.GetComponent<Renderer>().sharedMaterial = white;
                }

                Block(tent, "Lambrequin", new Vector3(front - side * 0.3f, 6.36f, z), new Vector3(0.05f, 0.3f, 4.8f), white);
            }
        }

        /// <summary>Rideau d'arbres derrière les tribunes, sur les quatre côtés : une image répétée en miroir.</summary>
        static void BuildTreeLine(Transform parent)
        {
            Texture2D image = Textures.Load("arbres", true);
            if (image == null)
            {
                return;
            }

            image.wrapModeU = TextureWrapMode.Mirror;
            image.wrapModeV = TextureWrapMode.Clamp;
            Material material = Palette.NewSprite(image, Color.white, 0.5f, 0f);
            if (material != null)
            {
                // Les cimes se balancent doucement.
                material.SetFloat("_Wind", 0.022f);
            }

            var trees = new SpriteMesh();
            const float height = 12.5f;
            const float tile = 25f;
            var near = new Color(0.4f, 0.45f, 0.42f, 1f);
            var far = new Color(0.27f, 0.32f, 0.36f, 1f);
            foreach (float end in Ends)
            {
                trees.AddWall(new Vector3(-75f, -0.5f, end * 44f), new Vector3(75f, -0.5f, end * 44f), height, new Rect(0.3f, 0.02f, 150f / tile, 0.97f), near);
                trees.AddWall(new Vector3(-90f, -0.5f, end * 58f), new Vector3(90f, -0.5f, end * 58f), height * 1.5f, new Rect(0.9f, 0.02f, 180f / (tile * 1.5f), 0.97f), far);
            }

            foreach (float side in new[] { -1f, 1f })
            {
                trees.AddWall(new Vector3(side * 22f, -0.5f, -58f), new Vector3(side * 22f, -0.5f, 58f), height, new Rect(0.1f, 0.02f, 116f / tile, 0.97f), near);
            }

            trees.Build(parent, "Rideau d'arbres", material, 1f);
        }

        /// <summary>Distance du centre aux quatre panneaux du ciel du soir.</summary>
        const float NightSkyDistance = 140f;

        /// <summary>Ciel du soir : la même image sur quatre panneaux dressés autour du stade, retournée un panneau sur deux.</summary>
        static void BuildNightSky(Transform parent)
        {
            Texture2D image = Textures.Load("ciel", true);
            if (image == null)
            {
                BuildSky(parent, false);
                return;
            }

            image.wrapModeU = TextureWrapMode.Mirror;
            image.wrapModeV = TextureWrapMode.Clamp;
            Material material = Palette.NewVoile(Color.white);
            material.name = "Ciel du soir";
            material.mainTexture = image;
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Background;

            // L'orange de l'horizon reste bas, derrière les arbres : le panneau descend sous le sol.
            const float bottom = -88f;
            const float height = 170f;
            float d = NightSkyDistance;
            var corners = new[] { new Vector3(-d, 0f, d), new Vector3(d, 0f, d), new Vector3(d, 0f, -d), new Vector3(-d, 0f, -d) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 from = corners[i] + Vector3.up * bottom;
                Vector3 to = corners[(i + 1) % 4] + Vector3.up * bottom;
                var mesh = new Mesh { name = "Panneau du ciel" };
                mesh.vertices = new[] { from, to, to + Vector3.up * height, from + Vector3.up * height };
                mesh.uv = new[] { new Vector2(i, 0f), new Vector2(i + 1, 0f), new Vector2(i + 1, 1f), new Vector2(i, 1f) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
                mesh.RecalculateBounds();
                var holder = new GameObject("Ciel");
                holder.transform.SetParent(parent, false);
                holder.AddComponent<MeshFilter>().sharedMesh = mesh;
                Palette.AsVeil(holder.AddComponent<MeshRenderer>(), material);
            }
        }

        /// <summary>Quatre mâts derrière les coins des tribunes, chacun avec sa rampe de douze lampes tournée vers le court.</summary>
        static void BuildFloodlights(Transform parent, SpriteMesh lamps)
        {
            var white = new Color(1f, 0.95f, 0.82f, 1f);
            foreach (float x in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -1f, 1f })
                {
                    var foot = new Vector3(x * 20.5f, 0f, z * 39f);
                    const float mastHeight = 15f;
                    CourtBuilder.Box(parent, "Mât", foot + Vector3.up * (mastHeight * 0.5f), new Vector3(0.22f, mastHeight, 0.22f), Palette.Hex(0x70777F));
                    Quaternion facing = Quaternion.LookRotation(new Vector3(-foot.x, -9f, -foot.z));
                    Vector3 head = foot + Vector3.up * (mastHeight + 0.6f);
                    CourtBuilder.Primitive(PrimitiveType.Cube, parent, "Rampe", head, facing, new Vector3(3.4f, 2.6f, 0.2f), Palette.Mat(Palette.Hex(0x15181C)));
                    for (int row = 0; row < 3; row++)
                    {
                        for (int column = 0; column < 4; column++)
                        {
                            Vector3 local = new Vector3(-1.26f + column * 0.84f, -0.84f + row * 0.84f, 0.2f);
                            lamps.AddDisc(head + facing * local, 1.5f, white);
                        }
                    }

                    // Le grand halo autour de la rampe.
                    lamps.AddDisc(head + facing * new Vector3(0f, 0f, 0.3f), 20f, white * 0.2f);
                }
            }
        }

        /// <summary>Ancien dessin des projecteurs, gardé pour le décor simple.</summary>
        static void BuildSimpleFloodlights(Transform parent)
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
            Color board = Palette.Evening ? Palette.Hex(0x1B4D3B) : Palette.Encre;
            Color text = Palette.Creme;
            var size = new Vector2(5.2f, 0.8f);
            float x = Palette.Evening ? 7.9f : (day ? 7.75f : 8.05f);
            foreach (float side in new[] { -1f, 1f })
            {
                // Face avant tournée vers le court.
                Quaternion rotation = Quaternion.LookRotation(Vector3.right * side);
                float[] places = { -13.5f, -4.5f, 4.5f, 13.5f };
                for (int i = 0; i < places.Length; i++)
                {
                    // Les trois noms tournent, décalés d'un côté à l'autre : de chaque bout du court on les voit tous.
                    string brand = SignBuilder.Brands[(i + (side > 0f ? 1 : 0)) % SignBuilder.Brands.Length];
                    SignBuilder.Board(parent, "Bandeau de côté", new Vector3(side * x, 0.45f, places[i]), rotation, size,
                        brand, board, text);
                }
            }

            foreach (float end in Ends)
            {
                Quaternion rotation = Quaternion.LookRotation(Vector3.forward * end);
                foreach (float corner in new[] { -1f, 1f })
                {
                    // Le soir, les tribunes de côté cachent les coins : les bandeaux se rapprochent, sans
                    // venir derrière le milieu du court, où la balle doit se détacher sur un fond uni.
                    float boardX = Palette.Evening ? 5.6f : 10.2f;
                    float boardZ = Palette.Evening ? BackHedgeZ - 0.24f : BackHedgeZ - 0.74f;
                    SignBuilder.Board(parent, "Bandeau du fond", new Vector3(corner * boardX, 1.25f, end * boardZ),
                        rotation, new Vector2(Palette.Evening ? 4.6f : 6f, Palette.Evening ? 0.8f : 1f),
                        corner * end > 0f ? SignBuilder.PierreFabre : SignBuilder.DeloitteDigital, board, text);
                }

                if (Palette.Evening)
                {
                    // Grande bannière Polaris au-dessus du dernier rang de chaque tribune du fond, sur deux mâts.
                    float bannerZ = end * (BackHedgeZ + 7 * 0.78f + 0.35f);
                    const float bannerY = 7.15f;
                    var bannerSize = new Vector2(9.5f, 1.9f);
                    SignBuilder.Board(parent, "Bannière Polaris", new Vector3(0f, bannerY, bannerZ), rotation, bannerSize,
                        SignBuilder.Polaris, board, text);
                    foreach (float post in new[] { -1f, 1f })
                    {
                        CourtBuilder.Box(parent, "Mât de bannière", new Vector3(post * (bannerSize.x * 0.5f - 0.3f), bannerY * 0.5f, bannerZ + end * 0.08f),
                            new Vector3(0.12f, bannerY, 0.12f), Palette.Hex(0x3A2A1E));
                    }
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
            SignBuilder.DeloitteDigital, "ALLEZ !", SignBuilder.Polaris, "QUEL POINT !", SignBuilder.PierreFabre,
            "ONE FOR ALL", SignBuilder.Polaris, "#TeamDigital", SignBuilder.DeloitteDigital, "ON Y CROIT",
            SignBuilder.PierreFabre, SignBuilder.Polaris,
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
                            bool brand = SignBuilder.IsBrand(text);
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

        static readonly int CrowdCheerId = Shader.PropertyToID("_CrowdCheer");
        static readonly int CrowdBounceId = Shader.PropertyToID("_CrowdBounce");
        static readonly int CrowdLightId = Shader.PropertyToID("_CrowdLight");

        /// <summary>Part du public debout et vigueur de ses sauts, envoyées au shader du public.</summary>
        float crowdCheer;
        float crowdBounce;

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

            // Le public est éclairé du côté d'où vient la lumière principale.
            Light sun = RenderSettings.sun;
            Vector3 light = sun != null ? -sun.transform.forward : new Vector3(-0.68f, 0.66f, -0.33f);
            Shader.SetGlobalVector(CrowdLightId, light);
            Shader.SetGlobalFloat(CrowdCheerId, 0f);
            Shader.SetGlobalFloat(CrowdBounceId, 0f);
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

            UpdateCrowd();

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

        /// <summary>
        /// Le public du stade de nuit : plus l'exclamation est forte, plus il y a de monde debout et
        /// plus on saute ; chacun se rassoit à son tour quand elle retombe.
        /// </summary>
        void UpdateCrowd()
        {
            float envelope = 0f;
            if (cheering)
            {
                float cheer = (Time.time - cheerStart) / cheerDuration;
                envelope = Mathf.Clamp01(cheer * 8f) * Mathf.Clamp01((1f - cheer) * 2.5f);
            }

            float standing = cheerStrength >= ArmsStrength
                ? Mathf.Lerp(0.72f, 1.05f, Mathf.InverseLerp(ArmsStrength, 3f, cheerStrength))
                : Mathf.Lerp(0.04f, 0.2f, Mathf.InverseLerp(0.2f, ArmsStrength, cheerStrength));
            float vigor = Mathf.Clamp01(0.3f + 0.3f * cheerStrength);
            crowdCheer = Mathf.MoveTowards(crowdCheer, standing * envelope, Time.deltaTime * 2.4f);
            crowdBounce = Mathf.MoveTowards(crowdBounce, vigor * envelope, Time.deltaTime * 3f);
            Shader.SetGlobalFloat(CrowdCheerId, crowdCheer);
            Shader.SetGlobalFloat(CrowdBounceId, crowdBounce);
            UpdateFlashes();
        }

        /// <summary>Durée d'un éclair d'appareil photo, en secondes.</summary>
        const float FlashDuration = 0.07f;

        float[] flashEnds;
        int nextFlash;

        /// <summary>Quand le stade est debout, des appareils photo crépitent dans les tribunes.</summary>
        void UpdateFlashes()
        {
            int count = decor.Flashes.Count;
            if (count == 0 || decor.FlashSpots.Count == 0)
            {
                return;
            }

            if (flashEnds == null)
            {
                flashEnds = new float[count];
            }

            float time = Time.time;
            for (int i = 0; i < count; i++)
            {
                if (flashEnds[i] > 0f && time >= flashEnds[i])
                {
                    flashEnds[i] = 0f;
                    decor.Flashes[i].SetActive(false);
                }
            }

            // Jusqu'à vingt-cinq éclairs par seconde au plus fort de l'ovation ; le reste du temps,
            // un appareil photo se déclenche de loin en loin.
            float rate = 0.45f + 25f * Mathf.Clamp01((crowdCheer - 0.3f) * 1.6f);
            if (rate <= 0f || Random.value > rate * Time.deltaTime || flashEnds[nextFlash] > 0f)
            {
                return;
            }

            GameObject flash = decor.Flashes[nextFlash];
            flash.transform.position = decor.FlashSpots[Random.Range(0, decor.FlashSpots.Count)];
            flash.transform.localScale = Vector3.one * Random.Range(0.55f, 1.15f);
            flash.SetActive(true);
            flashEnds[nextFlash] = time + FlashDuration;
            nextFlash = (nextFlash + 1) % count;
        }

        void SetGlow(float glow)
        {
            for (int i = 0; i < decor.LanternMaterials.Length; i++)
            {
                decor.LanternMaterials[i].SetColor("_EmissionColor", decor.LanternColors[i] * glow);
            }

            if (decor.BulbMaterial != null)
            {
                decor.BulbMaterial.SetFloat("_Intensity", DecorBuilder.BulbIntensity * glow / Mathf.Max(0.01f, decor.LanternGlow));
            }
        }
    }
}
