using UnityEngine;

namespace TennisPhone
{
    public enum HairStyle { Short, Buzz, Curly, Long, Ponytail, Bun, Bob, Bald }

    public enum Headgear { None, Cap, Visor, Headband, Bandana }

    public enum TopStyle { Tee, Polo, Tank }

    public enum BottomStyle { Shorts, Skirt }

    /// <summary>Un personnage de la bibliothèque : corps, visage, coiffure et tenue.</summary>
    public sealed class Skin
    {
        public string Name;
        public bool Feminine;

        /// <summary>Personnage modelé (fichiers de Resources/Models) ; vide : personnage en formes simples.</summary>
        public string Model = "leo";

        /// <summary>Taille, 1 = 1,78 m.</summary>
        public float Height = 1f;

        /// <summary>Carrure : largeur des épaules, 1 = moyenne.</summary>
        public float Build = 1f;

        public Color Tone;
        public Color Hair;
        public Color Eyes;
        public HairStyle HairStyle;
        public bool Beard;
        public Headgear Headgear;
        public Color Gear;
        public TopStyle TopStyle;
        public Color Top;
        public Color Trim;
        public BottomStyle BottomStyle;
        public Color Bottom;
        public Color Shoes;
    }

    /// <summary>
    /// Bibliothèque des personnages jouables. Dessins originaux : aucun ne reprend un personnage
    /// ou un joueur existant. Chaque joueur choisit le sien depuis son téléphone.
    /// </summary>
    public static class SkinLibrary
    {
        static readonly Color Brown = Palette.Hex(0x5B3A21);
        static readonly Color Dark = Palette.Hex(0x2A1B12);
        static readonly Color Blue = Palette.Hex(0x4C82C4);
        static readonly Color Green = Palette.Hex(0x4E8C68);
        static readonly Color Hazel = Palette.Hex(0x8A6A3A);

        static readonly Color White = Palette.Hex(0xF7F5F0);
        static readonly Color Navy = Palette.Hex(0x1E2E52);
        static readonly Color Black = Palette.Hex(0x1E2226);

