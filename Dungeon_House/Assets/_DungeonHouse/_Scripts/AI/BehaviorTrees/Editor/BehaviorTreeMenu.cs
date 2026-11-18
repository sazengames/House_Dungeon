// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>Tools > Demon Incursion > AI > AI menu items for behavior trees.</summary>
    public static class BehaviorTreeMenu
    {
        private const string MenuRoot = "Tools/Demon Incursion/AI/Behavior Trees/";
        private const string RootFolder = "Assets/_DungeonHouse/AI";
        private const string ExamplesFolder = "Assets/_DungeonHouse/AI/Trees";
        private const string ResourcesFolder = RootFolder + "/Resources";

        [MenuItem(MenuRoot + "Create Example Behavior Tree", false, 60)]
        private static void CreateExampleTree()
        {
            EnsureFolder(ExamplesFolder);
            string path = AssetDatabase.GenerateUniqueAssetPath(ExamplesFolder + "/Example_ReactToDamage.asset");

            var asset = ScriptableObject.CreateInstance<BehaviorTreeAsset>();
            asset.Description = "Example: idles (logging every couple of seconds) and, the moment the AI is shot, interrupts the idle to react. " +
                                "Shows a Selector with a Lower Priority conditional abort, an event, and variables.";

            asset.AddVariable<SharedFloat>("LastDamage");
            asset.AddVariable<SharedFloat>("IdleTime").Value = 2f;

            var root = new Selector { CustomName = "Root" };

            // Higher priority branch: reacts to damage, and aborts the idle branch when the event arrives
            var react = new Sequence { CustomName = "React To Damage", AbortType = AbortType.LowerPriority };
            react.Children.Add(new HasReceivedEvent
            {
                eventName = "Damaged",
                storeNumber = new SharedFloat { Name = "LastDamage", IsShared = true }
            });
            react.Children.Add(new Log { message = "Ouch! I've been hit." });
            react.Children.Add(new Wait { duration = 1f });

            // Lower priority branch: idle
            var idle = new Sequence { CustomName = "Idle" };
            idle.Children.Add(new Log { message = "Idling..." });
            idle.Children.Add(new Wait { duration = new SharedFloat { Name = "IdleTime", IsShared = true } });

            root.Children.Add(react);
            root.Children.Add(idle);
            asset.Root = root;

            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();

            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            Debug.Log($"[Behavior Tree] Example tree created at {path}. Add a Behavior Tree Runner to an AI (Tools > Demon Incursion > AI > Behavior Trees > Add Behavior Tree Runner To Selected), assign this tree, press Play, and shoot it.", asset);
        }

        [MenuItem(MenuRoot + "Add Behavior Tree Runner To Selected", false, 61)]
        private static void AddRunnerToSelected()
        {
            int count = 0;
            foreach (GameObject go in Selection.gameObjects)
            {
                if (go.GetComponent<BehaviorTreeRunner>() != null)
                    continue;

                Undo.AddComponent<BehaviorTreeRunner>(go);
                count++;
            }

            if (count == 0)
                EditorUtility.DisplayDialog("Behavior Tree", "Select one or more GameObjects without a Behavior Tree Runner.", "OK");
        }

        [MenuItem(MenuRoot + "Add Behavior Tree Runner To Selected", true)]
        private static bool AddRunnerToSelectedValidate() => Selection.gameObjects.Length > 0;

        [MenuItem(MenuRoot + "Create Global Variables", false, 62)]
        private static void CreateGlobals()
        {
            var existing = Resources.Load<BehaviorGlobalVariables>(BehaviorGlobalVariables.ResourceName);
            if (existing != null)
            {
                Selection.activeObject = existing;
                EditorGUIUtility.PingObject(existing);
                return;
            }

            EnsureFolder(ResourcesFolder);
            var asset = ScriptableObject.CreateInstance<BehaviorGlobalVariables>();
            AssetDatabase.CreateAsset(asset, $"{ResourcesFolder}/{BehaviorGlobalVariables.ResourceName}.asset");
            AssetDatabase.SaveAssets();
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}
