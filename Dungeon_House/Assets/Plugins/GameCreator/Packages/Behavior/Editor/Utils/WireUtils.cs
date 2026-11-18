using GameCreator.Runtime.Behavior;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameCreator.Editor.Behavior
{
    internal static class WireUtils
    {
        public const int WIRE_THICKNESS = 2;
        private const float PORT_OFFSET = 0f;
        
        private const float BEZIER_DIAMETER = 16.0f;
        private const float BEZIER_RADIUS = BEZIER_DIAMETER * 0.5f;
        
        private const float ARROW_HEIGHT = 10f;
        private const float ARROW_WIDTH = 7f;
        
        // PROPERTIES: ----------------------------------------------------------------------------

        private static float GetPortOffset(TGraphTool graphTool)
        {
            return PORT_OFFSET * graphTool.View.Scale;
        }
        
        private static float GetBezierDiameter(TGraphTool graphTool)
        {
            return BEZIER_DIAMETER * graphTool.View.Scale;
        }
        
        private static float GetBezierRadius(TGraphTool graphTool)
        {
            return BEZIER_RADIUS * graphTool.View.Scale;
        }
        
        // PUBLIC METHODS: ------------------------------------------------------------------------
        
        public static void DrawLinear(
            Painter2D painter,
            Vector2 a, Vector2 b,
            bool drawDirection)
        {
            painter.BeginPath();
            
            painter.MoveTo(a);
            painter.LineTo(b);
            
            painter.Stroke();

            if (!drawDirection) return;
            
            Vector2 position = (a + b) * 0.5f;
            Vector2 direction = (b - a).normalized;
            
            DrawWireArrow(painter, position, direction);
        }
        
        public static void DrawBezier(
            Painter2D painter, 
            TGraphTool graphTool,
            Vector2 p1, Vector2 p4,
            Vector2 dir1, Vector2 dir2,
            bool drawDirection)
        {
            // DEMON INCURSION: smooth S-shaped wire
            if (GraphModern.CurvedWires)
            {
                CurvedControls(graphTool, p1, p4, dir1, dir2, out Vector2 c1, out Vector2 c2);

                painter.BeginPath();
                painter.MoveTo(p1);
                painter.BezierCurveTo(c1, c2, p4);
                painter.Stroke();

                if (!drawDirection) return;
                Vector2 middle = Cubic(p1, c1, c2, p4, 0.5f);
                Vector2 tangent = (Cubic(p1, c1, c2, p4, 0.52f) - Cubic(p1, c1, c2, p4, 0.48f)).normalized;
                DrawWireArrow(painter, middle, tangent);
                return;
            }

            float offset = GetPortOffset(graphTool) + GetBezierDiameter(graphTool);
            
            float totalDistance = Vector2.Distance(p1, p4);

            offset = Mathf.Min(offset, (totalDistance - offset) * 0.5f);
            offset = Mathf.Max(offset, 0f);

            Vector2 p2 = p1 - dir1 * offset * Vector2.left;
            Vector2 p3 = p4 - dir2 * offset * Vector2.left;
            
            painter.BeginPath();
            
            painter.MoveTo(p1);
            painter.LineTo(p2 - (p2 - p1).normalized * GetBezierRadius(graphTool));

            Vector2 wireDirection = (p2 - p3).normalized;
            
            painter.BezierCurveTo(p2, p2, p2 - wireDirection * GetBezierRadius(graphTool));
            painter.LineTo(p3 + wireDirection * GetBezierRadius(graphTool));
            
            painter.BezierCurveTo(p3, p3, p4 - (p4 - p3).normalized * GetBezierRadius(graphTool));
            painter.LineTo(p4);
            
            painter.Stroke();
            
            if (!drawDirection) return;
            
            Vector2 position = (p2 + p3) * 0.5f;
            Vector2 direction = (p3 - p2).normalized;
            
            DrawWireArrow(painter, position, direction);
        }
        
        // DEMON INCURSION: ------------------------------------------------------------------------

        /// <summary>A point along a wire, t from 0 (output) to 1 (input).</summary>
        public static Vector2 PointOnWire(TGraphTool graphTool, Vector2 a, Vector2 b,
            Vector2 dirA, Vector2 dirB, WireShape shape, float t)
        {
            if (shape == WireShape.Linear) return Vector2.Lerp(a, b, t);

            if (GraphModern.CurvedWires)
            {
                CurvedControls(graphTool, a, b, dirA, dirB, out Vector2 c1, out Vector2 c2);
                return Cubic(a, c1, c2, b, t);
            }

            float offset = GetPortOffset(graphTool) + GetBezierDiameter(graphTool);
            float totalDistance = Vector2.Distance(a, b);
            offset = Mathf.Max(Mathf.Min(offset, (totalDistance - offset) * 0.5f), 0f);

            Vector2 p2 = a - dirA * offset * Vector2.left;
            Vector2 p3 = b - dirB * offset * Vector2.left;

            float l1 = Vector2.Distance(a, p2);
            float l2 = Vector2.Distance(p2, p3);
            float l3 = Vector2.Distance(p3, b);
            float length = Mathf.Max(0.0001f, l1 + l2 + l3);
            float d = t * length;

            if (d <= l1) return Vector2.Lerp(a, p2, l1 > 0f ? d / l1 : 0f);
            d -= l1;
            if (d <= l2) return Vector2.Lerp(p2, p3, l2 > 0f ? d / l2 : 0f);
            d -= l2;
            return Vector2.Lerp(p3, b, l3 > 0f ? d / l3 : 1f);
        }

        // Port directions are "up is +y"; the panel's y axis points down.
        private static void CurvedControls(TGraphTool graphTool, Vector2 a, Vector2 b,
            Vector2 dirA, Vector2 dirB, out Vector2 c1, out Vector2 c2)
        {
            Vector2 outA = new Vector2(dirA.x, -dirA.y);
            Vector2 outB = new Vector2(dirB.x, -dirB.y);

            // Pull along the port's own axis: big for long vertical drops, small when the two
            // ports sit side by side, so wires never loop back on themselves.
            float scale = graphTool.View.Scale;
            float along = Mathf.Abs(Vector2.Dot(b - a, outA));
            float pull = Mathf.Clamp(along * 0.5f, 10f * scale, 140f * scale);

            c1 = a + outA * pull;
            c2 = b + outB * pull;
        }

        private static Vector2 Cubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
        }

        // PRIVATE METHODS: -----------------------------------------------------------------------

        private static void DrawWireArrow(Painter2D painter, Vector2 position, Vector2 direction)
        {
            Vector2 perpendicular = new Vector2(direction.y, -direction.x);
            
            Vector2 p1 = position + direction * ARROW_HEIGHT * 0.5f;
            Vector2 p2 = position + perpendicular * ARROW_WIDTH - direction * ARROW_HEIGHT * 0.5f;
            Vector2 p3 = position - perpendicular * ARROW_WIDTH - direction * ARROW_HEIGHT * 0.5f;
            
            painter.BeginPath();
            
            painter.MoveTo(p1);
            painter.LineTo(p2);
            painter.LineTo(p3);
            
            painter.ClosePath();
            painter.Fill();
        }
    }
}