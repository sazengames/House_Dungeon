using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.AI
{
    /// <summary>
    /// A path for AI to patrol. Its points are its child objects, in order (or the Points list if filled).
    /// AI with a Patrol task and no route set use the nearest route in the scene.
    /// </summary>
    [AddComponentMenu("Demon Incursion/AI/Patrol Route")]
    public class PatrolRoute : MonoBehaviour
    {
        [Tooltip("Leave empty to use this object's children as the points.")]
        [SerializeField] private List<Transform> _points = new List<Transform>();
        [Tooltip("On: 1-2-3-1-2-3. Off: 1-2-3-2-1.")]
        [SerializeField] private bool _loop = true;
        [Tooltip("Seconds to wait at each point.")]
        [Min(0f)]
        [SerializeField] private float _waitAtPoint = 1f;
        [SerializeField] private Color _gizmoColor = new Color(0.3f, 0.8f, 1f, 0.8f);

        private static readonly List<PatrolRoute> AllRoutes = new List<PatrolRoute>();
        private readonly List<Transform> _resolved = new List<Transform>();

        public static IReadOnlyList<PatrolRoute> All => AllRoutes;

        public bool Loop => _loop;
        public float WaitAtPoint => _waitAtPoint;

        /// <summary>The points in order.</summary>
        public IReadOnlyList<Transform> Points
        {
            get
            {
                _resolved.Clear();
                if (_points.Count > 0)
                {
                    foreach (Transform point in _points)
                    {
                        if (point != null)
                            _resolved.Add(point);
                    }
                }
                else
                {
                    foreach (Transform child in transform)
                        _resolved.Add(child);
                }

                return _resolved;
            }
        }

        /// <summary>The closest route to a position, or null if there are none.</summary>
        public static PatrolRoute FindNearest(Vector3 position)
        {
            PatrolRoute best = null;
            float bestDistance = float.MaxValue;
            foreach (PatrolRoute route in AllRoutes)
            {
                if (route == null)
                    continue;

                IReadOnlyList<Transform> points = route.Points;
                for (int i = 0; i < points.Count; i++)
                {
                    float distance = (points[i].position - position).sqrMagnitude;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = route;
                    }
                }
            }

            return best;
        }

        /// <summary>Index of the point nearest to a position.</summary>
        public int NearestIndex(Vector3 position)
        {
            IReadOnlyList<Transform> points = Points;
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < points.Count; i++)
            {
                float distance = (points[i].position - position).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => AllRoutes.Clear();

        private void OnEnable()
        {
            if (!AllRoutes.Contains(this))
                AllRoutes.Add(this);
        }

        private void OnDisable() => AllRoutes.Remove(this);

        private void OnDrawGizmos()
        {
            IReadOnlyList<Transform> points = Points;
            Gizmos.color = _gizmoColor;
            for (int i = 0; i < points.Count; i++)
            {
                Gizmos.DrawWireSphere(points[i].position, 0.3f);
                bool last = i == points.Count - 1;
                if (!last)
                    Gizmos.DrawLine(points[i].position, points[i + 1].position);
                else if (_loop && points.Count > 2)
                    Gizmos.DrawLine(points[i].position, points[0].position);
            }
        }
    }
}
