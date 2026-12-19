using UnityEngine;

namespace TennisPhone
{
    /// <summary>Petites opérations sur les vecteurs, écrites sans appel au moteur : elles tournent aussi hors d'Unity.</summary>
    public static class VectorMath
    {
        /// <summary>Tourne « vector » de « degrees » degrés autour de « axis » (formule de Rodrigues).</summary>
        public static Vector3 Rotate(Vector3 vector, Vector3 axis, float degrees)
        {
            float length = axis.magnitude;
            if (length < 1e-6f || Mathf.Abs(degrees) < 1e-6f)
            {
                return vector;
            }

            axis /= length;
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return vector * cos + Vector3.Cross(axis, vector) * sin + axis * (Vector3.Dot(axis, vector) * (1f - cos));
        }
    }
}
