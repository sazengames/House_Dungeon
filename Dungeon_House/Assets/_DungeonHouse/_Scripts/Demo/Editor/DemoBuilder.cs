// DEMON INCURSION DEMO: Tools > Demon Incursion > Demo > Build Playable Demo.
// Makes the demo scenes in Assets/_DungeonHouse/_Scenes/Demo (main menu, hub, two raids) from
// the Demon_Incursion_1 scene (player, cameras, HUDs, enemies) plus primitives and Synty props,
// bakes their NavMeshes and puts them in the Build Profile scene list. Safe to run again: the
// demo scenes are rebuilt from scratch, nothing else is changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DemonIncursion.Inventory;
using DemonIncursion.Raid;
using DemonIncursion.UI.Themes;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Inventory;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace DemonIncursion.Demo.EditorTools
{
    public static class DemoBuilder
    {
        private const string MENU = "Tools/Demon Incursion/Demo/";

        private const string TEMPLATE = "Assets/_DungeonHouse/_Scenes/Demon_Incursion_1.unity";
        private const string SCENES = "Assets/_DungeonHouse/_Scenes/Demo";
        private const string DATA = "Assets/_DungeonHouse/Demo";
        private const string UI = "Assets/Thirdparty/UI/Demo";
        private const string INPUT = "Assets/InputSystem_Actions_ZZ.inputactions";
        private const string PANEL_SETTINGS = "Assets/Thirdparty/UI/Shared/GamePanelSettings.asset";
        private const string PROPS = "Assets/Thirdparty/3DModels/Synty";
        private const string MUSIC = "Assets/Thirdparty/Music";
        private const string METAL_BOX = "Metal Box";
        private const string METAL_BOX_PLAIN = "Metal Box no reveal";
        private const string STASH_BOX = "Stash Box";

        // GC2 characters fall through the floor if placed at ground level
        private const float PLAYER_Y = 1f;
        private const float NPC_Y = 1f;
        private const float ENEMY_Y = 2.5f;

        private const string SHOOTER_ENEMY = "Example Shooter AI";
        private const string SWORD_ENEMY = "Example Combat AI (Sword)";

        public const string MAIN_MENU = "Demo_MainMenu";
        public const string HUB = "Demo_Hub";
        public const string OUTSKIRTS = "Demo_Raid_Outskirts";
        public const string BUNKER = "Demo_Raid_Bunker";

        private static readonly string[] TEMPLATE_JUNK =
        {
            "Test_unified_&_signals", "Canvas_Ammo_ZZ", "Pick_Weapon", METAL_BOX, METAL_BOX_PLAIN,
            "Target_Indicator", "New_protoman_43_beforequick_rig 1"
        };

        private static int _groundLayer;
        private static int _wallLayer;
        private static readonly List<string> REPORT = new List<string>();

        // ---------- Menu ----------

        [MenuItem(MENU + "Build Playable Demo", false, 1)]
        private static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Build Playable Demo", "Stop Play Mode first.", "OK");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TEMPLATE) == null)
            {
                EditorUtility.DisplayDialog("Build Playable Demo", $"Template scene not found:\n{TEMPLATE}", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog("Build Playable Demo",
                    $"This (re)creates 4 scenes in {SCENES}:\n\n" +
                    $"  {MAIN_MENU}\n  {HUB}\n  {OUTSKIRTS}\n  {BUNKER}\n\n" +
                    $"They copy the player, cameras, HUDs and enemies from Demon_Incursion_1 (which is not changed) " +
                    "and are put first in the Build Profile scene list.", "Build", "Cancel"))
                return;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            REPORT.Clear();
            try
            {
                EnsureFolder(SCENES);
                EnsureFolder(DATA + "/Materials");
                EnsureFolder(DATA + "/NavMesh");

                if (Input() == null) Warn($"{INPUT} not found: menus, pause and key binding need it.");
                else if (Input().FindActionMap("Menu") == null) Warn($"{INPUT} has no 'Menu' map (Pause/Back). Update the input asset.");

                EditorUtility.DisplayProgressBar("Build Playable Demo", "Main menu", 0.1f);
                BuildMainMenu();
                EditorUtility.DisplayProgressBar("Build Playable Demo", "Hub", 0.35f);
                BuildHub();
                EditorUtility.DisplayProgressBar("Build Playable Demo", "Raid: Outskirts", 0.6f);
                BuildOutskirts();
                EditorUtility.DisplayProgressBar("Build Playable Demo", "Raid: Bunker", 0.85f);
                BuildBunker();

                SetBuildScenes();
                EditorSceneManager.OpenScene($"{SCENES}/{MAIN_MENU}.unity", OpenSceneMode.Single);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Warn("Stopped by an error (see the exception above).");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
            }

            string report = REPORT.Count == 0 ? "no warnings" : string.Join("\n  - ", REPORT.Prepend(""));
            Debug.Log($"[Demo] Playable demo built. Open {MAIN_MENU} and press Play.\nWarnings: {report}");
        }

        [MenuItem(MENU + "Open Main Menu Scene", false, 20)]
        private static void OpenMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene($"{SCENES}/{MAIN_MENU}.unity", OpenSceneMode.Single);
        }

        [MenuItem(MENU + "Reset Saved Options", false, 40)]
        private static void ResetOptions()
        {
            PlayerPrefs.DeleteKey("DemonIncursion.Demo.Settings");
            PlayerPrefs.Save();
            Debug.Log("[Demo] Saved options and key bindings cleared.");
        }

        // ---------- Main menu ----------

        private static void BuildMainMenu()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            Camera camera = Object.FindAnyObjectByType<Camera>();
            if (camera != null)
            {
                camera.transform.SetPositionAndRotation(new Vector3(-1.5f, 2.2f, -7.5f), Quaternion.Euler(10f, 12f, 0f));
                camera.backgroundColor = new Color(0.04f, 0.035f, 0.04f);
                camera.clearFlags = CameraClearFlags.SolidColor;
            }


            Transform set = new GameObject("Backdrop").transform;
            Box(set, "Ground", new Vector3(0, -0.5f, 6), new Vector3(60, 1, 60), Mat("Ground"), false);
            Prop(set, "SM_Prop_Car_Wrecked", new Vector3(2.8f, 0, 3.5f), 205f);
            Prop(set, "SM_Prop_Barricade", new Vector3(-1.5f, 0, 5f), 15f);
            Prop(set, "SM_Prop_Barrel", new Vector3(0.6f, 0, 2.4f), 0f);
            Prop(set, "SM_Prop_Barrel", new Vector3(1.3f, 0, 2.9f), 70f, 1);
            Prop(set, "SM_Prop_Crate", new Vector3(-3.2f, 0, 3f), 30f);
            Prop(set, "SM_Prop_JunkPile", new Vector3(-5f, 0, 7f), 0f);
            Prop(set, "SM_Prop_Container", new Vector3(5f, 0, 11f), 80f);
            GameObject fire = Prop(set, "SM_Prop_FirePit", new Vector3(0.2f, 0, 4.2f), 0f);
            PointLight(set, "Fire Light", new Vector3(0.2f, 0.8f, 4.2f), new Color(1f, 0.5f, 0.2f), 3.5f, 9f);
            if (fire == null) Box(set, "Fire Pit", new Vector3(0.2f, 0.15f, 4.2f), new Vector3(0.8f, 0.3f, 0.8f), Mat("Concrete"), false);

            AddEventSystem();
            AddDemoGame();
            AddLighting(set, Dusk(), true);
            AddMusic("Main Menu", "music_cinematic_darkness_falls", "music_epic_fallen_empire");

            GameObject menu = new GameObject("Main Menu (UI Toolkit)");
            AddPanel(menu, $"{UI}/MainMenu.uxml", 20);
            menu.AddComponent<MainMenuUI>();

            Save(scene, MAIN_MENU);
        }

        // ---------- Hub ----------

        private static void BuildHub()
        {
            Scene scene = OpenTemplateCopy(HUB, out Transform level);

            // Compound 30 x 30
            Floor(level, new Vector3(0, 0, 0), new Vector2(30, 30));
            Walls(level, Vector3.zero, new Vector2(30, 30), 3f);
            Box(level, "Shelter Wall", new Vector3(-8, 1.5f, 9), new Vector3(10, 3, 0.4f), Mat("Wall"), true);
            Box(level, "Shelter Roof Post", new Vector3(-12.5f, 1.5f, 5), new Vector3(0.4f, 3, 0.4f), Mat("Concrete"), true);

            Prop(level, "SM_Prop_Container", new Vector3(10, 0, 10), 90f);
            Prop(level, "SM_Prop_Container", new Vector3(10, 0, -9), 0f, 1);
            Prop(level, "SM_Prop_Car_Wrecked", new Vector3(-10, 0, -9), 120f);
            Prop(level, "SM_Prop_Barricade", new Vector3(5, 0, 12.5f), 0f);
            Prop(level, "SM_Prop_Barricade", new Vector3(8, 0, 12.5f), 0f, 1);
            Prop(level, "SM_Prop_Crate", new Vector3(-11, 0, 7), 10f);
            Prop(level, "SM_Prop_Crate", new Vector3(-11.5f, 0, 5.5f), 40f, 1);
            Prop(level, "SM_Prop_Barrel", new Vector3(-6, 0, 7.5f), 0f);
            Prop(level, "SM_Prop_Generator", new Vector3(-12, 0, -2), 90f);
            Prop(level, "SM_Prop_Floodlights", new Vector3(-12, 0, 1), 90f);
            Prop(level, "SM_Prop_Dumpster", new Vector3(12, 0, 0), 270f);
            Prop(level, "SM_Prop_FirePit", new Vector3(0, 0, 2), 0f);
            PointLight(level, "Fire Light", new Vector3(0, 0.9f, 2), new Color(1f, 0.55f, 0.25f), 4f, 11f);
            PointLight(level, "Shelter Light", new Vector3(-8, 2.6f, 6.5f), new Color(1f, 0.85f, 0.6f), 3.5f, 10f);

            // Stash
            GameObject stash = Instance(STASH_BOX, METAL_BOX_PLAIN, new Vector3(-8, 0, 7.6f), 180f);
            if (stash != null)
            {
                stash.name = "Stash";
                Bag bag = stash.GetComponentInChildren<Bag>(true);
                if (bag != null) Persist(bag.gameObject, "stash", false);
                else Warn("The stash box has no Bag.");
                LootContainer container = stash.GetComponentInChildren<LootContainer>(true);
                if (container == null) Warn("The stash box has no Loot Container: its window shows the object's name.");
            }

            // NPCs, made from a template enemy with its AI removed
            Character source = TemplateEnemies().FirstOrDefault();
            // GC2 characters from the template (the Example AI prefabs are Emerald AI and need a NavMesh agent setup)
            if (source == null) Warn("No GC2 enemy in the template to make the hub NPCs from: NPCs are capsules.");
            Npc(null, source, "Quartermaster", DemoNpc.Roles.Talk, new Vector3(-5.5f, 0, 6.5f), 200f, new[]
            {
                "Back in one piece. Good.",
                "The metal box behind me is your stash. Whatever you leave in it stays safe between raids.",
                "Anything you carry into a raid is gone if you die or don't make it out. Only the secure pouch comes back.",
                "Exits marked green are open. Red ones are closed, for now anyway.",
            });
            Npc(null, source, "Scout", DemoNpc.Roles.Deployer, new Vector3(6.5f, 0, 9.5f), 200f, new[]
            {
                "Two places worth the walk today. Both crawling.",
                "Pick one. Get in, grab what you can, get out.",
            });

            DeleteRoot("Enemies");
            DeleteRoot("Raid Director");
            PlacePlayer(new Vector3(0, 0, -6), 0f);

            AddDemoGame();
            global::DemonIncursion.EditorTools.PlayerHudMenu.Add();
            AddFeelSoundManager();
            AddMusic("Hub", DemoMusic.Players.FeelSoundManager, "music_misty_woods_calling", "music_calm_tree_of_life");
            AddLighting(level, Afternoon(), false);
            Bake(level, HUB);
            Save(scene, HUB);
        }

        // ---------- Raid: Outskirts ----------

        private static void BuildOutskirts()
        {
            Scene scene = OpenTemplateCopy(OUTSKIRTS, out Transform level);

            Floor(level, Vector3.zero, new Vector2(60, 60));
            Walls(level, Vector3.zero, new Vector2(60, 60), 3.5f);
            Box(level, "Road", new Vector3(0, 0.01f, 0), new Vector3(8, 0.02f, 58), Mat("Asphalt"), false);
            Box(level, "Building A", new Vector3(-17, 2.5f, 12), new Vector3(14, 5, 10), Mat("Wall"), true);
            Box(level, "Building B", new Vector3(17, 2.5f, 6), new Vector3(12, 5, 14), Mat("Wall"), true);
            Box(level, "Building C", new Vector3(-16, 2, -10), new Vector3(10, 4, 8), Mat("Wall"), true);
            Box(level, "Low Wall 1", new Vector3(8, 0.6f, -8), new Vector3(6, 1.2f, 0.4f), Mat("Concrete"), true);
            Box(level, "Low Wall 2", new Vector3(-7, 0.6f, 20), new Vector3(0.4f, 1.2f, 6), Mat("Concrete"), true);

            Prop(level, "SM_Prop_Car_Wrecked", new Vector3(2, 0, 8), 15f);
            Prop(level, "SM_Prop_Car_Wrecked", new Vector3(-2.5f, 0, -12), 190f, 1);
            Prop(level, "SM_Prop_Car_Wrecked", new Vector3(-22, 0, -22), 90f, 2);
            Prop(level, "SM_Prop_Car_Wrecked", new Vector3(-26, 0, -18), 80f, 0);
            Prop(level, "SM_Prop_Barricade", new Vector3(0, 0, 22), 0f);
            Prop(level, "SM_Prop_Barricade", new Vector3(-3, 0, 22), 0f, 1);
            Prop(level, "SM_Prop_Dumpster", new Vector3(9, 0, 16), 0f);
            Prop(level, "SM_Prop_Dumpster", new Vector3(-9, 0, -3), 90f, 1);
            Prop(level, "SM_Prop_JunkPile", new Vector3(12, 0, -16), 0f);
            Prop(level, "SM_Prop_JunkPile", new Vector3(-12, 0, 2), 140f, 1);
            Prop(level, "SM_Prop_Barrel", new Vector3(6, 0, -7), 0f);
            Prop(level, "SM_Prop_Barrel", new Vector3(6.8f, 0, -6.4f), 50f, 1);
            Prop(level, "SM_Prop_Crate", new Vector3(20, 0, -12), 20f);
            Prop(level, "SM_Prop_Container", new Vector3(22, 0, 22), 0f);

            SetUpDirector(15f);
            Enemies(new[] { new Vector3(-4, 0, 14), new Vector3(15, 0, -6) });
            Loot(new[] { (new Vector3(-10, 0, 12), 90f), (new Vector3(20, 0, 18), 180f) });
            Exit(level, "Road Exit", new Vector3(0, 0, 26), ExtractionPoint.Rule.Always, 0f, 999f, 1f);
            Exit(level, "Car Park", new Vector3(-24, 0, -24), ExtractionPoint.Rule.Chance, 0f, 999f, 0.5f);
            PlacePlayer(new Vector3(22, 0, -24), -45f);

            AddDemoGame();
            global::DemonIncursion.EditorTools.PlayerHudMenu.Add();
            AddMusic("Raid", "music_modern_war", "music_journey_to_the_battlefield");
            AddLighting(level, Overcast(), false);
            Bake(level, OUTSKIRTS);
            Save(scene, OUTSKIRTS);
        }

        // ---------- Raid: Bunker ----------

        private static void BuildBunker()
        {
            Scene scene = OpenTemplateCopy(BUNKER, out Transform level);


            Floor(level, Vector3.zero, new Vector2(40, 50));
            Walls(level, Vector3.zero, new Vector2(40, 50), 3.5f);

            // Rooms and corridors
            Material wall = Mat("Bunker");
            Box(level, "Wall W1", new Vector3(-8, 1.75f, -10), new Vector3(0.6f, 3.5f, 20), wall, true);
            Box(level, "Wall W2", new Vector3(-8, 1.75f, 15), new Vector3(0.6f, 3.5f, 14), wall, true);
            Box(level, "Wall E1", new Vector3(8, 1.75f, -14), new Vector3(0.6f, 3.5f, 14), wall, true);
            Box(level, "Wall E2", new Vector3(8, 1.75f, 10), new Vector3(0.6f, 3.5f, 22), wall, true);
            Box(level, "Wall Mid", new Vector3(0, 1.75f, 3), new Vector3(10, 3.5f, 0.6f), wall, true);
            Box(level, "Wall SW", new Vector3(-14, 1.75f, 2), new Vector3(12, 3.5f, 0.6f), wall, true);
            Box(level, "Wall NE", new Vector3(14, 1.75f, -4), new Vector3(12, 3.5f, 0.6f), wall, true);
            Box(level, "Pillar 1", new Vector3(-3, 1.75f, -12), new Vector3(1, 3.5f, 1), Mat("Concrete"), true);
            Box(level, "Pillar 2", new Vector3(3, 1.75f, -12), new Vector3(1, 3.5f, 1), Mat("Concrete"), true);
            Box(level, "Pillar 3", new Vector3(-3, 1.75f, 14), new Vector3(1, 3.5f, 1), Mat("Concrete"), true);
            Box(level, "Pillar 4", new Vector3(3, 1.75f, 14), new Vector3(1, 3.5f, 1), Mat("Concrete"), true);

            Prop(level, "SM_Prop_Crate", new Vector3(-14, 0, -18), 0f);
            Prop(level, "SM_Prop_Crate", new Vector3(-15, 0, -16.5f), 30f, 1);
            Prop(level, "SM_Prop_Barrel", new Vector3(14, 0, -18), 0f);
            Prop(level, "SM_Prop_Barrel", new Vector3(15, 0, -19), 0f, 1);
            Prop(level, "SM_Prop_Generator", new Vector3(14, 0, 8), 180f);
            Prop(level, "SM_Prop_Generator", new Vector3(-14, 0, 20), 0f, 1);
            Prop(level, "SM_Prop_JunkPile", new Vector3(-13, 0, 8), 0f);
            Prop(level, "SM_Prop_Container", new Vector3(14, 0, 20), 90f);
            Prop(level, "SM_Prop_Floodlights", new Vector3(0, 0, -20), 0f);

            Color cold = new Color(0.7f, 0.85f, 1f);
            Color warm = new Color(1f, 0.6f, 0.3f);
            PointLight(level, "Lamp Entry", new Vector3(0, 3, -18), cold, 5f, 14f);
            PointLight(level, "Lamp Hall", new Vector3(0, 3, -4), cold, 4f, 13f);
            PointLight(level, "Lamp Hall 2", new Vector3(0, 3, 12), cold, 4f, 13f);
            PointLight(level, "Lamp West", new Vector3(-14, 3, -8), warm, 4.5f, 13f);
            PointLight(level, "Lamp East", new Vector3(14, 3, 2), warm, 4.5f, 13f);
            PointLight(level, "Lamp North", new Vector3(-14, 3, 14), cold, 4f, 13f);
            PointLight(level, "Lamp NE", new Vector3(14, 3, 16), warm, 4f, 13f);

            SetUpDirector(12f);
            Enemies(new[] { new Vector3(-14, 0, -8), new Vector3(0, 0, 8), new Vector3(14, 0, 14) });
            Loot(new[] { (new Vector3(-16, 0, -12), 90f), (new Vector3(16, 0, 4), 270f), (new Vector3(-2, 0, 20), 180f) });
            Exit(level, "Hatch", new Vector3(-15, 0, 12), ExtractionPoint.Rule.TimeWindow, 2f, 12f, 1f);
            Exit(level, "Main Gate", new Vector3(15, 0, 21), ExtractionPoint.Rule.Always, 0f, 999f, 1f);
            PlacePlayer(new Vector3(0, 0, -22), 0f);

            AddDemoGame();
            global::DemonIncursion.EditorTools.PlayerHudMenu.Add();
            AddMusic("Raid", "music_cinematic_darkness_falls", "music_journey_to_the_battlefield");
            AddLighting(level, Industrial(), false);
            Bake(level, BUNKER);
            Save(scene, BUNKER);
        }

        // ---------- Template copy ----------

        private static Scene OpenTemplateCopy(string name, out Transform level)
        {
            string path = $"{SCENES}/{name}.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null) AssetDatabase.DeleteAsset(path);
            if (!AssetDatabase.CopyAsset(TEMPLATE, path)) throw new Exception($"Couldn't copy {TEMPLATE} to {path}");

            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

            foreach (string junk in TEMPLATE_JUNK) DeleteRoot(junk);
            Transform emerald = FindPath("Enemies/Emerald");
            if (emerald != null) Object.DestroyImmediate(emerald.gameObject);

            // Keep the light, replace the world (remember its layers for ours)
            Transform geometry = Root("Geometry")?.transform;
            if (geometry == null) geometry = new GameObject("Geometry").transform;
            Transform world = geometry.Find("World");
            _groundLayer = LayerOf(world != null ? world.Find("Floor") : null, 0);
            _wallLayer = LayerOf(world != null ? world.Find("Walls") : null, _groundLayer);
            if (world != null) Object.DestroyImmediate(world.gameObject);

            level = new GameObject("Level").transform;
            level.SetParent(geometry, false);
            level.gameObject.layer = _groundLayer;
            return scene;
        }

        private static int LayerOf(Transform root, int fallback)
        {
            if (root == null) return fallback;
            Collider collider = root.GetComponentInChildren<Collider>(true);
            return collider != null ? collider.gameObject.layer : root.gameObject.layer;
        }

        private static IEnumerable<Character> TemplateEnemies()
        {
            GameObject enemies = Root("Enemies");
            if (enemies == null) return Enumerable.Empty<Character>();
            return enemies.GetComponentsInChildren<Character>(true).Where(c => c != null && !c.IsPlayer);
        }

        private static void Enemies(Vector3[] positions)
        {
            GameObject shooter = FindAsset<GameObject>(SHOOTER_ENEMY, "t:Prefab", "Assets");
            GameObject sword = FindAsset<GameObject>(SWORD_ENEMY, "t:Prefab", "Assets");
            if (shooter != null || sword != null)
            {
                DeleteRoot("Enemies");
                Transform parent = new GameObject("Enemies").transform;
                for (int i = 0; i < positions.Length; i++)
                {
                    GameObject prefab = (i % 2 == 0 ? shooter : sword) ?? shooter ?? sword;
                    GameObject enemy = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    enemy.name = $"{prefab.name} {i + 1}";
                    enemy.transform.SetPositionAndRotation(Grounded(positions[i], ENEMY_Y),
                        Quaternion.Euler(0, UnityEngine.Random.Range(0, 360f), 0));
                }

                if (shooter == null) Warn($"Prefab '{SHOOTER_ENEMY}' not found: used '{SWORD_ENEMY}' only.");
                if (sword == null) Warn($"Prefab '{SWORD_ENEMY}' not found: used '{SHOOTER_ENEMY}' only.");
                return;
            }

            Warn($"Prefabs '{SHOOTER_ENEMY}' / '{SWORD_ENEMY}' not found: used the template's enemies.");
            List<Character> list = TemplateEnemies().ToList();
            if (list.Count == 0)
            {
                Warn("The template has no GC2 enemies under Enemies: raids have no enemies.");
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (i >= positions.Length)
                {
                    Object.DestroyImmediate(list[i].gameObject);
                    continue;
                }

                list[i].gameObject.SetActive(true);
                list[i].transform.SetPositionAndRotation(Grounded(positions[i], ENEMY_Y), Quaternion.Euler(0, UnityEngine.Random.Range(0, 360f), 0));
            }

            if (list.Count < positions.Length) Warn($"Only {list.Count} enemies in the template, wanted {positions.Length}.");
        }

        private static void SetUpDirector(float minutes)
        {
            RaidDirector director = Object.FindAnyObjectByType<RaidDirector>(FindObjectsInactive.Include);
            if (director == null) director = new GameObject("Raid Director").AddComponent<RaidDirector>();
            Set(director, "m_HubScene", HUB);
            Set(director, "m_RaidMinutes", minutes);
            Set(director, "m_TimeLimit", false);
        }

        private static void Loot((Vector3 position, float yaw)[] spots)
        {
            Transform parent = new GameObject("Loot").transform;
            for (int i = 0; i < spots.Length; i++)
            {
                string first = i % 2 == 0 ? METAL_BOX : METAL_BOX_PLAIN;
                string second = i % 2 == 0 ? METAL_BOX_PLAIN : METAL_BOX;
                GameObject box = Instance(first, second, spots[i].position, spots[i].yaw);
                if (box != null) box.transform.SetParent(parent, true);
            }
        }

        private static void Exit(Transform level, string name, Vector3 position, ExtractionPoint.Rule rule, float from, float until, float chance)
        {
            GameObject exit = new GameObject($"Exit - {name}");
            exit.transform.position = position;
            ExtractionPoint point = exit.AddComponent<ExtractionPoint>();
            SerializedObject so = new SerializedObject(point);
            so.FindProperty("m_PointName").stringValue = name;
            so.FindProperty("m_Radius").floatValue = 3f;
            so.FindProperty("m_ExtractTime").floatValue = 5f;
            so.FindProperty("m_Rule").enumValueIndex = (int)rule;
            so.FindProperty("m_OpenFromMinute").floatValue = from;
            so.FindProperty("m_OpenUntilMinute").floatValue = until;
            so.FindProperty("m_Chance").floatValue = chance;
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Beacon";
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            ring.transform.SetParent(exit.transform, false);
            ring.transform.localPosition = new Vector3(0, 0.05f, 0);
            ring.transform.localScale = new Vector3(6f, 0.05f, 6f);
            Renderer renderer = ring.GetComponent<Renderer>();
            renderer.sharedMaterial = Mat("Beacon");
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "Beacon Pillar";
            Object.DestroyImmediate(pillar.GetComponent<Collider>());
            pillar.transform.SetParent(exit.transform, false);
            pillar.transform.localPosition = new Vector3(0, 2.5f, 0);
            pillar.transform.localScale = new Vector3(0.25f, 2.5f, 0.25f);
            Renderer pillarRenderer = pillar.GetComponent<Renderer>();
            pillarRenderer.sharedMaterial = Mat("Beacon");
            pillarRenderer.shadowCastingMode = ShadowCastingMode.Off;

            Light light = PointLight(exit.transform, "Beacon Light", position + Vector3.up * 1.5f, Color.green, 2.5f, 7f);

            ExtractionBeacon beacon = exit.AddComponent<ExtractionBeacon>();
            SerializedObject sb = new SerializedObject(beacon);
            sb.FindProperty("m_Point").objectReferenceValue = point;
            SerializedProperty renderers = sb.FindProperty("m_Renderers");
            renderers.arraySize = 2;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            renderers.GetArrayElementAtIndex(1).objectReferenceValue = pillarRenderer;
            sb.FindProperty("m_Light").objectReferenceValue = light;
            sb.ApplyModifiedPropertiesWithoutUndo();

            Transform exits = Root("Exits")?.transform ?? new GameObject("Exits").transform;
            exit.transform.SetParent(exits, true);
        }

        private static void PlacePlayer(Vector3 position, float yaw)
        {
            Character player = Object.FindObjectsByType<Character>(FindObjectsInactive.Include)
                .FirstOrDefault(c => c.IsPlayer);
            GameObject root = player != null ? player.gameObject : Root("Player");
            if (root == null)
            {
                Warn("No player in the template scene.");
                return;
            }

            root.transform.SetPositionAndRotation(Grounded(position, PLAYER_Y), Quaternion.Euler(0, yaw, 0));

            // Wins over a remembered position when coming back from a raid
            GameObject spawn = new GameObject("Player Spawn");
            spawn.transform.SetPositionAndRotation(Grounded(position, PLAYER_Y), Quaternion.Euler(0, yaw, 0));
            spawn.AddComponent<DemoSpawnPoint>();

            Bag bag = root.GetComponent<Bag>();
            if (bag != null) Persist(bag.gameObject, "player", true);
            else Warn("The player has no Bag: its inventory won't carry between scenes.");

            Transform pouch = root.transform.Find("SecureBag");
            if (pouch != null && pouch.GetComponent<Bag>() != null) Persist(pouch.gameObject, "pouch", false);
        }

        // ---------- NPCs ----------

        private static void Npc(GameObject prefab, Character source, string name, DemoNpc.Roles role, Vector3 position, float yaw, string[] lines)
        {
            GameObject npc;
            if (prefab != null || source != null)
            {
                // Unpacked copy, so removing its AI doesn't touch the prefab
                npc = prefab != null ? (GameObject)PrefabUtility.InstantiatePrefab(prefab) : Object.Instantiate(source.gameObject);
                if (PrefabUtility.IsPartOfPrefabInstance(npc))
                    PrefabUtility.UnpackPrefabInstance(npc, PrefabUnpackMode.Completely, UnityEditor.InteractionMode.AutomatedAction);
                StripBehaviour(npc);
                position = Grounded(position, NPC_Y);
            }
            else
            {
                npc = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                npc.GetComponent<Renderer>().sharedMaterial = Mat("Npc");
                position += Vector3.up;
            }

            npc.name = name;
            npc.SetActive(true);
            npc.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));

            DemoNpc component = npc.AddComponent<DemoNpc>();
            SerializedObject so = new SerializedObject(component);
            so.FindProperty("m_DisplayName").stringValue = name;
            so.FindProperty("m_Role").enumValueIndex = (int)role;
            SerializedProperty array = so.FindProperty("m_Lines");
            array.arraySize = lines.Length;
            for (int i = 0; i < lines.Length; i++) array.GetArrayElementAtIndex(i).stringValue = lines[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            Transform parent = Root("NPCs")?.transform ?? new GameObject("NPCs").transform;
            npc.transform.SetParent(parent, true);
        }

        // Removes everything that makes the copy act like an enemy (triggers, actions, AI).
        private static void StripBehaviour(GameObject npc)
        {
            string[] namespaces =
            {
                "GameCreator.Runtime.VisualScripting", "GameCreator.Runtime.Behavior",
                "DemonIncursion.BehaviorTrees", "DemonIncursion.StateMachines", "DemonIncursion.AI",
                "GameCreator.Runtime.Perception"
            };

            for (int pass = 0; pass < 4; pass++)
            {
                bool removed = false;
                foreach (MonoBehaviour behaviour in npc.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour == null) continue;
                    string space = behaviour.GetType().Namespace ?? "";
                    if (!namespaces.Any(n => space.StartsWith(n, StringComparison.Ordinal))) continue;
                    if (!behaviour.GetType().Assembly.GetName().Name.Contains("Editor") && CanRemove(behaviour))
                    {
                        Object.DestroyImmediate(behaviour);
                        removed = true;
                    }
                }

                if (!removed) break;
            }

            foreach (NavMeshAgent agent in npc.GetComponentsInChildren<NavMeshAgent>(true)) agent.enabled = false;
        }

        private static bool CanRemove(Component component)
        {
            foreach (Component other in component.GetComponents<Component>())
            {
                if (other == null || other == component) continue;
                foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if (require.m_Type0 == component.GetType() || require.m_Type1 == component.GetType() || require.m_Type2 == component.GetType())
                        return false;
                }
            }

            return true;
        }

        // ---------- Shared scene objects ----------

        private static void AddDemoGame()
        {
            GameObject game = new GameObject("Demo Game");
            DemoGame component = game.AddComponent<DemoGame>();
            SerializedObject so = new SerializedObject(component);
            so.FindProperty("m_Input").objectReferenceValue = Input();
            so.FindProperty("m_MainMenuScene").stringValue = MAIN_MENU;
            so.FindProperty("m_HubScene").stringValue = HUB;
            SerializedProperty levels = so.FindProperty("m_RaidLevels");
            levels.arraySize = 2;
            SetLevel(levels.GetArrayElementAtIndex(0), OUTSKIRTS, "Outskirts",
                "Open streets, 2 hostiles. Road Exit is always open; the Car Park exit is open half the time.");
            SetLevel(levels.GetArrayElementAtIndex(1), BUNKER, "Bunker",
                "Dark rooms, 3 hostiles. The Hatch opens 2 minutes in; the Main Gate is always open.");
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject overlay = new GameObject("Demo Overlay (UI Toolkit)");
            overlay.transform.SetParent(game.transform, false);
            AddPanel(overlay, $"{UI}/DemoOverlay.uxml", 50);
            overlay.AddComponent<DemoOverlayUI>();

            if (Object.FindAnyObjectByType<UIThemeManager>(FindObjectsInactive.Include) == null)
            {
                GameObject themes = new GameObject("UI Themes");
                UIThemeManager manager = themes.AddComponent<UIThemeManager>();
                SerializedObject sm = new SerializedObject(manager);
                SerializedProperty list = sm.FindProperty("_themes");
                string[] guids = AssetDatabase.FindAssets("t:UITheme");
                list.arraySize = guids.Length;
                for (int i = 0; i < guids.Length; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue =
                        AssetDatabase.LoadAssetAtPath<UITheme>(AssetDatabase.GUIDToAssetPath(guids[i]));
                sm.FindProperty("_rememberChoice").boolValue = false;
                sm.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetLevel(SerializedProperty level, string scene, string title, string description)
        {
            level.FindPropertyRelative("Scene").stringValue = scene;
            level.FindPropertyRelative("Title").stringValue = title;
            level.FindPropertyRelative("Description").stringValue = description;
        }

        private static void AddMusic(string label, params string[] names) =>
            AddMusic(label, DemoMusic.Players.GameCreator, names);

        private static void AddMusic(string label, DemoMusic.Players player, params string[] names)
        {
            AudioClip clip = null;
            foreach (string name in names)
            {
                clip = FindAsset<AudioClip>(name, "t:AudioClip", MUSIC);
                if (clip != null) break;
            }

            if (clip == null)
            {
                string guid = AssetDatabase.FindAssets("music t:AudioClip", new[] { MUSIC }).FirstOrDefault();
                if (guid != null) clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
            }

            if (clip == null) Warn($"No music found in {MUSIC} for the {label} scene.");

            GameObject music = new GameObject($"Music ({label})");
            DemoMusic component = music.AddComponent<DemoMusic>();
            Set(component, "m_Music", clip);
            Set(component, "m_Player", (int)player);
        }

        // Feel's sound manager, used by the hub music. It persists across scenes once the hub loads.
        private static void AddFeelSoundManager()
        {
            if (Object.FindAnyObjectByType<MoreMountains.Tools.MMSoundManager>() != null) return;

            string guid = AssetDatabase.FindAssets("t:MMSoundManagerSettingsSO").FirstOrDefault();
            MoreMountains.Tools.MMSoundManagerSettingsSO settings = guid == null
                ? null
                : AssetDatabase.LoadAssetAtPath<MoreMountains.Tools.MMSoundManagerSettingsSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (settings == null)
            {
                Warn("No Feel MMSoundManagerSettings asset found, so the hub has no Feel sound manager.");
                return;
            }

            GameObject go = new GameObject("MMSoundManager (Feel)");
            MoreMountains.Tools.MMSoundManager manager = go.AddComponent<MoreMountains.Tools.MMSoundManager>();
            Set(manager, "settingsSo", settings);
        }

        private static void AddEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            GameObject events = new GameObject("EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();
        }

        private static void AddPanel(GameObject target, string uxmlPath, int sortingOrder)
        {
            VisualTreeAsset tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            PanelSettings settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PANEL_SETTINGS);
            if (tree == null) Warn($"{uxmlPath} not found.");
            if (settings == null) Warn($"{PANEL_SETTINGS} not found.");

            PanelRenderer panel = target.AddComponent<PanelRenderer>();
            panel.panelSettings = settings;
            panel.visualTreeAsset = tree;
            panel.sortingOrder = sortingOrder;
        }

        // ---------- Level building ----------

        private static void Floor(Transform level, Vector3 center, Vector2 size)
        {
            GameObject floor = Box(level, "Floor", center + new Vector3(0, -0.5f, 0), new Vector3(size.x, 1, size.y), Mat("Ground"), false);
            floor.layer = _groundLayer;
        }

        private static void Walls(Transform level, Vector3 center, Vector2 size, float height)
        {
            Material material = Mat("Wall");
            float x = size.x * 0.5f;
            float z = size.y * 0.5f;
            Box(level, "Wall N", center + new Vector3(0, height * 0.5f, z), new Vector3(size.x + 1, height, 1), material, true);
            Box(level, "Wall S", center + new Vector3(0, height * 0.5f, -z), new Vector3(size.x + 1, height, 1), material, true);
            Box(level, "Wall E", center + new Vector3(x, height * 0.5f, 0), new Vector3(1, height, size.y + 1), material, true);
            Box(level, "Wall W", center + new Vector3(-x, height * 0.5f, 0), new Vector3(1, height, size.y + 1), material, true);
        }

        private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material, bool wall)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.position = position;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            box.layer = wall ? _wallLayer : _groundLayer;
            box.isStatic = true;
            return box;
        }

        private static Light PointLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        /// <summary>A Synty prop by name prefix (variant = which match, wrapping). Gets a box collider if it has none.</summary>
        private static GameObject Prop(Transform parent, string prefix, Vector3 position, float yaw, int variant = 0)
        {
            List<string> paths = AssetDatabase.FindAssets($"{prefix} t:Prefab", new[] { PROPS })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileNameWithoutExtension(p).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            if (paths.Count == 0)
            {
                Warn($"No Synty prop named {prefix}*: used a crate-sized box.");
                return Box(parent, prefix, position + Vector3.up * 0.5f, Vector3.one, Mat("Concrete"), true);
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(paths[variant % paths.Count]);
            GameObject prop = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            prop.transform.SetPositionAndRotation(position, Quaternion.identity);

            if (prop.GetComponentInChildren<Collider>(true) == null)
            {
                Renderer[] renderers = prop.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    Bounds bounds = renderers[0].bounds;
                    foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
                    BoxCollider collider = prop.AddComponent<BoxCollider>();
                    Vector3 scale = prop.transform.lossyScale;
                    collider.center = prop.transform.InverseTransformPoint(bounds.center);
                    collider.size = new Vector3(bounds.size.x / Mathf.Max(0.0001f, scale.x),
                        bounds.size.y / Mathf.Max(0.0001f, scale.y), bounds.size.z / Mathf.Max(0.0001f, scale.z));
                }
            }

            prop.transform.rotation = Quaternion.Euler(0, yaw, 0);
            foreach (Transform child in prop.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = _wallLayer;
            return prop;
        }

        private static GameObject Instance(string name, string fallback, Vector3 position, float yaw)
        {
            GameObject prefab = FindAsset<GameObject>(name, "t:Prefab", "Assets") ?? FindAsset<GameObject>(fallback, "t:Prefab", "Assets");
            if (prefab == null)
            {
                Warn($"Prefab '{name}' not found.");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            return instance;
        }

        private static void Bake(Transform level, string name)
        {
            NavMeshSurface surface = level.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();

            if (surface.navMeshData == null)
            {
                Warn($"{name}: NavMesh bake failed.");
                return;
            }

            string path = $"{DATA}/NavMesh/{name}_NavMesh.asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            surface.navMeshData.name = $"{name}_NavMesh";
            AssetDatabase.CreateAsset(surface.navMeshData, path);
            EditorUtility.SetDirty(surface);
        }

        // ---------- Lighting and GI ----------

        private static Vector3 Grounded(Vector3 position, float height) => new Vector3(position.x, height, position.z);

        private static LightingPreset Preset(string name, Color sun, float intensity, Vector3 rotation, float shadow,
            Color sky, Color equator, Color ground, float ambient, bool fog, Color fogColor, float fogDensity,
            float lamps, float exposure) => new LightingPreset
        {
            Name = name, SunColor = sun, SunIntensity = intensity, SunRotation = rotation, ShadowStrength = shadow,
            Sky = sky, Equator = equator, Ground = ground, AmbientIntensity = ambient,
            Fog = fog, FogColor = fogColor, FogDensity = fogDensity, LampMultiplier = lamps, Exposure = exposure
        };

        private static LightingPreset Dusk() => Preset("Scene Default (Dusk)",
            new Color(1f, 0.62f, 0.4f), 1.1f, new Vector3(18, -50, 0), 0.8f,
            new Color(0.35f, 0.38f, 0.55f), new Color(0.4f, 0.3f, 0.28f), new Color(0.15f, 0.12f, 0.1f), 1f,
            true, new Color(0.18f, 0.16f, 0.2f), 0.03f, 1f, 0.3f);

        private static LightingPreset Afternoon() => Preset("Scene Default (Afternoon)",
            new Color(1f, 0.93f, 0.8f), 1.5f, new Vector3(48, -35, 0), 0.75f,
            new Color(0.6f, 0.66f, 0.75f), new Color(0.5f, 0.47f, 0.42f), new Color(0.28f, 0.24f, 0.2f), 1.1f,
            false, Color.gray, 0f, 1f, 0.2f);

        private static LightingPreset Overcast() => Preset("Overcast",
            new Color(0.85f, 0.9f, 1f), 0.9f, new Vector3(65, -20, 0), 0.45f,
            new Color(0.7f, 0.72f, 0.76f), new Color(0.55f, 0.55f, 0.55f), new Color(0.3f, 0.29f, 0.27f), 1.15f,
            true, new Color(0.62f, 0.64f, 0.68f), 0.008f, 1f, 0.3f);

        private static LightingPreset Industrial() => Preset("Scene Default (Industrial)",
            new Color(0.6f, 0.7f, 0.9f), 0.35f, new Vector3(60, 30, 0), 0.6f,
            new Color(0.3f, 0.33f, 0.4f), new Color(0.28f, 0.28f, 0.3f), new Color(0.14f, 0.13f, 0.12f), 1f,
            false, Color.gray, 0f, 1f, 0.5f);

        private static List<LightingPreset> Presets(LightingPreset main) => new List<LightingPreset>
        {
            main,
            Preset("Bright Day", new Color(1f, 0.96f, 0.88f), 1.8f, new Vector3(52, -30, 0), 0.7f,
                new Color(0.7f, 0.78f, 0.9f), new Color(0.58f, 0.56f, 0.5f), new Color(0.32f, 0.28f, 0.22f), 1.2f,
                false, Color.gray, 0f, 1f, 0f),
            Overcast(),
            Preset("Night", new Color(0.55f, 0.65f, 1f), 0.12f, new Vector3(40, 140, 0), 0.5f,
                new Color(0.12f, 0.15f, 0.25f), new Color(0.1f, 0.1f, 0.14f), new Color(0.05f, 0.05f, 0.06f), 1f,
                true, new Color(0.05f, 0.06f, 0.1f), 0.02f, 1.6f, 0.6f),
            Preset("Flat (Readable)", new Color(1f, 1f, 1f), 0.8f, new Vector3(70, -30, 0), 0.3f,
                new Color(0.7f, 0.7f, 0.7f), new Color(0.7f, 0.7f, 0.7f), new Color(0.6f, 0.6f, 0.6f), 1f,
                false, Color.gray, 0f, 1f, 0.1f),
        };

        /// <summary>
        /// Sun + gradient ambient + preset rig (works right away, no bake), and everything baked GI
        /// needs: static geometry, Mixed lights, light probes, a reflection probe and a Lighting
        /// Settings asset. Run Bake Demo Lighting (GI) afterwards for bounce light.
        /// </summary>
        private static void AddLighting(Transform level, LightingPreset main, bool menu)
        {
            Light sun = Object.FindObjectsByType<Light>(FindObjectsInactive.Include)
                .FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }

            sun.shadows = LightShadows.Soft;
            sun.lightmapBakeType = LightmapBakeType.Mixed;
            RenderSettings.sun = sun;

            foreach (Light lamp in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
                if (lamp != sun && lamp.type != LightType.Directional) lamp.lightmapBakeType = LightmapBakeType.Mixed;

            // Show the default preset in the editor too
            sun.color = main.SunColor;
            sun.intensity = main.SunIntensity;
            sun.shadowStrength = main.ShadowStrength;
            sun.transform.rotation = Quaternion.Euler(main.SunRotation);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = main.Sky * main.AmbientIntensity;
            RenderSettings.ambientEquatorColor = main.Equator * main.AmbientIntensity;
            RenderSettings.ambientGroundColor = main.Ground * main.AmbientIntensity;
            RenderSettings.fog = main.Fog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = main.FogColor;
            RenderSettings.fogDensity = main.FogDensity;

            GameObject rig = new GameObject("Lighting");
            rig.AddComponent<DemoLighting>().SetUp(sun, Presets(main));

            // Baked GI: level geometry bounces light; props (no lightmap UVs) read light probes
            Bounds bounds = new Bounds(level.position, Vector3.zero);
            bool any = false;
            foreach (Renderer renderer in level.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is not MeshRenderer meshRenderer) continue;
                GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,
                    StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
                bool primitive = PrefabUtility.GetCorrespondingObjectFromSource(renderer.gameObject) == null;
                meshRenderer.receiveGI = primitive ? ReceiveGI.Lightmaps : ReceiveGI.LightProbes;
                if (!any) { bounds = renderer.bounds; any = true; }
                else bounds.Encapsulate(renderer.bounds);
            }

            if (any)
            {
                GameObject probes = new GameObject("Light Probes");
                probes.transform.SetParent(rig.transform, false);
                LightProbeGroup group = probes.AddComponent<LightProbeGroup>();
                List<Vector3> points = new List<Vector3>();
                float step = menu ? 3f : 4f;
                for (float x = bounds.min.x + 1f; x <= bounds.max.x - 1f; x += step)
                for (float z = bounds.min.z + 1f; z <= bounds.max.z - 1f; z += step)
                {
                    points.Add(new Vector3(x, 0.5f, z));
                    points.Add(new Vector3(x, 2.5f, z));
                }

                group.probePositions = points.ToArray();

                GameObject reflection = new GameObject("Reflection Probe");
                reflection.transform.SetParent(rig.transform, false);
                reflection.transform.position = new Vector3(bounds.center.x, 2f, bounds.center.z);
                ReflectionProbe probe = reflection.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Baked;
                probe.size = new Vector3(bounds.size.x, 8f, bounds.size.z);
                probe.boxProjection = true;
            }

            Lightmapping.lightingSettings = DemoLightingSettings();
        }

        private static LightingSettings DemoLightingSettings()
        {
            string path = $"{DATA}/Lighting/Demo.lighting";
            LightingSettings settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (settings != null) return settings;

            EnsureFolder($"{DATA}/Lighting");
            settings = new LightingSettings
            {
                name = "Demo",
                bakedGI = true,
                realtimeGI = false,
                mixedBakeMode = MixedLightingMode.IndirectOnly,
                lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
                lightmapResolution = 8f,
                lightmapPadding = 2,
                lightmapMaxSize = 1024,
                maxBounces = 2,
                directSampleCount = 32,
                indirectSampleCount = 256,
                environmentSampleCount = 256,
                ao = true,
            };
            AssetDatabase.CreateAsset(settings, path);
            return settings;
        }

        [MenuItem(MENU + "Bake Demo Lighting (GI)", false, 2)]
        private static void BakeLighting()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorUtility.DisplayDialog("Bake Demo Lighting",
                    "Bakes global illumination (bounce light, light probes, reflections) for the 4 demo scenes.\n\n" +
                    "Uses the GPU lightmapper; expect a few minutes per scene. Unity is busy until it finishes.",
                    "Bake", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            foreach (string name in new[] { MAIN_MENU, HUB, OUTSKIRTS, BUNKER })
            {
                string path = $"{SCENES}/{name}.unity";
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) continue;
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                if (Lightmapping.lightingSettings == null) Lightmapping.lightingSettings = DemoLightingSettings();
                bool ok = Lightmapping.Bake();
                EditorSceneManager.SaveScene(scene);
                Debug.Log(ok ? $"[Demo] Baked lighting: {name}" : $"[Demo] Lighting bake failed or was cancelled: {name}");
                if (!ok) break;
            }

            EditorSceneManager.OpenScene($"{SCENES}/{MAIN_MENU}.unity", OpenSceneMode.Single);
        }

        // ---------- Materials ----------

        private static readonly Dictionary<string, Color> COLORS = new Dictionary<string, Color>
        {
            { "Ground", new Color(0.52f, 0.49f, 0.42f) },
            { "Asphalt", new Color(0.3f, 0.3f, 0.32f) },
            { "Wall", new Color(0.68f, 0.64f, 0.58f) },
            { "Concrete", new Color(0.75f, 0.74f, 0.7f) },
            { "Bunker", new Color(0.55f, 0.6f, 0.58f) },
            { "Npc", new Color(0.3f, 0.5f, 0.8f) },
            { "Beacon", new Color(0.2f, 1f, 0.35f, 0.45f) },
        };

        private static Material Mat(string name)
        {
            string path = $"{DATA}/Materials/Demo_{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                if (COLORS.TryGetValue(name, out Color current) && material.HasProperty("_BaseColor"))
                {
                    material.SetColor("_BaseColor", current);
                    EditorUtility.SetDirty(material);
                }

                return material;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = $"Demo_{name}" };
            Color color = COLORS.TryGetValue(name, out Color c) ? c : Color.gray;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.15f);

            if (name == "Beacon")
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(0.2f, 1f, 0.35f) * 2f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.renderQueue = (int)RenderQueue.Transparent;
                material.SetOverrideTag("RenderType", "Transparent");
            }

            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // ---------- Helpers ----------

        private static InputActionAsset Input() => AssetDatabase.LoadAssetAtPath<InputActionAsset>(INPUT);

        private static void Persist(GameObject target, string key, bool loseOnDeath)
        {
            RaidBagPersistence persistence = target.GetComponent<RaidBagPersistence>();
            if (persistence == null) persistence = target.AddComponent<RaidBagPersistence>();
            SerializedObject so = new SerializedObject(persistence);
            so.FindProperty("m_Key").stringValue = key;
            so.FindProperty("m_LoseOnDeath").boolValue = loseOnDeath;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(Object target, string property, object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(property);
            if (p == null)
            {
                Warn($"{target.GetType().Name} has no field {property}.");
                return;
            }

            switch (value)
            {
                case string s: p.stringValue = s; break;
                case float f: p.floatValue = f; break;
                case int i: p.intValue = i; break;
                case bool b: p.boolValue = b; break;
                case Object o: p.objectReferenceValue = o; break;
                case null: p.objectReferenceValue = null; break;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject Root(string name) =>
            SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == name);

        private static Transform FindPath(string path)
        {
            string[] parts = path.Split('/');
            GameObject root = Root(parts[0]);
            if (root == null) return null;
            return parts.Length == 1 ? root.transform : root.transform.Find(string.Join("/", parts.Skip(1)));
        }

        private static void DeleteRoot(string name)
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                if (root != null && root.name == name) Object.DestroyImmediate(root);
        }

        private static T FindAsset<T>(string name, string filter, string folder) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets($"{name} {filter}", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != name) continue;
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null) return asset;
            }

            return null;
        }

        private static void Save(Scene scene, string name)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, $"{SCENES}/{name}.unity"))
                Warn($"Couldn't save {name}.");
        }

        private static void SetBuildScenes()
        {
            string[] demo = { MAIN_MENU, HUB, OUTSKIRTS, BUNKER };
            List<EditorBuildSettingsScene> scenes = demo
                .Select(n => new EditorBuildSettingsScene($"{SCENES}/{n}.unity", true))
                .ToList();

            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
                if (!scenes.Any(s => s.path == existing.path)) scenes.Add(existing);

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void Warn(string message)
        {
            REPORT.Add(message);
            Debug.LogWarning($"[Demo] {message}");
        }
    }
}
