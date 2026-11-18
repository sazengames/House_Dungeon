using DemonIncursion.Inventory;
using DemonIncursion.Raid;
using GameCreator.Runtime.Inventory;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.EditorTools
{
    /// <summary>
    /// Tools > Demon Incursion > Raid: one-click setup for the hub / raid loop.
    /// </summary>
    public static class RaidSetupMenu
    {
        private const string MENU = "Tools/Demon Incursion/Raid/";
        private const string HUD_UXML = "RaidHud";
        private const string PANEL_SETTINGS = "GamePanelSettings";

        // RAID SCENE: ----------------------------------------------------------------------------

        [MenuItem(MENU + "Add Raid Director + HUD to Scene (raid scene)", false, 10)]
        private static void AddDirector()
        {
            RaidDirector director = Object.FindAnyObjectByType<RaidDirector>(FindObjectsInactive.Include);
            if (director == null)
            {
                GameObject gameObject = new GameObject("Raid Director");
                Undo.RegisterCreatedObjectUndo(gameObject, "Add Raid Director");
                director = gameObject.AddComponent<RaidDirector>();
            }

            AddHud();
            Selection.activeGameObject = director.gameObject;
            EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            Debug.Log("[Raid] Raid Director ready. Set its Hub Scene and Raid Minutes, then add Extraction Points.", director);
        }

        [MenuItem(MENU + "Add Extraction Point", false, 11)]
        private static void AddExit()
        {
            GameObject gameObject = new GameObject("Extraction Point");
            Undo.RegisterCreatedObjectUndo(gameObject, "Add Extraction Point");
            gameObject.AddComponent<ExtractionPoint>();

            SceneView view = SceneView.lastActiveSceneView;
            if (view != null) gameObject.transform.position = view.pivot;

            Selection.activeGameObject = gameObject;
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }

        // ANY SCENE: -----------------------------------------------------------------------------

        [MenuItem(MENU + "Add Raid HUD to Scene (hub and raid)", false, 12)]
        private static void AddHud()
        {
            if (Object.FindAnyObjectByType<RaidHud>(FindObjectsInactive.Include) != null) return;

            VisualTreeAsset uxml = Find<VisualTreeAsset>(HUD_UXML, "t:VisualTreeAsset");
            PanelSettings settings = Find<PanelSettings>(PANEL_SETTINGS, "t:PanelSettings");
            if (uxml == null || settings == null)
            {
                Debug.LogError("[Raid] RaidHud.uxml or GamePanelSettings not found");
                return;
            }

            GameObject gameObject = new GameObject("Raid HUD (UI Toolkit)");
            Undo.RegisterCreatedObjectUndo(gameObject, "Add Raid HUD");

            PanelRenderer panel = gameObject.AddComponent<PanelRenderer>();
            panel.panelSettings = settings;
            panel.visualTreeAsset = uxml;
            panel.sortingOrder = 5;
            gameObject.AddComponent<RaidHud>();

            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }

        // Selection = the player (scene object or prefab): its inventory loses everything on
        // death, the SecureBag child keeps its items.
        [MenuItem(MENU + "Set Up Player Bags (select the player)", false, 30)]
        private static void SetUpPlayer()
        {
            foreach (GameObject selected in Selection.gameObjects)
            {
                Edit(selected, root =>
                {
                    Bag bag = root.GetComponent<Bag>();
                    if (bag == null)
                    {
                        Debug.LogWarning($"[Raid] {root.name} has no Bag on it; select the player");
                        return false;
                    }

                    Persist(bag.gameObject, "player", true);

                    Transform pouch = root.transform.Find("SecureBag");
                    if (pouch != null && pouch.GetComponent<Bag>() != null) Persist(pouch.gameObject, "pouch", false);
                    else Debug.LogWarning($"[Raid] {root.name} has no 'SecureBag' child with a Bag; the pouch isn't kept");

                    return true;
                });
            }
        }

        // Selection = a container in the hub (e.g. a Metal Box): becomes the stash.
        [MenuItem(MENU + "Make Selected Container the Stash (hub)", false, 31)]
        private static void MakeStash()
        {
            foreach (GameObject selected in Selection.gameObjects)
            {
                Edit(selected, root =>
                {
                    Bag bag = root.GetComponentInChildren<Bag>(true);
                    if (bag == null)
                    {
                        Debug.LogWarning($"[Raid] {root.name} has no Bag; select a container");
                        return false;
                    }

                    Persist(bag.gameObject, "stash", false);

                    LootContainer container = root.GetComponentInChildren<LootContainer>(true);
                    if (container != null)
                    {
                        SerializedObject so = new SerializedObject(container);
                        so.FindProperty("m_ContainerName").stringValue = "Stash";
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }

                    Debug.Log($"[Raid] {root.name} is the stash. Make its Bag grid as big as you like.");
                    return true;
                });
            }
        }

        // HELPERS: -------------------------------------------------------------------------------

        private static void Persist(GameObject target, string key, bool loseOnDeath)
        {
            RaidBagPersistence persistence = target.GetComponent<RaidBagPersistence>();
            if (persistence == null) persistence = target.AddComponent<RaidBagPersistence>();

            SerializedObject so = new SerializedObject(persistence);
            so.FindProperty("m_Key").stringValue = key;
            so.FindProperty("m_LoseOnDeath").boolValue = loseOnDeath;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(persistence);
        }

        // Prefab assets are edited in place; scene objects directly.
        private static void Edit(GameObject selected, System.Func<GameObject, bool> change)
        {
            string path = AssetDatabase.GetAssetPath(selected);
            if (string.IsNullOrEmpty(path))
            {
                if (change(selected)) EditorSceneManager.MarkSceneDirty(selected.scene);
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (change(root)) PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static T Find<T>(string name, string filter) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"{name} {filter}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != name) continue;
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null) return asset;
            }

            return null;
        }
    }
}
