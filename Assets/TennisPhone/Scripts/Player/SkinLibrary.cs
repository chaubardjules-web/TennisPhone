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

        /// <summary>Variante de couleurs du personnage modelé (suffixe de son image) ; vide : l'image de base.</summary>
        public string Look = "";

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

        /// <summary>
        /// Cinq joueurs : le même personnage modelé, en cinq carnations, chevelures et tenues
        /// (images Resources/Models/leo_couleurs_*.bytes), de tailles et de carrures différentes.
        /// Le polo, le bandeau et les chaussettes prennent la couleur de l'équipe dans le jeu.
        /// </summary>
        public static readonly Skin[] All =
        {
            new Skin
            {
                Name = "Léo", Look = "", Height = 1f, Build = 1f, Tone = Palette.Hex(0xE9BE97), Hair = Palette.Hex(0x5A3F2C), Eyes = Brown,
                HairStyle = HairStyle.Short, Headgear = Headgear.Headband, Gear = White,
                TopStyle = TopStyle.Polo, Top = White, Trim = Navy, BottomStyle = BottomStyle.Shorts, Bottom = Navy, Shoes = White,
            },
            new Skin
            {
                Name = "Diego", Look = "b", Height = 0.97f, Build = 0.98f, Tone = Palette.Hex(0xC99A6B), Hair = Palette.Hex(0x1E1A18), Eyes = Dark,
                HairStyle = HairStyle.Short, Headgear = Headgear.Headband, Gear = White,
                TopStyle = TopStyle.Polo, Top = White, Trim = Black, BottomStyle = BottomStyle.Shorts, Bottom = Black, Shoes = White,
            },
            new Skin
            {
                Name = "Malik", Look = "c", Height = 1.03f, Build = 1.06f, Tone = Palette.Hex(0x6B4429), Hair = Palette.Hex(0x15110F), Eyes = Dark,
                HairStyle = HairStyle.Short, Headgear = Headgear.Headband, Gear = White,
                TopStyle = TopStyle.Polo, Top = White, Trim = Palette.Hex(0x24543A), BottomStyle = BottomStyle.Shorts, Bottom = Palette.Hex(0x24543A), Shoes = White,
            },
            new Skin
            {
                Name = "Viktor", Look = "d", Height = 1.05f, Build = 1.03f, Tone = Palette.Hex(0xF4D3BC), Hair = Palette.Hex(0xD3B074), Eyes = Blue,
                HairStyle = HairStyle.Short, Headgear = Headgear.Headband, Gear = White,
                TopStyle = TopStyle.Polo, Top = White, Trim = Palette.Hex(0x7A2233), BottomStyle = BottomStyle.Shorts, Bottom = Palette.Hex(0x7A2233), Shoes = White,
            },
            new Skin
            {
                Name = "Omar", Look = "e", Height = 0.99f, Build = 1.02f, Tone = Palette.Hex(0x9A6540), Hair = Palette.Hex(0x5A2A1C), Eyes = Hazel,
                HairStyle = HairStyle.Short, Headgear = Headgear.Headband, Gear = White,
                TopStyle = TopStyle.Polo, Top = White, Trim = Palette.Hex(0x3C4046), BottomStyle = BottomStyle.Shorts, Bottom = Palette.Hex(0x3C4046), Shoes = White,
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
