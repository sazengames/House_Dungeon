// DEMON INCURSION: the shot line of the Hitscan ability (Emerald AI). A pooled LineRenderer that
// fades out over the shot's Duration, like GC2 Shooter's raycast line.
using System.Collections.Generic;
using UnityEngine;

namespace EmeraldGC2
{
    [AddComponentMenu("")]
    [RequireComponent(typeof(LineRenderer))]
    public class HitscanTracer : MonoBehaviour
    {
        private static readonly Stack<HitscanTracer> POOL = new Stack<HitscanTracer>();
        private static Material s_DefaultMaterial;
        private static Transform s_Root;

        private LineRenderer m_Line;
        private Color m_Color;
        private float m_Duration;
        private float m_Started;

        public static void Show(Vector3 from, Vector3 to, float duration, Material material, Color color,
            float width, LineTextureMode textureMode, LineAlignment alignment)
        {
            if (duration <= 0f) return;

            HitscanTracer tracer = null;
            while (POOL.Count > 0 && tracer == null) tracer = POOL.Pop();
            if (tracer == null) tracer = Create();

            tracer.Play(from, to, duration, material != null ? material : DefaultMaterial(), color, width, textureMode, alignment);
        }

        private static HitscanTracer Create()
        {
            if (s_Root == null)
            {
                s_Root = new GameObject("Hitscan Tracers").transform;
                DontDestroyOnLoad(s_Root.gameObject);
            }

            GameObject go = new GameObject("Hitscan Tracer");
            go.transform.SetParent(s_Root, false);
            HitscanTracer tracer = go.AddComponent<HitscanTracer>();
            tracer.m_Line = go.GetComponent<LineRenderer>();
            tracer.m_Line.positionCount = 2;
            tracer.m_Line.useWorldSpace = true;
            tracer.m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tracer.m_Line.receiveShadows = false;
            return tracer;
        }

        private static Material DefaultMaterial()
        {
            if (s_DefaultMaterial != null) return s_DefaultMaterial;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            s_DefaultMaterial = new Material(shader) { name = "Hitscan Tracer (default)" };
            return s_DefaultMaterial;
        }

        private void Play(Vector3 from, Vector3 to, float duration, Material material, Color color,
            float width, LineTextureMode textureMode, LineAlignment alignment)
        {
            gameObject.SetActive(true);
            m_Line.sharedMaterial = material;
            m_Line.textureMode = textureMode;
            m_Line.alignment = alignment;
            m_Line.startWidth = width;
            m_Line.endWidth = width;
            m_Line.SetPosition(0, from);
            m_Line.SetPosition(1, to);

            m_Color = color;
            m_Duration = duration;
            m_Started = Time.time;
            SetAlpha(1f);
        }

        private void Update()
        {
            float t = (Time.time - m_Started) / m_Duration;
            if (t >= 1f)
            {
                gameObject.SetActive(false);
                POOL.Push(this);
                return;
            }

            SetAlpha(1f - t);
        }

        private void SetAlpha(float alpha)
        {
            Color c = m_Color;
            c.a *= alpha;
            m_Line.startColor = c;
            m_Line.endColor = c;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            POOL.Clear();
            s_Root = null;
        }
    }
}
