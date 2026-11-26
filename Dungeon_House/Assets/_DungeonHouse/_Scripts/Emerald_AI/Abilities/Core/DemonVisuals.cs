// DEMON INCURSION: lines (laser sights, beams, chains) and ground warning circles for the
// Demon abilities. Made at runtime, no prefabs needed (a prefab can still be used on top).
using System;
using UnityEngine;

namespace EmeraldGC2
{
    [Serializable]
    public class DemonLineData
    {
        [Tooltip("Line material. Empty = a plain coloured line")]
        public Material Material;
        public Color Color = new Color(1f, 0.15f, 0.1f, 0.85f);
        public float Width = 0.04f;
        public LineTextureMode TextureMode = LineTextureMode.Stretch;
    }

    [AddComponentMenu("")]
    [RequireComponent(typeof(LineRenderer))]
    public class DemonLine : MonoBehaviour
    {
        private static Material s_Default;
        private LineRenderer m_Line;
        private Color m_Color;

        public static DemonLine Create(string name, DemonLineData data)
        {
            GameObject go = new GameObject(name);
            DemonLine line = go.AddComponent<DemonLine>();
            line.m_Line = go.GetComponent<LineRenderer>();
            line.m_Line.useWorldSpace = true;
            line.m_Line.positionCount = 2;
            line.m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.m_Line.receiveShadows = false;
            line.Setup(data);
            return line;
        }

        public void Setup(DemonLineData data)
        {
            if (data == null) data = new DemonLineData();
            this.m_Line.sharedMaterial = data.Material != null ? data.Material : DefaultMaterial();
            this.m_Line.textureMode = data.TextureMode;
            this.m_Line.startWidth = data.Width;
            this.m_Line.endWidth = data.Width;
            this.m_Color = data.Color;
            this.SetAlpha(1f);
        }

        public void Set(Vector3 from, Vector3 to)
        {
            this.m_Line.SetPosition(0, from);
            this.m_Line.SetPosition(1, to);
        }

        public void SetWidth(float width)
        {
            this.m_Line.startWidth = width;
            this.m_Line.endWidth = width;
        }

        public void SetAlpha(float alpha)
        {
            Color c = this.m_Color;
            c.a *= Mathf.Clamp01(alpha);
            this.m_Line.startColor = c;
            this.m_Line.endColor = c;
        }

        public void Remove()
        {
            if (this != null) Destroy(this.gameObject);
        }

        /// <summary>Safety net: removes the line after some seconds even if its ability stopped early.</summary>
        public DemonLine RemoveAfter(float seconds)
        {
            Destroy(this.gameObject, Mathf.Max(0.05f, seconds));
            return this;
        }

        public void Show(bool show) => this.m_Line.enabled = show;

        public static Material DefaultMaterial()
        {
            if (s_Default != null) return s_Default;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            s_Default = new Material(shader) { name = "Demon Line (default)" };
            return s_Default;
        }
    }

    [Serializable]
    public class DemonMarkerData
    {
        [Tooltip("Draw a glowing circle on the ground where the attack will land")]
        public bool DrawCircle = true;
        public Color Color = new Color(1f, 0.1f, 0.05f, 0.8f);
        public float LineWidth = 0.08f;
        [Tooltip("Optional prefab spawned at the spot too (decal, particles)")]
        public GameObject MarkerPrefab;
    }

    /// <summary>A ground circle that pulses and shrinks inward until it goes off.</summary>
    [AddComponentMenu("")]
    [RequireComponent(typeof(LineRenderer))]
    public class DemonGroundMarker : MonoBehaviour
    {
        private const int SEGMENTS = 48;

        private LineRenderer m_Line;
        private float m_Radius;
        private float m_Duration;
        private float m_Started;
        private Color m_Color;
        private GameObject m_Prefab;

        public static DemonGroundMarker Show(Vector3 position, float radius, float seconds, DemonMarkerData data)
        {
            if (data == null) data = new DemonMarkerData();

            GameObject go = new GameObject("Demon Ground Marker");
            go.transform.position = GroundPoint(position) + Vector3.up * 0.05f;

            DemonGroundMarker marker = go.AddComponent<DemonGroundMarker>();
            marker.m_Line = go.GetComponent<LineRenderer>();
            marker.m_Line.useWorldSpace = false;
            marker.m_Line.loop = true;
            marker.m_Line.positionCount = SEGMENTS;
            marker.m_Line.startWidth = data.LineWidth;
            marker.m_Line.endWidth = data.LineWidth;
            marker.m_Line.sharedMaterial = DemonLine.DefaultMaterial();
            marker.m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marker.m_Line.enabled = data.DrawCircle;

            marker.m_Radius = radius;
            marker.m_Duration = Mathf.Max(0.05f, seconds);
            marker.m_Started = Time.time;
            marker.m_Color = data.Color;

            if (data.MarkerPrefab != null)
            {
                marker.m_Prefab = Instantiate(data.MarkerPrefab, go.transform.position, Quaternion.identity, go.transform);
            }

            marker.Draw(1f);
            Destroy(go, marker.m_Duration + 0.05f);
            return marker;
        }

        private void Update()
        {
            float t = Mathf.Clamp01((Time.time - this.m_Started) / this.m_Duration);
            this.Draw(1f - t);
        }

        private void Draw(float remaining)
        {
            if (!this.m_Line.enabled) return;

            // outer ring stays, pulse gets faster as it gets closer to going off
            float pulse = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * Mathf.Lerp(16f, 4f, remaining)));
            Color c = this.m_Color;
            c.a *= pulse;
            this.m_Line.startColor = c;
            this.m_Line.endColor = c;

            for (int i = 0; i < SEGMENTS; i++)
            {
                float a = i * Mathf.PI * 2f / SEGMENTS;
                this.m_Line.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * this.m_Radius);
            }
        }

        public static Vector3 GroundPoint(Vector3 position)
        {
            // skip characters standing on the spot, land on the floor under them
            RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * 2f, Vector3.down, 20f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            float best = float.MaxValue;
            Vector3 point = position;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.GetComponentInParent<EmeraldAI.IDamageable>() != null) continue;
                if (hit.collider is CharacterController) continue;
                if (hit.distance >= best) continue;

                best = hit.distance;
                point = hit.point;
            }

            return point;
        }
    }
}
