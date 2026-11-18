// DEMON INCURSION: Tools > Demon Incursion > Player > Add Sprint (select the player).
// Works on a player in the scene or a player prefab asset. Fills in InputSystem_Actions_ZZ and
// the "Run Locomotion State" asset.
using DemonIncursion.Movement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DemonIncursion.EditorTools
{
    public static class PlayerSprintMenu
    {
        private const string INPUT = "InputSystem_Actions_ZZ";
        private const string RUN_STATE = "Run Locomotion State";
        private const int STATE_TYPE_STATE = 2; // GC2 StateType.State

        [MenuItem("Tools/Demon Incursion/Player/Add Sprint (select the player)", false, 40)]
        private static void AddSprint()
        {
            if (Selection.gameObjects.Length == 0)
            {
                Debug.LogWarning("[Player Sprint] Select the player (in the scene or its prefab) first.");
                return;
            }

            foreach (GameObject selected in Selection.gameObjects)
            {
                string path = AssetDatabase.GetAssetPath(selected);
                if (!string.IsNullOrEmpty(path) && path.EndsWith(".prefab"))
                {
                    GameObject root = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        if (Configure(root, false)) PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }

                    Debug.Log($"[Player Sprint] Added to prefab {path}");
                }
                else if (Configure(selected, true))
                {
                    EditorSceneManager.MarkSceneDirty(selected.scene);
                    Debug.Log($"[Player Sprint] Added to {selected.name}", selected);
                }
            }
        }

        private static bool Configure(GameObject player, bool undo)
        {
            if (player.GetComponent<GameCreator.Runtime.Characters.Character>() == null)
            {
                Debug.LogWarning($"[Player Sprint] '{player.name}' has no GC2 Character.", player);
                return false;
            }

            PlayerSprint sprint = player.GetComponent<PlayerSprint>();
            if (sprint == null) sprint = undo ? Undo.AddComponent<PlayerSprint>(player) : player.AddComponent<PlayerSprint>();

            SerializedObject so = new SerializedObject(sprint);
            InputActionAsset input = Find<InputActionAsset>(INPUT, "t:InputActionAsset");
            if (input != null) so.FindProperty("m_Actions").objectReferenceValue = input;
            else Debug.LogWarning($"[Player Sprint] {INPUT} not found; assign it by hand.");

            GameCreator.Runtime.Characters.State state = Find<GameCreator.Runtime.Characters.State>(RUN_STATE, "t:State");
            SerializedProperty stateData = so.FindProperty("m_State");
            if (state != null && stateData != null)
            {
                stateData.FindPropertyRelative("m_StateType").intValue = STATE_TYPE_STATE;
                stateData.FindPropertyRelative("m_State").objectReferenceValue = state;
            }
            else Debug.LogWarning($"[Player Sprint] '{RUN_STATE}' not found; pick the run state by hand.");

            if (undo) so.ApplyModifiedProperties();
            else so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static T Find<T>(string name, string filter) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"\"{name}\" {filter}"))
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
