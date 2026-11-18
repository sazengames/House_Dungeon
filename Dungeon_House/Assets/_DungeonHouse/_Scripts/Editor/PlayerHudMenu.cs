// DEMON INCURSION: Tools > Demon Incursion > UI > Add Player HUD to Scene.
using DemonIncursion.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.EditorTools
{
    public static class PlayerHudMenu
    {
        public const string UXML = "Assets/Thirdparty/UI/PlayerHud/PlayerHud.uxml";
        public const string PANEL_SETTINGS = "Assets/Thirdparty/UI/Shared/GamePanelSettings.asset";

        [MenuItem("Tools/Demon Incursion/UI/Add Player HUD to Scene", false, 20)]
        private static void AddFromMenu()
        {
            GameObject hud = Add();
            if (hud != null) Selection.activeGameObject = hud;
        }

        public static GameObject Add()
        {
            PlayerHudUI existing = Object.FindAnyObjectByType<PlayerHudUI>(FindObjectsInactive.Include);
            if (existing != null) return existing.gameObject;

            VisualTreeAsset tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UXML);
            PanelSettings settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PANEL_SETTINGS);
            if (tree == null || settings == null)
            {
                Debug.LogError($"[Player HUD] Missing {(tree == null ? UXML : PANEL_SETTINGS)}");
                return null;
            }

            GameObject go = new GameObject("Player HUD (UI Toolkit)");
            Undo.RegisterCreatedObjectUndo(go, "Add Player HUD");
            PanelRenderer panel = go.AddComponent<PanelRenderer>();
            panel.panelSettings = settings;
            panel.visualTreeAsset = tree;
            panel.sortingOrder = 6;
            go.AddComponent<PlayerHudUI>();

            EditorSceneManager.MarkSceneDirty(go.scene);
            return go;
        }
    }
}
