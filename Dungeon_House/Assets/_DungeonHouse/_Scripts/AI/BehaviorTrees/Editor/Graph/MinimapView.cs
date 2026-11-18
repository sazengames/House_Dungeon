// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// A small overview of the whole graph in the canvas corner. Nodes are drawn as colored blocks and
    /// the visible area as a white frame. Click or drag on it to move the view.
    /// </summary>
    public class MinimapView : VisualElement
    {
        private const float Width = 200f;
        private const float Height = 140f;
        private const float Padding = 6f;

        private readonly GraphCanvas _canvas;
        private float _scale = 1f;
        private Vector2 _offset;
        private bool _dragging;

        public MinimapView(GraphCanvas canvas)
        {
            _canvas = canvas;

            style.position = Position.Absolute;
            style.right = 8;
            style.bottom = 22;
            style.width = Width;
            style.height = Height;
            style.backgroundColor = new Color(0.08f, 0.08f, 0.08f, 0.85f);
            PortElement.SetBorder(this, 1f, new Color(1f, 1f, 1f, 0.15f));
            PortElement.SetRadius(this, 4f);
            tooltip = "Minimap: click or drag to move the view";

            generateVisualContent += Draw;

            RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0)
                    return;
                _dragging = true;
                this.CapturePointer(evt.pointerId);
                Jump(evt.localPosition);
                evt.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!_dragging)
                    return;
                Jump(evt.localPosition);
                evt.StopPropagation();
            });
            RegisterCallback<PointerUpEvent>(evt =>
            {
                if (!_dragging)
                    return;
                _dragging = false;
                if (this.HasPointerCapture(evt.pointerId))
                    this.ReleasePointer(evt.pointerId);
                evt.StopPropagation();
            });
            RegisterCallback<PointerCaptureOutEvent>(_ => _dragging = false);
            RegisterCallback<WheelEvent>(evt => evt.StopPropagation());
        }

        private void Jump(Vector2 local)
        {
            if (_scale <= 0f)
                return;

            _canvas.CenterOn((local - _offset) / _scale);
        }

        private void Draw(MeshGenerationContext context)
        {
            // Bounds of everything (nodes, groups, and the visible area so the frame always fits)
            Rect view = _canvas.VisibleContentRect;
            bool any = false;
            Rect bounds = default;

            foreach (TaskNodeView node in _canvas.NodeViews)
            {
                bounds = any ? Union(bounds, node.Rect) : node.Rect;
                any = true;
            }

            foreach (GroupView group in _canvas.GroupViews)
            {
                bounds = any ? Union(bounds, group.Group.rect) : group.Group.rect;
                any = true;
            }

            if (!any)
                return;

            bounds = Union(bounds, view);

            float usableW = Width - Padding * 2f;
            float usableH = Height - Padding * 2f;
            _scale = Mathf.Min(usableW / Mathf.Max(1f, bounds.width), usableH / Mathf.Max(1f, bounds.height));
            Vector2 size = bounds.size * _scale;
            _offset = new Vector2(Padding + (usableW - size.x) * 0.5f, Padding + (usableH - size.y) * 0.5f) - bounds.position * _scale;

            Painter2D painter = context.painter2D;

            foreach (GroupView group in _canvas.GroupViews)
            {
                Color color = group.Group.color;
                FillRect(painter, ToMap(group.Group.rect), new Color(color.r, color.g, color.b, 0.35f));
            }

            foreach (TaskNodeView node in _canvas.NodeViews)
            {
                Color color = TaskNodeView.KindColor(node.Task);
                if (node.LiveStatus == TaskStatus.Running)
                    color = TaskNodeView.RunningColor;
                else if (node.Selected)
                    color = TaskNodeView.SelectedColor;
                FillRect(painter, ToMap(node.Rect), color);
            }

            // Visible area
            Rect frame = ToMap(view);
            painter.strokeColor = new Color(1f, 1f, 1f, 0.8f);
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(frame.xMin, frame.yMin));
            painter.LineTo(new Vector2(frame.xMax, frame.yMin));
            painter.LineTo(new Vector2(frame.xMax, frame.yMax));
            painter.LineTo(new Vector2(frame.xMin, frame.yMax));
            painter.ClosePath();
            painter.Stroke();
        }

        private Rect ToMap(Rect content) =>
            new Rect(content.position * _scale + _offset, Vector2.Max(content.size * _scale, new Vector2(2f, 2f)));

        private static void FillRect(Painter2D painter, Rect rect, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMin));
            painter.LineTo(new Vector2(rect.xMax, rect.yMax));
            painter.LineTo(new Vector2(rect.xMin, rect.yMax));
            painter.ClosePath();
            painter.Fill();
        }

        private static Rect Union(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
    }
}
