using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Finition de l'image du soir, posée sur chaque caméra : éclat autour des lumières vives
    /// (projecteurs, ampoules), coins assombris, ombres bleutées et lumières dorées.
    /// Sur les plans rapprochés, profondeur de champ : l'arrière-plan devient flou (« Focus »).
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

        /// <summary>
        /// Distance du sujet pour la profondeur de champ, en mètres ; 0 : tout est net. Ce qui est
        /// plus loin que le sujet devient flou, sur « FocusRange » mètres.
        /// </summary>
        public float Focus;
        public float FocusRange = 7f;

        Material material;
        Camera view;
        float focus;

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

            // La mise au point glisse d'une valeur à l'autre : pas de saut de netteté.
            if (view == null)
            {
                view = GetComponent<Camera>();
            }

            focus = Focus > 0f ? (focus > 0f ? Mathf.Lerp(focus, Focus, 0.2f) : Focus) : 0f;
            if (focus > 0f)
            {
                // La profondeur de l'image est demandée au premier plan rapproché, puis gardée.
                view.depthTextureMode |= DepthTextureMode.Depth;
            }

            material.SetFloat("_FocusDistance", focus);
            material.SetFloat("_FocusRange", Mathf.Max(0.5f, FocusRange));
            RenderTexture soft = null;
            if (focus > 0f)
            {
                // Image floue : réduite de moitié, puis étalée au quart.
                RenderTexture half = RenderTexture.GetTemporary(Mathf.Max(8, source.width / 2), Mathf.Max(8, source.height / 2), 0, source.format);
                half.filterMode = FilterMode.Bilinear;
                Graphics.Blit(source, half, material, 3);
                RenderTexture across = RenderTexture.GetTemporary(Mathf.Max(4, half.width / 2), Mathf.Max(4, half.height / 2), 0, source.format);
                across.filterMode = FilterMode.Bilinear;
                material.SetVector("_Direction", new Vector2(1f, 0f));
                Graphics.Blit(half, across, material, 1);
                soft = RenderTexture.GetTemporary(across.width, across.height, 0, source.format);
                soft.filterMode = FilterMode.Bilinear;
                material.SetVector("_Direction", new Vector2(0f, 1f));
                Graphics.Blit(across, soft, material, 1);
                RenderTexture.ReleaseTemporary(half);
                RenderTexture.ReleaseTemporary(across);
                material.SetTexture("_SoftTex", soft);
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
            if (soft != null)
            {
                RenderTexture.ReleaseTemporary(soft);
            }
        }
    }
}
