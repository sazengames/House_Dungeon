using UnityEngine;

namespace DemonIncursion.AI
{
    public enum FormationShape
    {
        [Tooltip("Single file behind the leader.")] Column,
        [Tooltip("Side by side, centred on the leader.")] Row,
        [Tooltip("Side by side, extending to the leader's right (left with Mirror).")] Line,
        [Tooltip("Rows of Columns members behind the leader.")] Grid,
        [Tooltip("A diagonal line back and to the right (left with Mirror).")] Echelon,
        [Tooltip("A filled triangle behind the leader: rows of 2, 3, 4...")] Wedge,
        [Tooltip("Two arms going back from the leader, like a flock of birds.")] V,
        [Tooltip("A curved line in front of the leader (behind with Mirror). Size = radius.")] Arc,
        [Tooltip("A loose, slightly random row.")] Skirmisher,
        [Tooltip("Random spots within Size metres of the leader.")] Swarm,
        [Tooltip("Diamonds around the leader: front, sides, back, then wider diamonds.")] Diamond,
        [Tooltip("The outline of a triangle with the leader at the front point.")] Triangle,
        [Tooltip("The outline of a square around the leader.")] Square,
        [Tooltip("A ring around the leader.")] Circle
    }

    /// <summary>
    /// Formation slot offsets in the leader's local space (x = right, z = forward, metres).
    /// Slot 0 is the leader; followers are 1, 2, 3... Random shapes are stable per slot.
    /// </summary>
    public static class FormationShapes
    {
        public static Vector3 Offset(FormationShape shape, int slot, int count, Vector2 spacing, float size, int columns, bool mirror)
        {
            if (slot <= 0)
                return Vector3.zero;

            float sx = Mathf.Max(0.1f, spacing.x);
            float sz = Mathf.Max(0.1f, spacing.y);
            float side = mirror ? -1f : 1f;
            int followers = Mathf.Max(1, count - 1);

            switch (shape)
            {
                case FormationShape.Column:
                    return new Vector3(0f, 0f, -slot * sz);

                case FormationShape.Row:
                    return new Vector3(Alternate(slot) * sx, 0f, 0f);

                case FormationShape.Line:
                    return new Vector3(slot * sx * side, 0f, 0f);

                case FormationShape.Grid:
                {
                    int cols = Mathf.Max(1, columns);
                    int row = (slot - 1) / cols + 1;
                    int col = (slot - 1) % cols;
                    float x = (col - (cols - 1) * 0.5f) * sx;
                    return new Vector3(x, 0f, -row * sz);
                }

                case FormationShape.Echelon:
                    return new Vector3(slot * sx * side, 0f, -slot * sz);

                case FormationShape.Wedge:
                {
                    // Row r (1, 2, 3...) holds r + 1 members, centred
                    int row = 1;
                    int start = 1;
                    while (slot >= start + row + 1)
                    {
                        start += row + 1;
                        row++;
                    }

                    int inRow = slot - start;
                    float x = (inRow - row * 0.5f) * sx;
                    return new Vector3(x, 0f, -row * sz);
                }

                case FormationShape.V:
                {
                    int arm = (slot + 1) / 2;
                    return new Vector3((slot % 2 == 1 ? 1f : -1f) * arm * sx, 0f, -arm * sz);
                }

                case FormationShape.Arc:
                {
                    float radius = Mathf.Max(1f, size);
                    float step = Mathf.PI / (followers + 1);
                    float angle = -Mathf.PI * 0.5f + step * slot;
                    float z = Mathf.Cos(angle) * radius - radius * 0.5f;
                    return new Vector3(Mathf.Sin(angle) * radius, 0f, mirror ? -z : z);
                }

                case FormationShape.Skirmisher:
                {
                    var random = new System.Random(slot * 7919 + 13);
                    float jitterX = (float)(random.NextDouble() - 0.5) * sx * 0.8f;
                    float jitterZ = (float)(random.NextDouble() - 0.5) * sz * 1.5f;
                    return new Vector3(Alternate(slot) * sx + jitterX, 0f, jitterZ - sz * 0.5f);
                }

                case FormationShape.Swarm:
                {
                    var random = new System.Random(slot * 104729 + 7);
                    float radius = Mathf.Max(1f, size);
                    float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                    float distance = Mathf.Sqrt((float)random.NextDouble()) * radius;
                    distance = Mathf.Max(distance, sx * 0.75f);
                    return new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                }

                case FormationShape.Diamond:
                {
                    // Diamonds around a point one spacing behind the leader (the leader is the first one's front):
                    // the first holds right, left and back; each wider one adds right, left, back and front
                    float unit = Mathf.Max(sx, sz);
                    int ring;
                    int point;
                    if (slot <= 3)
                    {
                        ring = 1;
                        point = slot - 1;
                    }
                    else
                    {
                        ring = (slot - 4) / 4 + 2;
                        point = (slot - 4) % 4;
                    }

                    float r = ring * unit;
                    Vector3 center = new Vector3(0f, 0f, -unit);
                    switch (point)
                    {
                        case 0: return center + new Vector3(r, 0f, 0f);
                        case 1: return center + new Vector3(-r, 0f, 0f);
                        case 2: return center + new Vector3(0f, 0f, -r);
                        default: return center + new Vector3(0f, 0f, r);
                    }
                }

                case FormationShape.Triangle:
                {
                    // Points spread evenly along the outline; the leader is the front corner
                    float length = Mathf.Max(sx, followers * sx / 3f) * 2f;
                    Vector3 front = Vector3.zero;
                    Vector3 backRight = new Vector3(length * 0.5f, 0f, -length * 0.866f);
                    Vector3 backLeft = new Vector3(-length * 0.5f, 0f, -length * 0.866f);
                    float t = (float)slot / (followers + 1);
                    return AlongPolygon(t, front, backRight, backLeft);
                }

                case FormationShape.Square:
                {
                    float half = Mathf.Max(sx, followers * sx / 4f) * 0.5f + sx * 0.5f;
                    Vector3 a = new Vector3(-half, 0f, 0f);
                    Vector3 b = new Vector3(half, 0f, 0f);
                    Vector3 c = new Vector3(half, 0f, -half * 2f);
                    Vector3 d = new Vector3(-half, 0f, -half * 2f);
                    float t = (float)(slot - 1) / followers;
                    return AlongPolygon(t, a, b, c, d);
                }

                case FormationShape.Circle:
                {
                    float radius = Mathf.Max(size * 0.5f, followers * sx / (Mathf.PI * 2f));
                    float angle = (slot - 1) * Mathf.PI * 2f / followers;
                    return new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
                }
            }

            return Vector3.zero;
        }

        /// <summary>1, -1, 2, -2, 3... for slots 1, 2, 3, 4, 5...</summary>
        private static float Alternate(int slot) => ((slot + 1) / 2) * (slot % 2 == 1 ? 1f : -1f);

        /// <summary>A point at fraction t (0..1) of the way around a closed outline.</summary>
        private static Vector3 AlongPolygon(float t, params Vector3[] corners)
        {
            float total = 0f;
            for (int i = 0; i < corners.Length; i++)
                total += Vector3.Distance(corners[i], corners[(i + 1) % corners.Length]);

            float target = Mathf.Repeat(t, 1f) * total;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 a = corners[i];
                Vector3 b = corners[(i + 1) % corners.Length];
                float edge = Vector3.Distance(a, b);
                if (target <= edge)
                    return Vector3.Lerp(a, b, edge > 0f ? target / edge : 0f);
                target -= edge;
            }

            return corners[0];
        }
    }
}
