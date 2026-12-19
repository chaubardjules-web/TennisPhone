using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Finition de l'image du soir, posée sur chaque caméra : éclat autour des lumières vives
    /// (projecteurs, ampoules), coins assombris, ombres bleutées et lumières dorées.
    /// Le HUD est dessiné après : il n'est pas touché.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class NightGrade : MonoBehaviour
    {
        /// <summary>Luminosité au-delà de laquelle un point de l'image rayonne.</summary>
        public float Threshold = 1.02f;

        /// <summary>Force de l'éclat ajouté.</summary>
        public float Bloom = 0.85f;

        /// <summary>Assombrissement des coins, de 0 à 1.</summary>
        public float Vignette = 0.5f;

        Material material;

        void OnEnable()
        {
            Shader shader = Shader.Find("Hidden/TennisPhone/NightGrade");
            if (shader == null || !shader.isSupported)
            {
                enabled = false;
                return;
            }

            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        void OnDisable()
        {
            if (material != null)
            {
                Destroy(material);
            }
        }

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (material == null)
            {
                Graphics.Blit(source, destination);
                return;
            }

            material.SetFloat("_Threshold", Threshold);
            material.SetFloat("_Bloom", Bloom);
            material.SetFloat("_Vignette", Vignette);

            // Éclat : les points vifs, réduits puis étalés en deux tailles.
            int width = Mathf.Max(8, source.width / 2);
            int height = Mathf.Max(8, source.height / 2);
            RenderTexture bright = RenderTexture.GetTemporary(width, height, 0, source.format);
            bright.filterMode = FilterMode.Bilinear;
            Graphics.Blit(source, bright, material, 0);

            // Deux étalements, au quart puis au huitième de l'image : l'éclat est large et coûte peu.
            RenderTexture current = bright;
            for (int i = 0; i < 2; i++)
            {
                int w = Mathf.Max(4, current.width / 2);
                int h = Mathf.Max(4, current.height / 2);
                RenderTexture horizontal = RenderTexture.GetTemporary(w, h, 0, source.format);
                horizontal.filterMode = FilterMode.Bilinear;
                material.SetVector("_Direction", new Vector2(1f, 0f));
                Graphics.Blit(current, horizontal, material, 1);
                RenderTexture vertical = RenderTexture.GetTemporary(w, h, 0, source.format);
                vertical.filterMode = FilterMode.Bilinear;
                material.SetVector("_Direction", new Vector2(0f, 1f));
                Graphics.Blit(horizontal, vertical, material, 1);
                RenderTexture.ReleaseTemporary(horizontal);
                RenderTexture.ReleaseTemporary(current);
                current = vertical;
            }

            material.SetTexture("_BloomTex", current);
            Graphics.Blit(source, destination, material, 2);
            RenderTexture.ReleaseTemporary(current);
        }
    }
}
