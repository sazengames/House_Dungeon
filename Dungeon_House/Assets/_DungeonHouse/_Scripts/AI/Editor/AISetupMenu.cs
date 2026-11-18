// DEMON INCURSION AI: Tools > Demon Incursion > AI > Set Up Selected Characters As AI.
// Adds what the behavior trees and state machines need to a GC2 Character.
using DemonIncursion.BehaviorTrees;
using GameCreator.Runtime.Characters;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.AI.EditorTools
{
    public static class AISetupMenu
    {
        private const string MenuRoot = "Tools/Demon Incursion/AI/";

        [MenuItem(MenuRoot + "Set Up Selected Characters As AI", false, 40)]
        private static void SetUpSelected()
        {
            int count = 0;
            foreach (GameObject go in Selection.gameObjects)
            {
                Character character = go.GetComponentInParent<Character>();
                if (character == null)
                {
                    Debug.LogWarning($"[AI Setup] '{go.name}' has no GC2 Character, skipped.", go);
                    continue;
                }

                GameObject root = character.gameObject;
                Add<AINavigator>(root);
                Add<AIPerception>(root);
                Add<AIWeapons>(root);
                if (root.GetComponentInParent<GameCreator.Runtime.Stats.Traits>() != null)
                    Add<AIHealth>(root);
                Add<BehaviorTreeRunner>(root);

                string driver = character.Driver != null ? character.Driver.GetType().Name : "";
                if (driver.IndexOf("Navmesh", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    driver.IndexOf("NavMesh", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    Debug.Log($"[AI Setup] '{root.name}': its GC2 Driver is '{(driver.Length > 0 ? driver : "unknown")}'. " +
                              "For path finding around walls, set Character > Kernel > Driver to the Navmesh Agent driver " +
                              "and bake a NavMesh.", root);
                }

                EditorUtility.SetDirty(root);
                count++;
            }

            Debug.Log($"[AI Setup] Set up {count} character(s): AI Navigator, AI Perception, AI Weapons, AI Health " +
                      "(if it has Traits) and a Behavior Tree Runner. Assign a tree on the runner.");
        }

        [MenuItem(MenuRoot + "Set Up Selected Characters As AI", true)]
        private static bool SetUpSelectedValidate() => Selection.gameObjects.Length > 0;

        private static void Add<T>(GameObject go) where T : Component
        {
            if (go.GetComponent<T>() == null)
                Undo.AddComponent<T>(go);
        }
    }
}
