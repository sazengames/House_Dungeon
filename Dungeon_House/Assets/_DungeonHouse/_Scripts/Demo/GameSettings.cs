// DEMON INCURSION DEMO: player options (gameplay, graphics, controls, audio), saved in
// PlayerPrefs and applied at start. Volumes go to GC2's AudioManager channels and, when one
// exists, to Feel's MMSoundManager tracks.
using System;
using System.Collections.Generic;
using GameCreator.Runtime.Common;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DemonIncursion.Demo
{
    [Serializable]
    public class GameSettingsData
    {
        // Gameplay
        public string Theme = "";
        public bool ShowFps = false;
        public bool PauseWhenUnfocused = true;
        public bool ConfineCursor = false;

        // Graphics (-1 / 0 = keep what the build starts with)
        public int DisplayMode = -1;
        public int ResolutionWidth = 0;
        public int ResolutionHeight = 0;
        public int Quality = -1;
        public bool VSync = true;
        public int FrameLimit = 0;
        public int RenderScale = 100;
        public int LightingPreset = 0;
        public float Brightness = 0f;

        // Audio (0-1)
        public float Master = 1f;
        public float Music = 0.6f;
        public float Effects = 1f;
        public float Ambient = 1f;
        public float Interface = 1f;

        // Controls
        public string Bindings = "";
    }

    public static class GameSettings
    {
        private const string KEY = "DemonIncursion.Demo.Settings";

        public static readonly int[] FRAME_LIMITS = { 0, 30, 60, 90, 120, 144, 240 };
        public static readonly string[] DISPLAY_MODES = { "Fullscreen", "Borderless", "Windowed" };

        private static GameSettingsData _data;
        private static float _defaultRenderScale = -1f;

        public static GameSettingsData Data
        {
            get
            {
                if (_data == null) Load();
                return _data;
            }
        }

        /// <summary>Raised after Apply (the FPS counter and themes listen).</summary>
        public static event Action EventApplied;

        /// <summary>The input asset GC2 and the demo read keys from (set by Demo Game).</summary>
        public static InputActionAsset Input { get; set; }

        // ---------- Persistence ----------

        public static void Load()
        {
            _data = new GameSettingsData();
            string json = PlayerPrefs.GetString(KEY, "");
            if (string.IsNullOrEmpty(json)) return;

            try
            {
                JsonUtility.FromJsonOverwrite(json, _data);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Settings] Couldn't read saved settings, using defaults: {exception.Message}");
                _data = new GameSettingsData();
            }
        }

        public static void Save()
        {
            if (Input != null) Data.Bindings = Input.SaveBindingOverridesAsJson();
            PlayerPrefs.SetString(KEY, JsonUtility.ToJson(Data));
            PlayerPrefs.Save();
        }

        /// <summary>Puts one tab (or everything, with null) back to defaults.</summary>
        public static void ResetToDefaults(string tab = null)
        {
            GameSettingsData defaults = new GameSettingsData();
            GameSettingsData d = Data;
            if (tab == null || tab == "Gameplay")
            {
                d.Theme = defaults.Theme;
                d.ShowFps = defaults.ShowFps;
                d.PauseWhenUnfocused = defaults.PauseWhenUnfocused;
                d.ConfineCursor = defaults.ConfineCursor;
            }

            if (tab == null || tab == "Graphics")
            {
                d.DisplayMode = defaults.DisplayMode;
                d.ResolutionWidth = defaults.ResolutionWidth;
                d.ResolutionHeight = defaults.ResolutionHeight;
                d.Quality = defaults.Quality;
                d.VSync = defaults.VSync;
                d.FrameLimit = defaults.FrameLimit;
                d.RenderScale = defaults.RenderScale;
                d.LightingPreset = defaults.LightingPreset;
                d.Brightness = defaults.Brightness;
            }

            if (tab == null || tab == "Audio")
            {
                d.Master = defaults.Master;
                d.Music = defaults.Music;
                d.Effects = defaults.Effects;
                d.Ambient = defaults.Ambient;
                d.Interface = defaults.Interface;
            }

            if (tab == null || tab == "Controls")
            {
                Input?.RemoveAllBindingOverrides();
                d.Bindings = "";
            }

            Apply();
        }

        // ---------- Apply ----------

        public static void Apply()
        {
            ApplyGraphics();
            ApplyAudio();
            ApplyGameplay();
            EventApplied?.Invoke();
        }

        public static void ApplyBindings()
        {
            if (Input == null) return;
            Input.RemoveAllBindingOverrides();
            if (string.IsNullOrEmpty(Data.Bindings)) return;

            try
            {
                Input.LoadBindingOverridesFromJson(Data.Bindings);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Settings] Saved key bindings couldn't be loaded: {exception.Message}");
            }
        }

        public static void ApplyAudio()
        {
            GameSettingsData d = Data;

            AudioManager audio = AudioManager.Instance;
            if (audio != null)
            {
                audio.Volume.Master = Mathf.Clamp01(d.Master);
                audio.Volume.Music = Mathf.Clamp01(d.Music);
                audio.Volume.SoundEffects = Mathf.Clamp01(d.Effects);
                audio.Volume.Ambient = Mathf.Clamp01(d.Ambient);
                audio.Volume.UI = Mathf.Clamp01(d.Interface);
            }

            // Feel's MMSoundManager has its own mixer, so the same options are pushed to it too
            // (only when one exists: reading MMSoundManager.Instance would create a bare one).
            if (MoreMountains.Tools.MMSoundManager.HasInstance)
            {
                MoreMountains.Tools.MMSoundManager feel = MoreMountains.Tools.MMSoundManager.Instance;
                feel.SetVolumeMaster(Mathf.Clamp01(d.Master));
                feel.SetVolumeMusic(Mathf.Clamp01(d.Music));
                feel.SetVolumeSfx(Mathf.Clamp01(d.Effects));
                feel.SetVolumeUI(Mathf.Clamp01(d.Interface));
            }
        }

        public static void ApplyGraphics()
        {
            GameSettingsData d = Data;

            if (d.Quality >= 0 && d.Quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != d.Quality)
                QualitySettings.SetQualityLevel(d.Quality, true);

            QualitySettings.vSyncCount = d.VSync ? 1 : 0;
            Application.targetFrameRate = d.FrameLimit > 0 ? d.FrameLimit : -1;

            if (!Application.isEditor)
            {
                FullScreenMode mode = d.DisplayMode switch
                {
                    0 => FullScreenMode.ExclusiveFullScreen,
                    1 => FullScreenMode.FullScreenWindow,
                    2 => FullScreenMode.Windowed,
                    _ => Screen.fullScreenMode
                };

                int width = d.ResolutionWidth > 0 ? d.ResolutionWidth : Screen.width;
                int height = d.ResolutionHeight > 0 ? d.ResolutionHeight : Screen.height;
                if (width != Screen.width || height != Screen.height || mode != Screen.fullScreenMode)
                    Screen.SetResolution(width, height, mode);
            }

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                if (_defaultRenderScale < 0f) _defaultRenderScale = urp.renderScale;
                urp.renderScale = Mathf.Clamp(d.RenderScale, 50, 100) / 100f;
            }

            DemoLighting.Active?.Apply(d.LightingPreset, d.Brightness);
        }

        /// <summary>Editor only: the URP asset is a project file, so put its render scale back.</summary>
        public static void RestoreProjectAssets()
        {
            if (_defaultRenderScale < 0f) return;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.renderScale = _defaultRenderScale;
        }

        public static void ApplyGameplay()
        {
            if (DemonIncursion.UI.Themes.UIThemeManager.Instance == null) return;
            DemonIncursion.UI.Themes.UIThemeManager.SetTheme(Data.Theme ?? "");
        }

        // ---------- Lists for the options screen ----------

        public static List<Vector2Int> Resolutions()
        {
            List<Vector2Int> list = new List<Vector2Int>();
            foreach (Resolution r in Screen.resolutions)
            {
                Vector2Int size = new Vector2Int(r.width, r.height);
                if (!list.Contains(size)) list.Add(size);
            }

            if (list.Count == 0) list.Add(new Vector2Int(Screen.width, Screen.height));
            return list;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _data = null;
            _defaultRenderScale = -1f;
            EventApplied = null;
            Input = null;
        }
    }
}
