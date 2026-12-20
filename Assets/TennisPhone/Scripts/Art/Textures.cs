using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Dessins fabriqués au lancement (grain d'herbe, planches, toile, halo, rambarde) et images
    /// du dossier Resources/Textures (public, arbres, ciel).
    /// </summary>
    public static class Textures
    {
        static Texture2D grain;
        static Texture2D blades;
        static Texture2D wood;
        static Texture2D canvas;
        static Texture2D glow;
        static Texture2D railing;

        /// <summary>Image du dossier Resources/Textures, ou null si elle manque.</summary>
        public static Texture2D Load(string name, bool repeat)
        {
            Texture2D texture = Resources.Load<Texture2D>("Textures/" + name);
            if (texture != null)
            {
                texture.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Trilinear;
                texture.anisoLevel = 4;
            }

            return texture;
        }

        /// <summary>Bruit qui se répète sans raccord, trois échelles dans les trois couleurs.</summary>
        public static Texture2D Grain
        {
            get
            {
                if (grain == null)
                {
                    const int size = 256;
                    var random = new System.Random(11);
                    float[] r = Noise(size, 64, random);
                    float[] g = Noise(size, 128, random);
                    float[] b = Noise(size, 16, random);
                    var pixels = new Color[size * size];
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        pixels[i] = new Color(r[i], g[i], b[i], 1f);
                    }

                    grain = Make("Grain", size, size, pixels, true);
                }

                return grain;
            }
        }

        /// <summary>
        /// Brins d'herbe : un brin par point de l'image. Rouge : sa hauteur (un brin sur dix manque) ;
        /// vert : sa teinte. L'image se répète sans raccord.
        /// </summary>
        public static Texture2D Blades
        {
            get
            {
                if (blades == null)
                {
                    const int size = 256;
                    var random = new System.Random(23);
                    var pixels = new Color[size * size];
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        float height = random.Next(10) == 0 ? 0f : 0.3f + 0.7f * (float)random.NextDouble();
                        pixels[i] = new Color(height, (float)random.NextDouble(), (float)random.NextDouble(), 1f);
                    }

                    blades = Make("Brins", size, size, pixels, true);
                    blades.filterMode = FilterMode.Bilinear;
                }

                return blades;
            }
        }

        /// <summary>Planches de bois : cinq planches par mètre, veines dans le sens de la longueur.</summary>
        public static Texture2D Wood
        {
            get
            {
                if (wood == null)
                {
                    const int size = 256;
                    const int planks = 5;
                    var random = new System.Random(5);
                    float[] veins = Noise(size, 64, random);
                    float[] knots = Noise(size, 8, random);
                    var tone = new float[planks];
                    for (int i = 0; i < planks; i++)
                    {
                        tone[i] = 0.86f + 0.2f * (float)random.NextDouble();
                    }

                    var pixels = new Color[size * size];
                    for (int y = 0; y < size; y++)
                    {
                        for (int x = 0; x < size; x++)
                        {
                            int plank = x * planks / size;
                            float across = (x * planks % size) / (float)size;
                            float gap = across < 0.045f || across > 0.955f ? 0.55f : 1f;

                            // Veines : le bruit est étiré le long de la planche.
                            float vein = veins[((y / 6 + plank * 37) % size) * size + x];
                            float knot = knots[y * size + x];
                            float value = tone[plank] * gap * (0.86f + 0.2f * vein + 0.08f * knot);
                            pixels[y * size + x] = new Color(value, value * 0.985f, value * 0.96f, 1f);
                        }
                    }

                    wood = Make("Planches", size, size, pixels, true);
                }

                return wood;
            }
        }

        /// <summary>Toile tendue : trame fine, à peine visible.</summary>
        public static Texture2D Canvas
        {
            get
            {
                if (canvas == null)
                {
                    const int size = 128;
                    var random = new System.Random(3);
                    float[] soft = Noise(size, 8, random);
                    var pixels = new Color[size * size];
                    for (int y = 0; y < size; y++)
                    {
                        for (int x = 0; x < size; x++)
                        {
                            float weave = ((x % 4 < 2) ^ (y % 4 < 2)) ? 1f : 0.93f;
                            float value = weave * (0.88f + 0.16f * soft[y * size + x]);
                            pixels[y * size + x] = new Color(value, value, value, 1f);
                        }
                    }

                    canvas = Make("Toile", size, size, pixels, true);
                }

                return canvas;
            }
        }

        /// <summary>Halo : un cœur vif et une auréole qui s'éteint doucement.</summary>
        public static Texture2D Glow
        {
            get
            {
                if (glow == null)
                {
                    const int size = 128;
                    var pixels = new Color[size * size];
                    for (int y = 0; y < size; y++)
                    {
                        for (int x = 0; x < size; x++)
                        {
                            float dx = (x + 0.5f) / size * 2f - 1f;
                            float dy = (y + 0.5f) / size * 2f - 1f;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            float core = Mathf.Clamp01(1f - d / 0.2f);
                            float halo = Mathf.Pow(Mathf.Clamp01(1f - d), 2.6f);
                            float value = Mathf.Clamp01(core * core * 1.2f + halo * 0.5f);
                            pixels[y * size + x] = new Color(value, value, value, 1f);
                        }
                    }

                    glow = Make("Halo", size, size, pixels, false);
                }

                return glow;
            }
        }

        /// <summary>Rambarde en bois : une lisse en haut, une en bas, des barreaux entre les deux. Un mètre par répétition.</summary>
        public static Texture2D Railing
        {
            get
            {
                if (railing == null)
                {
                    const int width = 512;
                    const int height = 256;
                    var random = new System.Random(9);
                    float[] veins = Noise(128, 32, random);
                    var pixels = new Color[width * height];
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            bool rail = y >= height - 36 || y < 24;
                            int inBar = x % 64;
                            bool bar = inBar < 28;
                            bool post = x < 40;
                            float value = 0.8f + 0.25f * veins[((y / 3) % 128) * 128 + (x % 128)];
                            if (bar && !rail)
                            {
                                // Chaque barreau a un bord dans l'ombre et un bord dans la lumière.
                                value *= inBar < 5 ? 0.78f : (inBar > 23 ? 1.06f : 1f);
                            }
                            else if (rail)
                            {
                                value *= y == height - 36 || y == 23 ? 0.8f : 1.04f;
                            }

                            pixels[y * width + x] = new Color(value, value * 0.97f, value * 0.93f, rail || bar || post ? 1f : 0f);
                        }
                    }

                    railing = Make("Rambarde", width, height, pixels, true);
                    railing.wrapModeV = TextureWrapMode.Clamp;
                }

                return railing;
            }
        }

        static Texture2D Make(string name, int width, int height, Color[] pixels, bool repeat)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
            };
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>Bruit lissé de 0 à 1 sur une grille de « cells » cases, raccordé d'un bord à l'autre.</summary>
        static float[] Noise(int size, int cells, System.Random random)
        {
            var lattice = new float[cells * cells];
            for (int i = 0; i < lattice.Length; i++)
            {
                lattice[i] = (float)random.NextDouble();
            }

            var result = new float[size * size];
            for (int y = 0; y < size; y++)
            {
                float fy = y * cells / (float)size;
                int y0 = (int)fy;
                float ty = fy - y0;
                ty = ty * ty * (3f - 2f * ty);
                int y1 = (y0 + 1) % cells;
                for (int x = 0; x < size; x++)
                {
                    float fx = x * cells / (float)size;
                    int x0 = (int)fx;
                    float tx = fx - x0;
                    tx = tx * tx * (3f - 2f * tx);
                    int x1 = (x0 + 1) % cells;
                    float top = Mathf.Lerp(lattice[y0 * cells + x0], lattice[y0 * cells + x1], tx);
                    float bottom = Mathf.Lerp(lattice[y1 * cells + x0], lattice[y1 * cells + x1], tx);
                    result[y * size + x] = Mathf.Lerp(top, bottom, ty);
                }
            }

            return result;
        }
    }
}
