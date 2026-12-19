using UnityEngine;

namespace TennisPhone
{
    /// <summary>
    /// Confettis d'un jeu ou d'un set gagné : de petits carrés de couleur qui tombent en
    /// tournoyant au-dessus d'un camp. Formes simples animées par le code, sans collision.
    /// Jamais de jaune ni de vert : la balle reste seule dans ces teintes.
    /// </summary>
    public sealed class Confetti
    {
        const int Count = 90;
        const float Lifetime = 3.2f;
        const float Gravity = 2.2f;

        readonly Transform root;
        readonly Transform[] pieces = new Transform[Count];
        readonly Vector3[] velocities = new Vector3[Count];
        readonly Vector3[] spins = new Vector3[Count];
        readonly float[] phases = new float[Count];
        readonly System.Random random = new System.Random(11);
        int active;
        float age = float.MaxValue;

        public Confetti()
        {
            root = new GameObject("Confettis").transform;
            Color[] colors = { Palette.Corail, Palette.Turquoise, Palette.Rose, Palette.Lavande, Palette.Blanc, Palette.Framboise };
            for (int i = 0; i < Count; i++)
            {
                pieces[i] = CourtBuilder.Box(root, "Confetti", Vector3.zero, new Vector3(0.11f, 0.11f, 0.008f),
                    colors[i % colors.Length]);
                Renderer renderer = pieces[i].GetComponent<Renderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                pieces[i].gameObject.SetActive(false);
            }
        }

        /// <summary>Lâche des confettis autour de ce point.</summary>
        /// <param name="amount">Part des confettis lâchés, de 0 à 1.</param>
        public void Burst(Vector3 center, float amount)
        {
            Stop();
            active = Mathf.Clamp(Mathf.RoundToInt(Count * amount), 1, Count);
            age = 0f;
            for (int i = 0; i < active; i++)
            {
                pieces[i].position = center + new Vector3(Next(-5f, 5f), Next(-0.8f, 1.6f), Next(-4.5f, 4.5f));
                velocities[i] = new Vector3(Next(-0.8f, 0.8f), Next(-0.4f, 1.6f), Next(-0.8f, 0.8f));
                spins[i] = new Vector3(Next(-360f, 360f), Next(-360f, 360f), Next(-360f, 360f));
                phases[i] = Next(0f, 6.28f);
                pieces[i].gameObject.SetActive(true);
            }
        }

        public void Stop()
        {
            if (age >= Lifetime)
            {
                return;
            }

            age = float.MaxValue;
            for (int i = 0; i < active; i++)
            {
                pieces[i].gameObject.SetActive(false);
            }
        }

        public void Update(float deltaTime)
        {
            if (age >= Lifetime)
            {
                return;
            }

            age += deltaTime;
            bool done = age >= Lifetime;
            for (int i = 0; i < active; i++)
            {
                Transform piece = pieces[i];
                if (done || piece.position.y < 0.02f)
                {
                    piece.gameObject.SetActive(false);
                    continue;
                }

                // Chute lente et flottante : la vitesse de descente est vite limitée par l'air.
                Vector3 velocity = velocities[i];
                velocity.y = Mathf.Max(velocity.y - Gravity * deltaTime, -1.9f);
                velocities[i] = velocity;
                Vector3 drift = new Vector3(Mathf.Sin(age * 3f + phases[i]), 0f, Mathf.Cos(age * 2.3f + phases[i])) * 0.5f;
                piece.position += (velocity + drift) * deltaTime;
                piece.Rotate(spins[i] * deltaTime, Space.Self);
            }
        }

        float Next(float min, float max)
        {
            return min + (max - min) * (float)random.NextDouble();
        }
    }
}
