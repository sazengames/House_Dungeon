// DEMON INCURSION DEMO: one per game (kept between scenes). Scene flow (menu, hub, raids),
// pause, locking the player while a menu is open, and applying the saved options.
// Every demo scene has one; the first one wins, the others remove themselves.
using System;
using System.Collections.Generic;
using DemonIncursion.Raid;
using GameCreator.Runtime.Characters;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace DemonIncursion.Demo
{
    [Serializable]
    public class RaidLevel
    {
        [Tooltip("Scene name as in the Build Profile scene list")]
        public string Scene = "";
        public string Title = "";
        [TextArea] public string Description = "";
    }

    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Demon Incursion/Demo/Demo Game")]
    public class DemoGame : MonoBehaviour
    {
        [Tooltip("The input asset GC2 uses (InputSystem_Actions_ZZ). Key rebinding changes it")]
        [SerializeField] private InputActionAsset m_Input;
        [SerializeField] private string m_MainMenuScene = "Demo_MainMenu";
        [SerializeField] private string m_HubScene = "Demo_Hub";
        [SerializeField] private List<RaidLevel> m_RaidLevels = new List<RaidLevel>();

        [Tooltip("Action maps switched off while a menu is open, so the player can't move or shoot")]
        [SerializeField] private string[] m_GameplayMaps = { "Player", "Inventory" };

        private static readonly HashSet<object> LOCKS = new HashSet<object>();
        private static bool _hasSession;

        private CursorLockMode m_CursorLock;
        private bool m_CursorVisible = true;
        private bool m_Locked;
        private Character m_LockedCharacter;

        public static DemoGame Instance { get; private set; }

        /// <summary>The pause menu is open (time is stopped).</summary>
        public static bool IsPaused { get; private set; }

        /// <summary>A menu, the options or a conversation has the player's attention.</summary>
        public static bool IsLocked => LOCKS.Count > 0;

        public static event Action<bool> EventPauseChange;

        public InputActionAsset Input => m_Input;
        public IReadOnlyList<RaidLevel> RaidLevels => m_RaidLevels;
        public string HubScene => m_HubScene;
        public string MainMenuScene => m_MainMenuScene;

        public bool InMainMenu => SceneManager.GetActiveScene().name == m_MainMenuScene;
        public bool InRaid => RaidDirector.Active != null;

        /// <summary>A game was started this session (the main menu shows Continue).</summary>
        public static bool HasSession => _hasSession;

        // ---------- Unity ----------

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);

            GameSettings.Input = m_Input;
            GameSettings.Load();
            GameSettings.ApplyBindings();
            m_Input?.FindActionMap("Menu")?.Enable();

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start() => GameSettings.Apply();

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }

        private void OnApplicationQuit()
        {
            GameSettings.Save();
            if (Application.isEditor) GameSettings.RestoreProjectAssets();
        }

        private void OnApplicationFocus(bool focus)
        {
            if (focus || !GameSettings.Data.PauseWhenUnfocused) return;
            if (InMainMenu || IsPaused) return;
            DemoOverlayUI.Instance?.OpenPause();
        }

        private void LateUpdate()
        {
            if (!IsLocked && GameSettings.Data.ConfineCursor && !InMainMenu && Cursor.lockState == CursorLockMode.None)
                Cursor.lockState = CursorLockMode.Confined;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // A new scene starts unpaused with the player in control
            LOCKS.Clear();
            Release();
            if (IsPaused) SetPaused(false);
            if (scene.name != m_MainMenuScene) _hasSession = true;
            GameSettings.ApplyAudio();
        }

        // ---------- Input ----------

        /// <summary>An action from the input asset, as "Map/Action".</summary>
        public InputAction Action(string path) => m_Input != null ? m_Input.FindAction(path) : null;

        // ---------- Pause and locks ----------

        public static void SetPaused(bool paused)
        {
            if (IsPaused == paused) return;
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = false;
            EventPauseChange?.Invoke(paused);
        }

        /// <summary>Takes control away from the player while something (a menu) is open.</summary>
        public static void Lock(object owner)
        {
            if (owner == null || !LOCKS.Add(owner)) return;
            Instance?.Hold();
        }

        public static void Unlock(object owner)
        {
            if (owner == null || !LOCKS.Remove(owner)) return;
            if (LOCKS.Count == 0) Instance?.Release();
        }

        private void Hold()
        {
            if (m_Locked) return;
            m_Locked = true;

            m_CursorLock = Cursor.lockState;
            m_CursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            foreach (string map in m_GameplayMaps)
                m_Input?.FindActionMap(map)?.Disable();

            m_LockedCharacter = DemonIncursion.AI.AICharacters.FindPlayer();
            if (m_LockedCharacter != null && m_LockedCharacter.Player != null)
                m_LockedCharacter.Player.IsControllable = false;
        }

        private void Release()
        {
            if (!m_Locked) return;
            m_Locked = false;

            Cursor.lockState = m_CursorLock;
            Cursor.visible = m_CursorVisible;

            foreach (string map in m_GameplayMaps)
                m_Input?.FindActionMap(map)?.Enable();

            if (m_LockedCharacter != null && m_LockedCharacter.Player != null)
                m_LockedCharacter.Player.IsControllable = true;
            m_LockedCharacter = null;
        }

        // ---------- Scene flow ----------

        public void NewGame()
        {
            RaidSession.Reset();
            Load(m_HubScene);
        }

        public void ContinueGame() => Load(m_HubScene);

        public void LoadMainMenu() => Load(m_MainMenuScene);

        public void Deploy(string raidScene)
        {
            if (string.IsNullOrEmpty(raidScene)) return;
            SetPaused(false);
            LOCKS.Clear();
            Release();
            RaidSession.Deploy(raidScene);
        }

        /// <summary>Leaves the raid early: counts as missing in action (gear lost, pouch kept).</summary>
        public void AbandonRaid()
        {
            SetPaused(false);
            LOCKS.Clear();
            Release();
            if (RaidDirector.Active != null) RaidDirector.Active.End(RaidResult.MissingInAction, string.Empty);
            else Load(m_HubScene);
        }

        public void Quit()
        {
            GameSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Load(string scene)
        {
            SetPaused(false);
            LOCKS.Clear();
            Release();
            if (string.IsNullOrEmpty(scene)) return;

            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError($"[Demo] Scene '{scene}' isn't in the Build Profile scene list. Run Tools > Demon Incursion > Demo > Build Playable Demo.");
                return;
            }

            if (InRaid || SceneManager.GetActiveScene().name == m_HubScene) RaidSession.CaptureAll();
            SceneManager.LoadScene(scene);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            IsPaused = false;
            LOCKS.Clear();
            _hasSession = false;
            EventPauseChange = null;
        }
    }
}