        public static readonly Skin[] All =
        {
            new Skin
            {
                Name = "Léo", Height = 1.01f, Build = 1.02f, Tone = Palette.Hex(0xEEC39C), Hair = Palette.Hex(0x5A3F2C), Eyes = Brown,
                HairStyle = HairStyle.Short, Headgear = Headgear.Headband, Gear = White,
                TopStyle = TopStyle.Polo, Top = White, Trim = Navy, BottomStyle = BottomStyle.Shorts, Bottom = Navy, Shoes = White,
            },
            new Skin
            {
                Name = "Maya", Feminine = true, Height = 0.96f, Build = 0.9f, Tone = Palette.Hex(0xC68E5F), Hair = Palette.Hex(0x2B2422), Eyes = Dark,
                HairStyle = HairStyle.Ponytail, Headgear = Headgear.Visor, Gear = White,
                TopStyle = TopStyle.Tank, Top = Palette.Hex(0xFF6B4A), Trim = White, BottomStyle = BottomStyle.Skirt, Bottom = White, Shoes = Palette.Hex(0xFF6B4A),
            },
            new Skin
            {
                Name = "Omar", Height = 1.02f, Build = 1.08f, Tone = Palette.Hex(0x9A6540), Hair = Palette.Hex(0x1E1A18), Eyes = Dark,
                HairStyle = HairStyle.Short, Beard = true, Headgear = Headgear.None,
                TopStyle = TopStyle.Tee, Top = Palette.Hex(0x1F8391), Trim = Black, BottomStyle = BottomStyle.Shorts, Bottom = Black, Shoes = Palette.Hex(0x1F8391),
            },
            new Skin
            {
                Name = "Inès", Feminine = true, Height = 0.97f, Build = 0.88f, Tone = Palette.Hex(0xE2B88A), Hair = Palette.Hex(0x8A4A2A), Eyes = Green,
                HairStyle = HairStyle.Bun, Headgear = Headgear.Headband, Gear = Palette.Hex(0x7BE8A8),
                TopStyle = TopStyle.Tank, Top = Palette.Hex(0xB9A2F5), Trim = White, BottomStyle = BottomStyle.Skirt, Bottom = Palette.Hex(0xB9A2F5), Shoes = White,
            },
            new Skin
            {
                Name = "Kenji", Height = 0.98f, Build = 0.98f, Tone = Palette.Hex(0xE8C39E), Hair = Palette.Hex(0x1C1A1C), Eyes = Dark,
                HairStyle = HairStyle.Short, Headgear = Headgear.Cap, Gear = Palette.Hex(0xD23B3B),
                TopStyle = TopStyle.Tee, Top = White, Trim = Palette.Hex(0xD23B3B), BottomStyle = BottomStyle.Shorts, Bottom = Palette.Hex(0xD23B3B), Shoes = White,
            },
            new Skin
            {
                Name = "Awa", Feminine = true, Height = 0.99f, Build = 0.92f, Tone = Palette.Hex(0x6B4429), Hair = Palette.Hex(0x1A1412), Eyes = Dark,
                HairStyle = HairStyle.Curly, Headgear = Headgear.Bandana, Gear = Palette.Hex(0xFFB52E),
                TopStyle = TopStyle.Tank, Top = Palette.Hex(0xFFB52E), Trim = Navy, BottomStyle = BottomStyle.Skirt, Bottom = Navy, Shoes = White,
            },
            new Skin
            {
                Name = "Viktor", Height = 1.05f, Build = 1.1f, Tone = Palette.Hex(0xF4D3B5), Hair = Palette.Hex(0xD9B678), Eyes = Blue,
                HairStyle = HairStyle.Buzz, Headgear = Headgear.None,
                TopStyle = TopStyle.Tee, Top = Black, Trim = Palette.Hex(0x9AA3AD), BottomStyle = BottomStyle.Shorts, Bottom = Palette.Hex(0x9AA3AD), Shoes = Black,
            },
            new Skin
            {
                Name = "Sofia", Feminine = true, Height = 0.98f, Build = 0.9f, Tone = Palette.Hex(0xEBC09A), Hair = Palette.Hex(0xD8AE66), Eyes = Blue,
                HairStyle = HairStyle.Long, Headgear = Headgear.Visor, Gear = Palette.Hex(0xF06292),
                TopStyle = TopStyle.Polo, Top = White, Trim = Palette.Hex(0xF06292), BottomStyle = BottomStyle.Skirt, Bottom = Palette.Hex(0xF06292), Shoes = White,
            },
            new Skin
            {
                Name = "Malik", Height = 1.03f, Build = 1.06f, Tone = Palette.Hex(0x5C3A22), Hair = Palette.Hex(0x15110F), Eyes = Dark,
                HairStyle = HairStyle.Bald, Beard = true, Headgear = Headgear.Headband, Gear = White,
                TopStyle = TopStyle.Tee, Top = Palette.Hex(0xF2762E), Trim = White, BottomStyle = BottomStyle.Shorts, Bottom = White, Shoes = Palette.Hex(0xF2762E),
            },
            new Skin
            {
                Name = "Chloé", Feminine = true, Height = 0.95f, Build = 0.88f, Tone = Palette.Hex(0xF3CDA6), Hair = Palette.Hex(0xB5472A), Eyes = Hazel,
                HairStyle = HairStyle.Bob, Headgear = Headgear.None,
                TopStyle = TopStyle.Tee, Top = Palette.Hex(0x2F9E6E), Trim = White, BottomStyle = BottomStyle.Skirt, Bottom = White, Shoes = Palette.Hex(0x2F9E6E),
            },
            new Skin
            {
                Name = "Diego", Height = 1f, Build = 1f, Tone = Palette.Hex(0xC98F62), Hair = Palette.Hex(0x2A2019), Eyes = Hazel,
                HairStyle = HairStyle.Curly, Headgear = Headgear.Headband, Gear = Palette.Hex(0xD23B3B),
                TopStyle = TopStyle.Polo, Top = Palette.Hex(0x6FB7F0), Trim = White, BottomStyle = BottomStyle.Shorts, Bottom = White, Shoes = White,
            },
            new Skin
            {
                Name = "Yuna", Feminine = true, Height = 0.94f, Build = 0.87f, Tone = Palette.Hex(0xEDC7A2), Hair = Palette.Hex(0x1B191C), Eyes = Dark,
                HairStyle = HairStyle.Ponytail, Headgear = Headgear.Cap, Gear = White,
                TopStyle = TopStyle.Tank, Top = Palette.Hex(0x57C9B0), Trim = Black, BottomStyle = BottomStyle.Skirt, Bottom = Black, Shoes = White,
            },
        };

        public static int Count => All.Length;

        /// <summary>Personnage de ce rang ; le rang boucle sur la bibliothèque.</summary>
        public static Skin Get(int index)
        {
            return All[((index % All.Length) + All.Length) % All.Length];
        }

        static string Html(Color color)
        {
            return ColorUtility.ToHtmlStringRGB(color);
        }

        /// <summary>
        /// La bibliothèque pour la page manette : un personnage par segment, séparés par « ; »,
        /// chacun « nom:peau:cheveux:haut:bas:coiffure:coiffe:couleur de coiffe:barbe ».
        /// </summary>
        public static string Describe()
        {
            var parts = new string[All.Length];
            for (int i = 0; i < All.Length; i++)
            {
                Skin s = All[i];
                parts[i] = string.Join(":", s.Name, Html(s.Tone), Html(s.Hair), Html(s.Top), Html(s.Bottom),
                    ((int)s.HairStyle).ToString(), ((int)s.Headgear).ToString(), Html(s.Gear), s.Beard ? "1" : "0");
            }

            return string.Join(";", parts);
        }
    }
}
