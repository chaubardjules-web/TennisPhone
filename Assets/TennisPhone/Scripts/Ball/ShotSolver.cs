using UnityEngine;

namespace TennisPhone
{
    /// <summary>Une frappe calculée : vitesse et rotation à donner à la balle.</summary>
    public struct ShotSolution
    {
        public Vector3 Velocity;
        public Vector3 Spin;

        /// <summary>Faux si aucune trajectoire ne passe le filet avec la marge demandée.</summary>
        public bool ClearsNet;

        public float Speed;
    }

    /// <summary>
    /// Calcule la frappe qui envoie la balle vers un point visé.
    /// Pour chaque angle de départ, on cherche la vitesse qui fait retomber la balle sur la cible,
    /// puis on garde la trajectoire qui passe le filet et dont la vitesse est la plus proche
    /// de celle demandée. Les angles sont essayés à grands pas, puis à petits pas autour du meilleur :
    /// le calcul reste court, pour ne pas faire sauter une image à chaque frappe.
    /// </summary>
    public static class ShotSolver
    {
        const float MinAngle = -10f;
        const float MaxAngle = 55f;
        const float CoarseStep = 4.5f;
        const float FineStep = 1.5f;
        const float MinSpeed = 4f;
        const float MaxSpeed = 70f;
        const int SpeedIterations = 11;

        /// <summary>Recherche en cours : ce qu'on vise et le meilleur résultat trouvé.</summary>
        struct Search
        {
            public Vector3 Start;
            public Vector3 Direction;
            public Vector3 Spin;
            public float Distance;
            public float DesiredSpeed;
            public float NetMargin;
            public float MaxApex;
            public bool MustCrossNet;

            public ShotSolution Best;
            public float BestScore;
            public float BestAngle;
            public ShotSolution Fallback;
            public float FallbackClearance;
            public float FallbackAngle;
        }

        /// <param name="start">Position de la balle au moment de la frappe.</param>
        /// <param name="target">Point visé au sol (seuls x et z comptent).</param>
        /// <param name="desiredSpeed">Vitesse souhaitée (m/s).</param>
        /// <param name="spinRate">Rotation en rad/s : positive pour un lift, négative pour un slice.</param>
        /// <param name="netMargin">Marge souhaitée au-dessus du filet (m).</param>
        /// <param name="maxApex">Hauteur (m) que la balle ne devrait pas dépasser : au-delà, une trajectoire
        /// plus tendue et plus rapide est préférée, pour qu'un geste faible ne donne pas une chandelle.</param>
        public static ShotSolution Solve(Vector3 start, Vector3 target, float desiredSpeed, float spinRate,
            float netMargin, in BallSettings ball, in CourtDimensions court, float maxApex = float.PositiveInfinity)
        {
            Vector3 toTarget = new Vector3(target.x - start.x, 0f, target.z - start.z);
            float distance = toTarget.magnitude;
            Vector3 direction = distance > 1e-3f ? toTarget / distance : Vector3.forward;

            var search = new Search
            {
                Start = start,
                Direction = direction,

                // Lift : le dessus de la balle tourne vers l'avant.
                Spin = Vector3.Cross(Vector3.up, direction) * spinRate,
                Distance = distance,
                DesiredSpeed = desiredSpeed,
                NetMargin = netMargin,
                MaxApex = Mathf.Max(maxApex, start.y + 0.2f),
                MustCrossNet = start.z * target.z < 0f,
                BestScore = float.PositiveInfinity,
                FallbackClearance = float.NegativeInfinity,
                BestAngle = float.NaN,
                FallbackAngle = float.NaN,
            };

            for (float angle = MinAngle; angle <= MaxAngle; angle += CoarseStep)
            {
                Try(ref search, angle, ball, court);
            }

            // Affinage autour du meilleur angle (ou, faute de mieux, de celui qui frôle le plus haut le filet).
            float center = search.BestScore < float.PositiveInfinity ? search.BestAngle : search.FallbackAngle;
            if (!float.IsNaN(center))
            {
                for (float offset = -CoarseStep + FineStep; offset < CoarseStep - 0.01f; offset += FineStep)
                {
                    float angle = center + offset;
                    if (Mathf.Abs(offset) > 0.01f && angle >= MinAngle && angle <= MaxAngle)
                    {
                        Try(ref search, angle, ball, court);
                    }
                }
            }

            return search.BestScore < float.PositiveInfinity ? search.Best : search.Fallback;
        }

        /// <summary>Essaie un angle de départ et retient la trajectoire si elle est meilleure.</summary>
        static void Try(ref Search search, float angle, in BallSettings ball, in CourtDimensions court)
        {
            float radians = angle * Mathf.Deg2Rad;
            Vector3 launch = search.Direction * Mathf.Cos(radians) + Vector3.up * Mathf.Sin(radians);

            // La distance parcourue augmente avec la vitesse : recherche par dichotomie.
            float low = MinSpeed;
            float high = MaxSpeed;
            if (Reach(search.Start, launch * high, search.Spin, search.Direction, ball, court) < search.Distance)
            {
                return;
            }

            for (int i = 0; i < SpeedIterations; i++)
            {
                float middle = (low + high) * 0.5f;
                if (Reach(search.Start, launch * middle, search.Spin, search.Direction, ball, court) < search.Distance)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            float speed = (low + high) * 0.5f;
            var state = new BallState { Position = search.Start, Velocity = launch * speed, Spin = search.Spin };
            BallPrediction prediction = BallPhysics.Predict(state, ball, court, false);
            if (!prediction.Lands)
            {
                return;
            }

            float clearance = search.MustCrossNet
                ? (prediction.CrossesNet ? prediction.NetClearance : float.NegativeInfinity)
                : float.PositiveInfinity;

            var candidate = new ShotSolution { Velocity = state.Velocity, Spin = search.Spin, Speed = speed };
            if (clearance >= search.NetMargin)
            {
                // Trop haute : n'importe quelle trajectoire sous le plafond passe devant.
                float score = Mathf.Abs(speed - search.DesiredSpeed)
                    + 1000f * Mathf.Max(0f, prediction.ApexHeight - search.MaxApex);
                if (score < search.BestScore)
                {
                    search.BestScore = score;
                    search.BestAngle = angle;
                    search.Best = candidate;
                    search.Best.ClearsNet = true;
                }
            }
            else if (clearance > search.FallbackClearance)
            {
                search.FallbackClearance = clearance;
                search.FallbackAngle = angle;
                search.Fallback = candidate;
                search.Fallback.ClearsNet = clearance >= 0f;
            }
        }

        /// <summary>Distance horizontale parcourue jusqu'au premier rebond, le long de la direction visée.</summary>
        static float Reach(Vector3 start, Vector3 velocity, Vector3 spin, Vector3 direction,
            in BallSettings ball, in CourtDimensions court)
        {
            var state = new BallState { Position = start, Velocity = velocity, Spin = spin };
            BallPrediction prediction = BallPhysics.Predict(state, ball, court, false);
            if (!prediction.Lands)
            {
                return float.PositiveInfinity;
            }

            return Vector3.Dot(prediction.Landing - start, direction);
        }
    }
}
