// DEMON INCURSION: builds "Prototype Yard", a grey-box scene made from the Synty POLYGON
// Prototype prefabs. It borrows the look of the pack's Demo scene (5x5 floor grid, walled
// buildings, a block structure, posed pawns, props and floating icons) with its own layout:
// a central two-level block platform, three buildings, a firing range, an obstacle course,
// a pond and a plaza.
// Menu: Tools/Demon Incursion/Synty/Build Prototype Yard Scene
// Pieces are placed by their measured renderer bounds, and ramps/stairs are turned by finding
// their high side, so pivots and modelling orientation don't matter. The layout is seeded, so
// every rebuild gives the same scene; change SEED for a different scatter.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace DemonIncursion.EditorTools
{
    public static class PrototypeYardBuilder
    {
        private const string PREFABS = "Assets/Thirdparty/3DModels/Synty/PolygonPrototype/Prefabs";
        private const string VOLUME_PROFILE = "Assets/Thirdparty/3DModels/Synty/PolygonPrototype/Scenes/Demo/Prototype_Demo.asset";
        private const string SCENE = "Assets/_DungeonHouse/_Scenes/Prototype_Yard.unity";
        private const int SEED = 1945;

        private const float HALF = 30f;     // the yard is 60 x 60, centred on the origin
        private const float TILE = 5f;

        private static Dictionary<string, string> _paths;
        private static Dictionary<string, GameObject> _prefabs;
        private static HashSet<string> _missing;
        private static List<Rect> _blocked;
        private static System.Random _rng;
        private static int _count;

        [MenuItem("Tools/Demon Incursion/Synty/Build Prototype Yard Scene")]
        private static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            IndexPrefabs();
            if (_paths.Count == 0)
            {
                Debug.LogError($"[Prototype Yard] No prefabs found under {PREFABS}.");
                return;
            }

            _missing = new HashSet<string>();
            _blocked = new List<Rect>();
            _rng = new System.Random(SEED);
            _count = 0;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Transform environment = Group("Environment");
            Transform buildings = Group("Buildings");
            Transform props = Group("Props");
            Transform characters = Group("Characters");
            Transform icons = Group("Icons");
            Transform backdrop = Group("Backdrop");

            Ground(environment);
            Pond(environment, props);
            Platform(environment, props, icons, characters);
            Shop(buildings, props, icons);
            Workshop(buildings, props, icons);
            Kiosk(buildings, props);
            FiringRange(props, characters, icons);
            ObstacleCourse(props, icons);
            Plaza(props, characters, icons);
            Scatter(props);
            Backdrop(backdrop);

            foreach (Transform t in new[] { environment, buildings, backdrop })
                MarkStatic(t.gameObject);

            SetUpLighting();
            SetUpCamera();

            Directory.CreateDirectory(Path.GetDirectoryName(SCENE));
            EditorSceneManager.SaveScene(scene, SCENE);

            Debug.Log($"[Prototype Yard] Built {SCENE} with {_count} prefabs." +
                      (_missing.Count > 0 ? $" Missing prefabs skipped: {string.Join(", ", _missing)}" : ""));
        }

        // ---------- Areas ----------

        private static void Ground(Transform parent)
        {
            Transform ground = Child(parent, "Ground");
            int tiles = Mathf.RoundToInt(HALF * 2 / TILE);
            for (int i = 0; i < tiles; i++)
            for (int j = 0; j < tiles; j++)
            {
                bool path = i == tiles / 2 - 1 || j == tiles / 2 - 1 || i == 1 && j > 2 && j < tiles - 3;
                string name = path ? "SM_Buildings_Floor_5x5_01" : "SM_Buildings_Floor_5x5_01P";
                Vector3 corner = new Vector3(-HALF + i * TILE, 0f, -HALF + j * TILE);
                PlaceTop(name, ground, corner, 0f, 0f);
            }
        }

        private static void Pond(Transform environment, Transform props)
        {
            Rect area = new Rect(14f, 14f, 14f, 13f);
            Block(area, 1f);

            GameObject water = PlaceCenter("SM_Generic_Water_Plane_01", environment, Centre(area, 0.04f), 0f);
            FitFootprint(water, area.size);

            Transform edge = Child(props, "Pond Edge");
            for (int i = 0; i < 18; i++)
            {
                Vector3 p = OnRectEdge(area, 0.8f);
                Place(i % 3 == 0 ? "SM_Generic_Small_Rocks_01" : i % 3 == 1 ? "SM_Generic_Small_Rocks_02" : "SM_Generic_Grass_Patch_01",
                    edge, p, Yaw());
            }

            Place("SM_Generic_Tree_02", edge, new Vector3(12f, 0f, 27f), Yaw());
            Place("SM_Generic_Tree_04", edge, new Vector3(28.5f, 0f, 12f), Yaw());
            Place("SM_Prop_Tree_Palm_01", edge, new Vector3(13f, 0f, 13f), Yaw());
            Place("SM_Generic_TreeStump_01", edge, new Vector3(27f, 0f, 28f), Yaw());

            // a little plank jetty
            for (int i = 0; i < 3; i++)
                Place("SM_Prop_WoodPlank_01", edge, new Vector3(18f + i * 0.9f, 0.08f, 14.6f), 90f);
        }

        private static void Platform(Transform environment, Transform props, Transform icons, Transform characters)
        {
            Transform platform = Child(environment, "Block Platform");
            Vector3 origin = new Vector3(-4f, 0f, -4f);
            float h = Measure("SM_Buildings_Block_1x1_01P").y;
            if (h <= 0.01f) h = 1f;

            Block(new Rect(origin.x - 1.5f, origin.z - 2.5f, 11f, 12f), 0f);

            for (int x = 0; x < 8; x++)
            for (int z = 0; z < 8; z++)
            {
                PlaceCorner("SM_Buildings_Block_1x1_01P", platform, origin + new Vector3(x, 0f, z), 0f);
                bool upper = x >= 2 && x < 6 && z >= 2 && z < 6;
                if (upper) PlaceCorner((x + z) % 2 == 0 ? "SM_Buildings_Block_1x1_01" : "SM_Buildings_Block_1x1_01P", platform, origin + new Vector3(x, h, z), 0f);
            }

            // south ramps to level 1, then on to level 2
            PlaceSlope("SM_Buildings_Ramp_45_1x1_01P", platform, origin + new Vector3(3f, 0f, -1f), Vector3.forward);
            PlaceSlope("SM_Buildings_Ramp_45_1x1_01P", platform, origin + new Vector3(4f, 0f, -1f), Vector3.forward);
            PlaceSlope("SM_Buildings_Ramp_45_1x1_01", platform, origin + new Vector3(3f, h, 1f), Vector3.forward);
            PlaceSlope("SM_Buildings_Ramp_45_1x1_01", platform, origin + new Vector3(4f, h, 1f), Vector3.forward);

            // east stairs and a west ladder
            PlaceSlope("SM_Buildings_Stairs_1x1_01P", platform, origin + new Vector3(8f, 0f, 3f), Vector3.left);
            PlaceSlope("SM_Buildings_Stairs_1x1_01P", platform, origin + new Vector3(8f, 0f, 4f), Vector3.left);
            Place("SM_Prop_Ladder_1x2_01P", platform, origin + new Vector3(-0.35f, 0f, 5.5f), 90f);

            // rails on the upper deck edges, leaving the ramp gap
            for (int i = 0; i < 4; i++)
            {
                if (i != 1 && i != 2) PlaceCorner("SM_Buildings_Rail_1x1_01P", platform, origin + new Vector3(2f + i, h * 2f, 2f), 0f);
                PlaceCorner("SM_Buildings_Rail_1x1_01P", platform, origin + new Vector3(2f + i, h * 2f, 5.8f), 0f);
            }

            Vector3 top = origin + new Vector3(4f, h * 2f, 4f);
            Place("SM_Prop_FlagPole_01", props, top, 0f);
            Place("SM_Prop_Chest_Wood_01", props, origin + new Vector3(1f, h, 6.5f), 180f);
            Place("SM_Prop_Crate_Question_01", props, origin + new Vector3(6.6f, h, 1.2f), 15f);
            Place("SM_Pawn_Idle_Female_01", characters, origin + new Vector3(5.2f, h * 2f, 4.8f), 200f);

            Transform coins = Child(icons, "Coin Ring");
            for (int i = 0; i < 12; i++)
            {
                float a = i / 12f * Mathf.PI * 2f;
                Place("SM_Icon_Coin_02", coins, top + new Vector3(Mathf.Cos(a) * 3.2f, 1.6f, Mathf.Sin(a) * 3.2f), -a * Mathf.Rad2Deg);
            }

            Place("SM_Icon_Star_01", icons, top + Vector3.up * 4.5f, 0f);
            Place("SM_Icon_Arrow_Small_UpDown_01", icons, origin + new Vector3(4f, 2.2f, -2f), 0f);
        }

        private static void Shop(Transform buildings, Transform props, Transform icons)
        {
            Rect r = new Rect(-26f, -26f, 10f, 10f);
            Transform shop = Child(buildings, "Shop");
            float height = Room(shop, r,
                south: new[] { "SM_Buildings_WallDoor_5x3_01P", "SM_Buildings_WallWindow_5x3_01P" },
                north: new[] { "SM_Buildings_Wall_5x3_01P", "SM_Buildings_Wall_5x3_01P" },
                west: new[] { "SM_Buildings_WallWindow_5x3_01P", "SM_Buildings_Wall_5x3_01P" },
                east: new[] { "SM_Buildings_WallWindowDouble_5x3_01P", "SM_Buildings_Wall_5x3_01P" });
            FlatRoof(shop, r, height, true);
            Place("SM_Prop_Ladder_1x4_01P", shop, new Vector3(r.xMax + 0.25f, 0f, r.y + 7.5f), -90f);

            Place("SM_Prop_Crate_01", props, new Vector3(r.x + 3f, 0f, r.yMax + 1.2f), Yaw());
            Place("SM_Prop_Crate_02", props, new Vector3(r.x + 4.3f, 0f, r.yMax + 1.0f), Yaw());
            Place("SM_Prop_Barrel_01", props, new Vector3(r.x + 1.2f, 0f, r.yMax + 1.4f), Yaw());
            Place("SM_Prop_Vase_01", props, new Vector3(r.x + 2f, 0f, r.y + 2f), 0f);
            Place("SM_Prop_Chest_Wood_01", props, new Vector3(r.x + 7.5f, 0f, r.y + 7.5f), 225f);
            Place("SM_Note_Wip_01", props, new Vector3(r.x + 8f, 1.6f, r.y - 0.12f), 180f);
            Place("SM_Icon_CoinBag_01", icons, new Vector3(r.x + 2.5f, height + 3.2f, r.y + 5f), 0f);
        }

        private static void Workshop(Transform buildings, Transform props, Transform icons)
        {
            Rect r = new Rect(-27f, 8f, 10f, 10f);
            Transform shop = Child(buildings, "Workshop");
            float height = Room(shop, r,
                south: new[] { "SM_Buildings_WallDoorDouble_5x3_01P", "SM_Buildings_Wall_5x3_01P" },
                north: new[] { "SM_Buildings_WallWindow_5x3_01P", "SM_Buildings_WallWindow_5x3_01P" },
                west: new[] { "SM_Buildings_Wall_5x3_01P", "SM_Buildings_Wall_5x3_01P" },
                east: new[] { "SM_Buildings_WallArch_2x3_01P", "SM_Buildings_Wall_2x3_01P", "SM_Buildings_Wall_1x3_01P", "SM_Buildings_WallWindow_5x3_01P" });

            // second storey on the north half of the roof, reached by stairs on the east side
            Rect upper = new Rect(r.x, r.y + 5f, 10f, 5f);
            FlatRoof(shop, r, height, false);
            float roofTop = height + Measure("SM_Buildings_Floor_5x5_01P").y;
            float upperTop = Room(shop, upper, roofTop,
                south: new[] { "SM_Buildings_WallDoor_5x3_01P", "SM_Buildings_WallWindow_5x3_01P" },
                north: new[] { "SM_Buildings_Wall_5x3_01P", "SM_Buildings_Wall_5x3_01P" },
                west: new[] { "SM_Buildings_Wall_5x3_01P" },
                east: new[] { "SM_Buildings_WallWindow_5x3_01P" });
            FlatRoof(shop, upper, upperTop, false);

            float step = Measure("SM_Buildings_Stairs_1x1_02P").y;
            if (step <= 0.01f) step = 1f;
            int steps = Mathf.Max(1, Mathf.RoundToInt(roofTop / step));
            Block(new Rect(r.xMax, r.y, steps + 0.5f, 3f), 0.5f);
            for (int i = 0; i < steps; i++)
            {
                float x = r.xMax + 0.05f + (steps - 1 - i);
                for (int b = 0; b < i; b++)
                    PlaceCorner("SM_Buildings_Block_1x1_01P", shop, new Vector3(x, b * step, r.y + 1f), 0f);
                PlaceSlope("SM_Buildings_Stairs_1x1_02P", shop, new Vector3(x, i * step, r.y + 1f), Vector3.left);
            }

            Place("SM_Veh_Car_Sports_01", props, new Vector3(r.x + 5f, 0f, r.y - 4.5f), 95f);
            Place("SM_Prop_Pipe_03", props, new Vector3(r.x + 1.5f, 0f, r.y - 1.5f), 90f);
            Place("SM_Prop_Pipe_Curve_01", props, new Vector3(r.x + 0.5f, 0f, r.y - 2.6f), 0f);
            Place("SM_Prop_MetalPlate_01", props, new Vector3(r.x + 8f, 0.02f, r.y - 2f), 20f);
            Place("SM_Switch_Lever_01", props, new Vector3(r.x - 0.6f, 0f, r.y + 3f), 90f);
            Place("SM_Note_Fix_01", props, new Vector3(r.x + 2.5f, 1.6f, r.y - 0.12f), 180f);
            Place("SM_Icon_Repair_01", icons, new Vector3(r.x + 5f, upperTop + 2.5f, r.y + 7.5f), 0f);
        }

        private static void Kiosk(Transform buildings, Transform props)
        {
            Rect r = new Rect(9f, -26f, 5f, 5f);
            Transform kiosk = Child(buildings, "Kiosk");
            float height = Room(kiosk, r,
                south: new[] { "SM_Buildings_WallWindow_5x3_01P" },
                north: new[] { "SM_Buildings_WallDoor_5x3_01P" },
                west: new[] { "SM_Buildings_Wall_5x3_01P" },
                east: new[] { "SM_Buildings_Wall_5x3_01P" });
            FlatRoof(kiosk, r, height, false);
            GameObject roof = PlaceCenter("SM_Buildings_RoofAngledPoint_5x5_01P", kiosk, Centre(r, height + Measure("SM_Buildings_Floor_5x5_01P").y), 0f);
            if (roof != null) FitFootprint(roof, r.size + Vector2.one * 0.4f);

            Place("SM_Prop_Microphone_Stand_01", props, new Vector3(r.center.x, 0f, r.yMax + 1.5f), 180f);
            Place("SM_Prop_Barrier_01", props, new Vector3(r.x - 1.5f, 0f, r.center.y), 90f);
        }

        private static void FiringRange(Transform props, Transform characters, Transform icons)
        {
            Rect lane = new Rect(13f, -14f, 15f, 18f);
            Block(lane, 0.5f);
            Transform range = Child(props, "Firing Range");

            for (int i = 0; i < 4; i++)
            {
                float z = lane.y + 2.5f + i * 4.2f;
                Place("SM_Prop_Barrier_01", range, new Vector3(lane.x + 2.6f, 0f, z), 90f);
                Place(i % 2 == 0 ? "SM_Pawn_Weapon_Male_01" : "SM_Pawn_Weapon_Female_01", characters, new Vector3(lane.x + 1.4f, 0f, z), 90f);
                Place("SM_Prop_Target_Stand_01", range, new Vector3(lane.xMax - 1f, 0f, z + (i - 1.5f) * 0.4f), -90f);
                Place("SM_Prop_MetalPlate_02", range, new Vector3(lane.x + 1.2f, 0.02f, z + 1.4f), 0f);
            }

            Place("SM_Prop_Target_02", range, new Vector3(lane.xMax - 0.4f, 1.4f, lane.yMax - 1.5f), -90f);
            Place("SM_Prop_Target_03", range, new Vector3(lane.xMax - 0.4f, 1.0f, lane.y + 0.8f), -90f);
            Place("SM_Pawn_Weapon_Male_02", characters, new Vector3(lane.x + 6f, 0f, lane.yMax + 1.5f), 160f);
            Place("SM_Pawn_Cover_Female_01", characters, new Vector3(lane.x + 4f, 0f, lane.y - 1.4f), 70f);

            for (int i = 0; i < 6; i++)
                Place("SM_Prop_Cone_01", range, new Vector3(lane.x + 4f + i * 1.8f, 0f, lane.y - 0.5f), 0f);

            Place("SM_Prop_Rifle_01", range, new Vector3(lane.x + 0.4f, 0.05f, lane.y + 1f), 30f);
            Place("SM_Prop_Pistol_01", range, new Vector3(lane.x + 0.6f, 0.05f, lane.y + 5.5f), 80f);
            Place("SM_Prop_C4_01", range, new Vector3(lane.xMax - 2f, 0f, lane.center.y), 0f);

            Place("SM_Icon_Ammo_01", icons, new Vector3(lane.x + 1.4f, 3.2f, lane.y + 2.5f), 0f);
            Place("SM_Icon_Ammo_03", icons, new Vector3(lane.x + 1.4f, 3.2f, lane.y + 10.9f), 0f);
            Place("SM_Icon_Gun_01", icons, new Vector3(lane.center.x, 4.5f, lane.center.y), 0f);
            Place("SM_Icon_Arrow_Long_01", icons, new Vector3(lane.center.x, 0.1f, lane.yMax + 0.5f), 0f);
        }

        private static void ObstacleCourse(Transform props, Transform icons)
        {
            Rect course = new Rect(-12f, -28.5f, 18f, 8f);
            Block(course, 0.5f);
            Transform root = Child(props, "Obstacle Course");

            Place("SM_Icon_Text_Start_01", icons, new Vector3(course.x + 0.5f, 3f, course.center.y), 90f);
            Place("SM_Icon_Text_Finish_01", icons, new Vector3(course.xMax - 0.5f, 3f, course.center.y), 90f);

            for (int i = 0; i < 7; i++)
                Place("SM_Prop_Cone_01", root, new Vector3(course.x + 2f + i * 1.6f, 0f, course.center.y + (i % 2 == 0 ? 1.4f : -1.4f)), 0f);

            Place("SM_Prop_BoostPad_01", root, new Vector3(course.x + 13.5f, 0.02f, course.center.y), 90f);
            PlaceSlope("SM_Buildings_Ramp_25_1x1_01P", root, new Vector3(course.x + 15f, 0f, course.center.y - 1f), Vector3.right);
            PlaceSlope("SM_Buildings_Ramp_25_1x1_01P", root, new Vector3(course.x + 15f, 0f, course.center.y), Vector3.right);

            string[] shapes =
            {
                "SM_Primitive_Cube_01P", "SM_Primitive_Cylander_01P", "SM_Primitive_Torus_01P", "SM_Primitive_Sphere_01P",
                "SM_Primitive_Pyramid_01", "SM_Primitive_Wedge_01", "SM_Primitive_Tube_01P", "SM_Primitive_Helix_01"
            };
            for (int i = 0; i < shapes.Length; i++)
                Place(shapes[i], root, new Vector3(course.x + 1.5f + i * 2.2f, 0f, course.y + 0.4f), Yaw());

            for (int i = 0; i < 3; i++)
            {
                Vector3 p = new Vector3(course.x + 4f + i * 4f, 0f, course.yMax + 0.8f);
                Place("SM_Prop_Chest_Wood_01", root, p, 0f);
                Place("SM_Icon_Coin_01", icons, p + Vector3.up * 1.8f, 0f);
            }

            Place("SM_Prop_Crate_Exclamation_01", root, new Vector3(course.xMax + 1.2f, 0f, course.y + 1.5f), Yaw());
            Place("SM_Prop_Minigolf_Flag_01", root, new Vector3(course.xMax - 1.2f, 0f, course.y + 1f), 0f);
        }

        private static void Plaza(Transform props, Transform characters, Transform icons)
        {
            Vector3 c = new Vector3(-2f, 0f, 20f);
            Block(new Rect(c.x - 7f, c.z - 7f, 14f, 14f), 0f);
            Transform plaza = Child(props, "Plaza");

            PlaceCenter("SM_Buildings_FloorCurved_5x5_01P", plaza, c + new Vector3(0f, 0.02f, 0f), 0f);
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2f;
                Place("SM_Prop_Barrel_01", plaza, c + new Vector3(Mathf.Cos(a) * 6f, 0f, Mathf.Sin(a) * 6f), Yaw());
            }

            GameObject fireBarrel = Place("SM_Prop_Barrel_01", plaza, c + new Vector3(4f, 0f, -1.5f), 0f);
            if (fireBarrel != null) Place("FX_Fire_01", plaza, c + new Vector3(4f, GetBounds(fireBarrel).max.y, -1.5f), 0f);
            Place("FX_Smoke_Small_Light_01", plaza, c + new Vector3(-4.5f, 0f, 3f), 0f);

            Place("SM_Pawn_Idle_Male_01", characters, c + new Vector3(-1.5f, 0f, 0.5f), 120f);
            Place("SM_Pawn_Handsup_Female_01", characters, c + new Vector3(1.2f, 0f, 1.5f), 230f);
            Place("SM_Pawn_Walk_Male_01", characters, c + new Vector3(3f, 0f, -4f), 300f);
            Place("SM_Pawn_Run_Female_01", characters, c + new Vector3(-5f, 0f, -3f), 40f);
            Place("SM_Pawn_Cower_Male_01", characters, c + new Vector3(-3.5f, 0f, 4.2f), 150f);
            Place("SM_Pawn_Dead_Female_01", characters, c + new Vector3(5f, 0f, 4.5f), 70f);
            Place("SM_Pawn_Walk_Female_01", characters, new Vector3(-10f, 0f, 2f), 10f);
            Place("SM_Pawn_Run_Male_01", characters, new Vector3(6f, 0f, -16f), 250f);
            Place("SM_Pawn_Idle_Male_01", characters, new Vector3(-14f, 0f, -18f), 90f);

            Place("SM_Icon_SelectionRing_03", icons, c + new Vector3(-1.5f, 0.05f, 0.5f), 0f);
            Place("SM_Icon_SpeechBubble_02", icons, c + new Vector3(1.2f, 2.6f, 1.5f), 230f);
            Place("SM_Icon_Player_01", icons, c + new Vector3(-1.5f, 2.8f, 0.5f), 0f);
            Place("SM_Icon_Heart_01", icons, c + new Vector3(-3.5f, 2.2f, 4.2f), 0f);
            Place("SM_Icon_Skull_01", icons, c + new Vector3(5f, 1.4f, 4.5f), 0f);

            // floating sign over the plaza; turn the whole group around if it reads backwards
            Transform sign = Child(icons, "Sign YARD");
            sign.position = c + new Vector3(0f, 7f, 5f);
            sign.rotation = Quaternion.Euler(0f, 180f, 0f);
            string[] letters = { "SM_Icon_Letter_Y_01", "SM_Icon_Letter_A_01", "SM_Icon_Letter_R_01", "SM_Icon_Letter_D_01" };
            for (int i = 0; i < letters.Length; i++)
            {
                GameObject letter = Spawn(letters[i], sign);
                if (letter == null) continue;
                letter.transform.localPosition = new Vector3((i - 1.5f) * 2.2f, 0f, 0f);
                letter.transform.localRotation = Quaternion.identity;
            }

            Place("SM_Prop_Tree_Square_01", plaza, c + new Vector3(-8.5f, 0f, 6f), Yaw());
            Place("SM_Prop_Tree_Round_01", plaza, c + new Vector3(8.5f, 0f, 6.5f), Yaw());
            Place("SM_Prop_Tree_Round_02", plaza, c + new Vector3(8.5f, 0f, -6f), Yaw());
            Place("SM_Prop_Tree_Bush_01", plaza, c + new Vector3(-8f, 0f, -6.5f), Yaw());
        }

        private static void Scatter(Transform props)
        {
            Transform scatter = Child(props, "Scatter");
            string[] cover = { "SM_Prop_Crate_01", "SM_Prop_Crate_02", "SM_Prop_Crate_03", "SM_Prop_Barrel_01", "SM_Prop_Cone_01" };
            string[] nature = { "SM_Prop_Tree_Pine_01", "SM_Prop_Tree_Pine_02", "SM_Prop_Tree_Palm_02", "SM_Generic_Tree_01", "SM_Generic_Tree_03", "SM_Prop_Tree_Square_02" };
            string[] ground = { "SM_Generic_Grass_Patch_01", "SM_Generic_Grass_Patch_02", "SM_Generic_Small_Rocks_01" };

            ScatterSet(scatter, cover, 22, 1.2f, false);
            ScatterSet(scatter, ground, 26, 0.8f, false);
            ScatterSet(scatter, nature, 12, 2.5f, true);

            string[] notes = { "SM_Note_Bug_01", "SM_Note_Kick_Me_01", "SM_Note_Polish_01", "SM_Note_Test_01" };
            foreach (string note in notes)
                if (TryFree(1f, false, out Vector3 p)) Place(note, scatter, p + Vector3.up * 0.02f, Yaw());
        }

        private static void Backdrop(Transform parent)
        {
            string[] mountains = { "SM_Generic_Mountains_Grass_01", "SM_Generic_Mountains_Grass_02", "SM_Generic_Mountains_Soft_01", "SM_Generic_Mountains_Snow_01" };
            for (int i = 0; i < 10; i++)
            {
                float a = (i / 10f + 0.03f) * Mathf.PI * 2f;
                Place(mountains[i % mountains.Length], parent, new Vector3(Mathf.Cos(a) * 85f, -0.5f, Mathf.Sin(a) * 85f), Yaw());
            }

            for (int i = 0; i < 6; i++)
            {
                float a = (i / 6f + 0.11f) * Mathf.PI * 2f;
                GameObject cloud = Spawn($"SM_Generic_Cloud_0{i % 4 + 1}", parent);
                if (cloud == null) continue;
                cloud.transform.position = new Vector3(Mathf.Cos(a) * 55f, 28f + i % 3 * 4f, Mathf.Sin(a) * 55f);
                cloud.transform.rotation = Quaternion.Euler(0f, Yaw(), 0f);
            }
        }

        // ---------- Buildings ----------

        private static float Room(Transform parent, Rect r, string[] south, string[] north, string[] west, string[] east) =>
            Room(parent, r, 0f, south, north, west, east);

        // walls inside the footprint r standing at height y, with a column on each corner to
        // hide the overlap; returns the height of the wall tops
        private static float Room(Transform parent, Rect r, float y, string[] south, string[] north, string[] west, string[] east)
        {
            if (y <= 0.01f) Block(r, 1.2f);
            float t = WallThickness(south.FirstOrDefault() ?? "SM_Buildings_Wall_5x3_01P");
            float h = 0f;
            h = Mathf.Max(h, WallRun(parent, south, new Vector3(r.x, y, r.y), true, r.width));
            h = Mathf.Max(h, WallRun(parent, north, new Vector3(r.x, y, r.yMax - t), true, r.width));
            h = Mathf.Max(h, WallRun(parent, west, new Vector3(r.x, y, r.y), false, r.height));
            h = Mathf.Max(h, WallRun(parent, east, new Vector3(r.xMax - t, y, r.y), false, r.height));
            if (h <= 0f) h = 3f;

            Vector3 column = Measure("SM_Buildings_Column_1x3_01P");
            if (column.x > 0f)
            {
                float cx = column.x, cz = column.z;
                Vector3[] corners =
                {
                    new Vector3(r.x, y, r.y), new Vector3(r.xMax - cx, y, r.y),
                    new Vector3(r.x, y, r.yMax - cz), new Vector3(r.xMax - cx, y, r.yMax - cz)
                };
                foreach (Vector3 c in corners) PlaceCorner("SM_Buildings_Column_1x3_01P", parent, c, 0f);
            }

            return y + h;
        }

        private static float WallRun(Transform parent, string[] names, Vector3 start, bool alongX, float length)
        {
            float done = 0f;
            float height = 0f;
            List<string> queue = names.ToList();
            while (done < length - 0.05f)
            {
                string name = queue.Count > 0 ? queue[0] : "SM_Buildings_Wall_1x3_01P";
                if (queue.Count > 0) queue.RemoveAt(0);

                float yaw = WallYaw(name, alongX);
                Vector3 size = Measure(name, yaw);
                float pieceLength = alongX ? size.x : size.z;
                if (pieceLength <= 0.01f) break;
                if (done + pieceLength > length + 0.05f)
                {
                    if (name == "SM_Buildings_Wall_1x3_01P") break;
                    queue.Clear();
                    continue;
                }

                Vector3 corner = start + (alongX ? new Vector3(done, 0f, 0f) : new Vector3(0f, 0f, done));
                GameObject go = PlaceCorner(name, parent, corner, yaw);
                if (go != null) height = Mathf.Max(height, size.y);
                done += pieceLength;
            }

            return height;
        }

        private static void FlatRoof(Transform parent, Rect r, float height, bool rails)
        {
            for (float x = r.x; x < r.xMax - 0.1f; x += TILE)
            for (float z = r.y; z < r.yMax - 0.1f; z += TILE)
                PlaceCorner("SM_Buildings_Floor_5x5_01P", parent, new Vector3(x, height, z), 0f);

            if (!rails) return;
            float top = height + Measure("SM_Buildings_Floor_5x5_01P").y;
            float t = WallThickness("SM_Buildings_Rail_5x1_01P");
            WallRun(parent, new[] { "SM_Buildings_Rail_5x1_01P", "SM_Buildings_Rail_5x1_01P" }, new Vector3(r.x, top, r.y), true, r.width);
            WallRun(parent, new[] { "SM_Buildings_Rail_5x1_01P", "SM_Buildings_Rail_5x1_01P" }, new Vector3(r.x, top, r.yMax - t), true, r.width);
        }

        private static float WallYaw(string name, bool alongX)
        {
            Vector3 size = Measure(name, 0f);
            bool longX = size.x >= size.z;
            return longX == alongX ? 0f : 90f;
        }

        private static float WallThickness(string name)
        {
            Vector3 size = Measure(name, 0f);
            float t = Mathf.Min(size.x, size.z);
            return t > 0f ? t : 0.25f;
        }

        // ---------- Scatter helpers ----------

        private static void ScatterSet(Transform parent, string[] names, int count, float radius, bool edgesOnly)
        {
            for (int i = 0; i < count; i++)
                if (TryFree(radius, edgesOnly, out Vector3 p))
                    Place(names[_rng.Next(names.Length)], parent, p, Yaw());
        }

        private static bool TryFree(float radius, bool edgesOnly, out Vector3 point)
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                float x = Range(-HALF + 1.5f, HALF - 1.5f);
                float z = Range(-HALF + 1.5f, HALF - 1.5f);
                if (edgesOnly)
                {
                    if (_rng.Next(2) == 0) x = Mathf.Sign(x) * Range(HALF - 3.5f, HALF - 1.5f);
                    else z = Mathf.Sign(z) * Range(HALF - 3.5f, HALF - 1.5f);
                }

                Rect probe = new Rect(x - radius, z - radius, radius * 2f, radius * 2f);
                if (_blocked.Any(b => b.Overlaps(probe))) continue;
                _blocked.Add(probe);
                point = new Vector3(x, 0f, z);
                return true;
            }

            point = Vector3.zero;
            return false;
        }

        private static void Block(Rect r, float margin) =>
            _blocked.Add(new Rect(r.x - margin, r.y - margin, r.width + margin * 2f, r.height + margin * 2f));

        private static Vector3 OnRectEdge(Rect r, float outset)
        {
            float t = Range(0f, 1f);
            switch (_rng.Next(4))
            {
                case 0: return new Vector3(Mathf.Lerp(r.x, r.xMax, t), 0f, r.y - outset);
                case 1: return new Vector3(Mathf.Lerp(r.x, r.xMax, t), 0f, r.yMax + outset);
                case 2: return new Vector3(r.x - outset, 0f, Mathf.Lerp(r.y, r.yMax, t));
                default: return new Vector3(r.xMax + outset, 0f, Mathf.Lerp(r.y, r.yMax, t));
            }
        }

        private static Vector3 Centre(Rect r, float y) => new Vector3(r.center.x, y, r.center.y);
        private static float Range(float a, float b) => a + (float)_rng.NextDouble() * (b - a);
        private static float Yaw() => _rng.Next(0, 24) * 15f;

        // ---------- Placement ----------

        // footprint centre at (x, z), bottom at y
        private static GameObject Place(string name, Transform parent, Vector3 position, float yaw) =>
            PlaceCenter(name, parent, position, yaw);

        private static GameObject PlaceCenter(string name, Transform parent, Vector3 position, float yaw)
        {
            GameObject go = Spawn(name, parent, yaw);
            if (go == null) return null;
            Bounds b = GetBounds(go);
            go.transform.position += new Vector3(position.x - b.center.x, position.y - b.min.y, position.z - b.center.z);
            return go;
        }

        // footprint minimum corner at (x, z), bottom at y
        private static GameObject PlaceCorner(string name, Transform parent, Vector3 corner, float yaw)
        {
            GameObject go = Spawn(name, parent, yaw);
            if (go == null) return null;
            Bounds b = GetBounds(go);
            go.transform.position += corner - b.min;
            return go;
        }

        // footprint minimum corner at (x, z), top at topY
        private static GameObject PlaceTop(string name, Transform parent, Vector3 corner, float topY, float yaw)
        {
            GameObject go = Spawn(name, parent, yaw);
            if (go == null) return null;
            Bounds b = GetBounds(go);
            go.transform.position += new Vector3(corner.x - b.min.x, topY - b.max.y, corner.z - b.min.z);
            return go;
        }

        // a ramp or stair whose high side faces 'up', with its footprint corner at 'corner'
        private static GameObject PlaceSlope(string name, Transform parent, Vector3 corner, Vector3 up)
        {
            GameObject go = Spawn(name, parent, 0f);
            if (go == null) return null;
            Vector3 high = HighSide(go);
            float yaw = Vector3.SignedAngle(high, up, Vector3.up);
            yaw = Mathf.Round(yaw / 90f) * 90f;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation;
            Bounds b = GetBounds(go);
            go.transform.position += corner - b.min;
            return go;
        }

        private static Vector3 HighSide(GameObject go)
        {
            List<Vector3> points = new List<Vector3>();
            foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                foreach (Vector3 v in filter.sharedMesh.vertices) points.Add(filter.transform.TransformPoint(v));
            }

            if (points.Count == 0) return Vector3.forward;
            float max = points.Max(p => p.y);
            float min = points.Min(p => p.y);
            Vector3 all = points.Aggregate(Vector3.zero, (a, p) => a + p) / points.Count;
            List<Vector3> top = points.Where(p => p.y > max - (max - min) * 0.15f).ToList();
            Vector3 high = top.Aggregate(Vector3.zero, (a, p) => a + p) / top.Count - all;
            high.y = 0f;
            return high.sqrMagnitude < 0.0001f ? Vector3.forward : high.normalized;
        }

        private static void FitFootprint(GameObject go, Vector2 size)
        {
            if (go == null) return;
            Bounds b = GetBounds(go);
            if (b.size.x < 0.01f || b.size.z < 0.01f) return;
            Vector3 bottomCentre = new Vector3(b.center.x, b.min.y, b.center.z);
            Vector3 s = go.transform.localScale;
            go.transform.localScale = new Vector3(s.x * size.x / b.size.x, s.y, s.z * size.y / b.size.z);
            Bounds after = GetBounds(go);
            go.transform.position += bottomCentre - new Vector3(after.center.x, after.min.y, after.center.z);
        }

        private static Vector3 Measure(string name, float yaw = 0f)
        {
            GameObject go = Spawn(name, null, yaw, false);
            if (go == null) return Vector3.zero;
            Vector3 size = GetBounds(go).size;
            Object.DestroyImmediate(go);
            return size;
        }

        private static Bounds GetBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>()
                .Where(r => !(r is ParticleSystemRenderer)).ToArray();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static GameObject Spawn(string name, Transform parent, float yaw = 0f, bool count = true)
        {
            if (!_prefabs.TryGetValue(name, out GameObject prefab))
            {
                prefab = _paths.TryGetValue(name, out string path) ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
                _prefabs[name] = prefab;
            }

            if (prefab == null)
            {
                _missing.Add(name);
                return null;
            }

            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;
            if (count) _count++;
            return go;
        }

        private static void IndexPrefabs()
        {
            _paths = new Dictionary<string, string>();
            _prefabs = new Dictionary<string, GameObject>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PREFABS }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string name = Path.GetFileNameWithoutExtension(path);
                if (!_paths.ContainsKey(name)) _paths[name] = path;
            }
        }

        // ---------- Scene setup ----------

        private static Transform Group(string name) => new GameObject(name).transform;

        private static Transform Child(Transform parent, string name)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static void MarkStatic(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                    StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
        }

        private static void SetUpLighting()
        {
            Transform lights = Group("Lights");

            GameObject sun = new GameObject("Sun");
            sun.transform.SetParent(lights, false);
            sun.transform.rotation = Quaternion.Euler(48f, 215f, 0f);
            Light key = sun.AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = new Color(1f, 0.95f, 0.86f);
            key.intensity = 1.25f;
            key.shadows = LightShadows.Soft;
            RenderSettings.sun = key;

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(lights, false);
            fill.transform.rotation = Quaternion.Euler(30f, 40f, 0f);
            Light fillLight = fill.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(0.72f, 0.82f, 1f);
            fillLight.intensity = 0.35f;
            fillLight.shadows = LightShadows.None;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.56f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.3f, 0.28f);

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VOLUME_PROFILE);
            if (profile != null)
            {
                GameObject volumeGo = new GameObject("Global Volume");
                Volume volume = volumeGo.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.sharedProfile = profile;
            }
        }

        private static void SetUpCamera()
        {
            GameObject go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.position = new Vector3(44f, 46f, -40f);
            go.transform.LookAt(new Vector3(0f, 0f, 2f));
            UnityEngine.Camera camera = go.AddComponent<UnityEngine.Camera>();
            camera.fieldOfView = 45f;
            camera.farClipPlane = 400f;
            go.AddComponent<AudioListener>();
            if (!go.TryGetComponent(out UniversalAdditionalCameraData data)) data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
        }
    }
}
