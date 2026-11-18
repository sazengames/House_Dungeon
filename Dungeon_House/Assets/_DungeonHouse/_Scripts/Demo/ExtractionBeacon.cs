// DEMON INCURSION DEMO: colours an extraction point's marker: green when it's open, red when
// it's closed, so exits are easy to read while testing.
using DemonIncursion.Raid;
using UnityEngine;

namespace DemonIncursion.Demo
{
    [AddComponentMenu("Demon Incursion/Demo/Extraction Beacon")]
    public class ExtractionBeacon : MonoBehaviour
    {
        [SerializeField] private ExtractionPoint m_Point;
        [SerializeField] private Renderer[] m_Renderers = new Renderer[0];
        [SerializeField] private Light m_Light;
        [SerializeField] private Color m_Open = new Color(0.2f, 1f, 0.35f);
        [SerializeField] private Color m_Closed = new Color(1f, 0.25f, 0.2f);

        private static readonly int BASE_COLOR = Shader.PropertyToID("_BaseColor");
        private static readonly int EMISSION = Shader.PropertyToID("_EmissionColor");

        private MaterialPropertyBlock m_Block;
        private int m_State = -1;
        private float m_NextCheck;

        private void Awake()
        {
            if (m_Point == null) m_Point = GetComponentInParent<ExtractionPoint>();
            m_Block = new MaterialPropertyBlock();
        }

        private void Update()
        {
            if (Time.unscaledTime < m_NextCheck) return;
            m_NextCheck = Time.unscaledTime + 0.25f;

            RaidDirector director = RaidDirector.Active;
            bool open = m_Point != null && director != null && m_Point.IsOpen(director, out _);
            int state = open ? 1 : 0;
            if (state == m_State) return;
            m_State = state;

            Color color = open ? m_Open : m_Closed;
            foreach (Renderer renderer in m_Renderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(m_Block);
                m_Block.SetColor(BASE_COLOR, new Color(color.r, color.g, color.b, 0.45f));
                m_Block.SetColor(EMISSION, color * 2f);
                renderer.SetPropertyBlock(m_Block);
            }

            if (m_Light != null) m_Light.color = color;
        }
    }
}
