// DEMON INCURSION DEMO: one per scene. Holds lighting presets (sun, ambient, fog, lamps,
// exposure) so the look can be switched while playing (Options > Graphics > Lighting) to
// compare lighting set-ups. Preset 0 is the scene's own look. Baked GI (Tools > Demon
// Incursion > Demo > Bake Demo Lighting) adds bounce light on top of whichever preset is used.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DemonIncursion.Demo
{
    [Serializable]
    public class LightingPreset
    {
        public string Name = "Preset";

        [Header("Sun")]
        public Color SunColor = new Color(1f, 0.95f, 0.85f);
        public float SunIntensity = 1.3f;
        public Vector3 SunRotation = new Vector3(50f, -35f, 0f);
        [Range(0f, 1f)] public float ShadowStrength = 0.8f;

        [Header("Ambient (Gradient)")]
        public Color Sky = new Color(0.55f, 0.6f, 0.68f);
        public Color Equator = new Color(0.42f, 0.4f, 0.37f);
        public Color Ground = new Color(0.22f, 0.2f, 0.17f);
        public float AmbientIntensity = 1f;

        [Header("Fog")]
        public bool Fog;
        public Color FogColor = new Color(0.5f, 0.5f, 0.52f);
        public float FogDensity = 0.01f;

        [Header("Lamps and exposure")]
        [Tooltip("Multiplies every point and spot light in the scene")]
        public float LampMultiplier = 1f;
        [Tooltip("Post-processing exposure, in stops")]
        public float Exposure = 0f;
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/Demo/Demo Lighting")]
    public class DemoLighting : MonoBehaviour
    {
        [SerializeField] private Light m_Sun;
        [SerializeField] private List<LightingPreset> m_Presets = new List<LightingPreset>();

        private readonly Dictionary<Light, float> m_LampBase = new Dictionary<Light, float>();
        private Volume m_Volume;
        private ColorAdjustments m_Color;

        public static DemoLighting Active { get; private set; }
        public IReadOnlyList<LightingPreset> Presets => m_Presets;

        /// <summary>Editor set-up (Build Playable Demo).</summary>
        public void SetUp(Light sun, List<LightingPreset> presets)
        {
            m_Sun = sun;
            m_Presets = presets ?? new List<LightingPreset>();
        }

        public static string[] PresetNames()
        {
            if (Active == null || Active.m_Presets.Count == 0) return new[] { "Scene Default" };
            string[] names = new string[Active.m_Presets.Count];
            for (int i = 0; i < names.Length; i++) names[i] = Active.m_Presets[i].Name;
            return names;
        }

        private void Awake()
        {
            Active = this;
            if (m_Sun == null) m_Sun = RenderSettings.sun;
            if (m_Sun == null)
                foreach (Light light in FindObjectsByType<Light>())
                    if (light.type == LightType.Directional) { m_Sun = light; break; }

            foreach (Light light in FindObjectsByType<Light>())
                if (light != m_Sun && light.type != LightType.Directional) m_LampBase[light] = light.intensity;

            // Our own global volume (above the scene's) for exposure only
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Demo Lighting (runtime)";
            m_Color = profile.Add<ColorAdjustments>(true);
            m_Volume = gameObject.AddComponent<Volume>();
            m_Volume.isGlobal = true;
            m_Volume.priority = 50f;
            m_Volume.sharedProfile = profile;
        }

        private void Start()
        {
            // Post-processing (exposure) only shows on cameras that render it
            foreach (Camera camera in FindObjectsByType<Camera>())
            {
                UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = true;
            }

            Apply(GameSettings.Data.LightingPreset, GameSettings.Data.Brightness);
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            if (m_Volume != null && m_Volume.sharedProfile != null) Destroy(m_Volume.sharedProfile);
        }

        public void Apply(int index, float brightness)
        {
            if (m_Presets.Count == 0) return;
            LightingPreset p = m_Presets[Mathf.Clamp(index, 0, m_Presets.Count - 1)];

            if (m_Sun != null)
            {
                m_Sun.color = p.SunColor;
                m_Sun.intensity = p.SunIntensity;
                m_Sun.shadowStrength = p.ShadowStrength;
                m_Sun.transform.rotation = Quaternion.Euler(p.SunRotation);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.Sky * p.AmbientIntensity;
            RenderSettings.ambientEquatorColor = p.Equator * p.AmbientIntensity;
            RenderSettings.ambientGroundColor = p.Ground * p.AmbientIntensity;

            RenderSettings.fog = p.Fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = p.FogColor;
            RenderSettings.fogDensity = p.FogDensity;

            foreach (KeyValuePair<Light, float> lamp in m_LampBase)
                if (lamp.Key != null) lamp.Key.intensity = lamp.Value * p.LampMultiplier;

            if (m_Color != null) m_Color.postExposure.Override(p.Exposure + brightness);
        }
    }
}
