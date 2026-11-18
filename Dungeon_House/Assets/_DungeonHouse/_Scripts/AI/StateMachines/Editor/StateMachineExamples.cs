// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): example machines built in the scene (a door and an alarm).
using DemonIncursion.BehaviorTrees;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.StateMachines.EditorTools
{
    public static class StateMachineExamples
    {
        private const string MenuRoot = "Tools/Demon Incursion/AI/State Machines/";

        // ------------------------------------------------------------------
        // Door: opens when a character walks up, waits until nobody is in the way, closes.
        //
        //   ★ Closed ──OPEN──▶ Opening ──FINISHED──▶ Open ──FINISHED──▶ Wait Until Clear ──CLOSE──▶ Closing
        //       ▲                  ▲                                                                   │
        //       └──────CLOSED──────┴───────────────────────────OPEN (someone stepped in) ──────────────┘
        // ------------------------------------------------------------------

        [MenuItem(MenuRoot + "Create Example Door", false, 80)]
        public static void CreateDoor()
        {
            Vector3 at = SpawnPoint();

            var root = new GameObject("Example Door");
            root.transform.position = at;
            var zone = root.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.center = new Vector3(0f, 1.5f, 0f);
            zone.size = new Vector3(4f, 3f, 5f);

            CreateBlock("Post L", root.transform, new Vector3(-1.25f, 1.5f, 0f), new Vector3(0.5f, 3f, 0.5f));
            CreateBlock("Post R", root.transform, new Vector3(1.25f, 1.5f, 0f), new Vector3(0.5f, 3f, 0.5f));
            CreateBlock("Lintel", root.transform, new Vector3(0f, 3.75f, 0f), new Vector3(3f, 1.5f, 0.5f));
            GameObject panel = CreateBlock("Door Panel", root.transform, new Vector3(0f, 1.5f, 0f), new Vector3(2f, 3f, 0.2f));

            var closedPos = new Vector3(0f, 1.5f, 0f);
            var openPos = new Vector3(0f, 4.4f, 0f);

            var fsm = root.AddComponent<StateMachineRunner>();
            fsm.FsmName = "Door";
            FsmGraph g = fsm.Graph;
            g.description = "Opens when a character walks up, stays open until the doorway is clear, then closes. Reopens if someone steps in while it closes.";

            FsmState closed = g.AddState("Closed", new Vector2(0f, 0f));
            FsmState opening = g.AddState("Opening", new Vector2(260f, 0f));
            FsmState open = g.AddState("Open", new Vector2(520f, 0f));
            FsmState waitClear = g.AddState("Wait Until Clear", new Vector2(520f, 160f));
            FsmState closing = g.AddState("Closing", new Vector2(260f, 160f));

            closed.Add(new TriggerEvent { filter = ColliderFilter.Characters, enterEvent = "OPEN" });
            closed.On("OPEN", opening);

            opening.Add(new MoveTo { target = panel, relative = false, position = openPos, time = 0.8f, ease = Ease.EaseOut });
            opening.On(FsmEvents.Finished, open);

            open.Add(new Wait { time = 1.5f });
            open.On(FsmEvents.Finished, waitClear);

            var clearCheck = waitClear.Add(new OverlapCheck { radius = 2.5f, filter = ColliderFilter.Characters, notFoundEvent = "CLOSE" });
            clearCheck.Mode = UpdateMode.EveryFrame;
            waitClear.On("CLOSE", closing);

            closing.Add(new MoveTo { target = panel, relative = false, position = closedPos, time = 1.2f, ease = Ease.EaseInOut, finishEvent = "CLOSED" });
            closing.Add(new TriggerEvent { filter = ColliderFilter.Characters, enterEvent = "OPEN" });
            closing.On("CLOSED", closed);
            closing.On("OPEN", opening);

            g.AddEvent("OPEN");
            g.AddEvent("CLOSE");
            g.AddEvent("CLOSED");

            Finish(root, "Door");
        }

        // ------------------------------------------------------------------
        // Alarm: a pressure pad. Stepping on it rings the alarm: a global ALARM event (every state machine
        // and every behavior tree hears it), a noise AI come to investigate, and a flashing light.
        // ------------------------------------------------------------------

        [MenuItem(MenuRoot + "Create Example Alarm", false, 81)]
        public static void CreateAlarm()
        {
            Vector3 at = SpawnPoint();

            var root = new GameObject("Example Alarm");
            root.transform.position = at;

            GameObject pad = CreateBlock("Pressure Pad", root.transform, new Vector3(0f, 0.05f, 0f), new Vector3(1.5f, 0.1f, 1.5f));
            var padTrigger = pad.AddComponent<BoxCollider>();
            padTrigger.isTrigger = true;
            padTrigger.center = new Vector3(0f, 10f, 0f); // in pad space: scaled 0.1 high → 1 m above the pad
            padTrigger.size = new Vector3(1f, 20f, 1f);

            // --- The pad's machine ---
            var padFsm = pad.AddComponent<StateMachineRunner>();
            padFsm.FsmName = "Alarm";
            FsmGraph g = padFsm.Graph;
            g.description = "Step on the pad to ring the alarm for 5 seconds, then it resets.";

            FsmState idle = g.AddState("Idle", new Vector2(0f, 0f));
            FsmState ringing = g.AddState("Ringing", new Vector2(260f, 0f));
            FsmState cooldown = g.AddState("Cooldown", new Vector2(520f, 0f));

            idle.Add(new TriggerEvent { filter = ColliderFilter.Players, enterEvent = "PRESSED" });
            idle.On("PRESSED", ringing);

            ringing.Add(new Log { message = "ALARM!", type = LogType.Warning });
            ringing.Add(new SendEventAction { eventName = "ALARM", target = SendEventAction.Target.Everything });
            ringing.Add(new MakeNoise { radius = 30f });
            ringing.Add(new Wait { time = 5f });
            ringing.On(FsmEvents.Finished, cooldown);

            cooldown.Add(new SendEventAction { eventName = "ALARM OFF", target = SendEventAction.Target.Everything });
            cooldown.Add(new Wait { time = 2f });
            cooldown.On(FsmEvents.Finished, idle);

            g.AddEvent("PRESSED");

            // --- The flashing light: a second machine that only listens for the global events ---
            var lampObject = new GameObject("Alarm Light");
            lampObject.transform.SetParent(root.transform, false);
            lampObject.transform.localPosition = new Vector3(0f, 3f, 0f);
            var lamp = lampObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.15f, 0.1f);
            lamp.range = 12f;
            lamp.intensity = 6f;
            lamp.enabled = false;

            var lightFsm = lampObject.AddComponent<StateMachineRunner>();
            lightFsm.FsmName = "Alarm Light";
            FsmGraph l = lightFsm.Graph;
            l.description = "Flashes while the alarm rings (listens for the global ALARM / ALARM OFF events).";

            FsmState off = l.AddState("Off", new Vector2(0f, 0f));
            FsmState on = l.AddState("Flash On", new Vector2(260f, 0f));
            FsmState dark = l.AddState("Flash Off", new Vector2(260f, 160f));

            on.Add(new EnableComponent { component = lamp, enable = true, resetOnExit = true });
            on.Add(new Wait { time = 0.25f });
            on.On(FsmEvents.Finished, dark);

            dark.Add(new Wait { time = 0.25f });
            dark.On(FsmEvents.Finished, on);

            l.AddGlobalTransition("ALARM", on);
            l.AddGlobalTransition("ALARM OFF", off);

            Finish(root, "Alarm");
        }

        // ------------------------------------------------------------------
        // Teleporter: step on the pad, a short shake, then you appear at the exit. A cooldown stops ping-pong.
        // ------------------------------------------------------------------

        [MenuItem(MenuRoot + "Create Example Teleporter", false, 82)]
        public static void CreateTeleporter()
        {
            Vector3 at = SpawnPoint();

            var root = new GameObject("Example Teleporter");
            root.transform.position = at;

            GameObject pad = CreateBlock("Teleport Pad", root.transform, new Vector3(0f, 0.05f, 0f), new Vector3(1.5f, 0.1f, 1.5f));
            var padTrigger = pad.AddComponent<BoxCollider>();
            padTrigger.isTrigger = true;
            padTrigger.center = new Vector3(0f, 10f, 0f);
            padTrigger.size = new Vector3(1f, 20f, 1f);

            var exit = new GameObject("Teleport Exit");
            exit.transform.SetParent(root.transform, false);
            exit.transform.localPosition = new Vector3(8f, 0.1f, 0f);
            CreateBlock("Exit Marker", exit.transform, Vector3.zero, new Vector3(1.5f, 0.1f, 1.5f));

            var fsm = pad.AddComponent<StateMachineRunner>();
            fsm.FsmName = "Teleporter";
            FsmGraph g = fsm.Graph;
            g.description = "Step on the pad: it shakes, then sends you to the exit. 2 second cooldown.";

            FsmState ready = g.AddState("Ready", new Vector2(0f, 0f));
            FsmState charging = g.AddState("Charging", new Vector2(260f, 0f));
            FsmState cooldown = g.AddState("Cooldown", new Vector2(520f, 0f));

            // A variable remembers who stepped on (the "V" setting on Store Object / Character)
            g.AddVariable<SharedGameObject>("Traveller");
            ready.Add(new TriggerEvent { filter = ColliderFilter.Players, enterEvent = "STEPPED ON", storeObject = new SharedGameObject { Name = "Traveller", IsShared = true } });
            ready.On("STEPPED ON", charging);

            charging.Add(new Shake { target = pad, strength = 0.05f, time = 0.5f });
            var spin = charging.Add(new Rotate { degreesPerSecond = new Vector3(0f, 720f, 0f), target = pad });
            spin.Mode = UpdateMode.EveryFrame;
            charging.Add(new Wait { time = 0.5f, finishEvent = "GO" });
            charging.On("GO", cooldown);

            cooldown.Add(new TeleportCharacter { character = new SharedGameObject { Name = "Traveller", IsShared = true }, destination = exit });
            cooldown.Add(new SetRotation { target = pad, angles = Vector3.zero, space = Space3.Local });
            cooldown.Add(new Wait { time = 2f });
            cooldown.On(FsmEvents.Finished, ready);

            g.AddEvent("STEPPED ON");
            g.AddEvent("GO");

            Finish(root, "Teleporter");
        }

        // ------------------------------------------------------------------
        // Security room: shows sub-machines. When a player walks in, the "Alerted" state runs TWO sub-machines
        // side by side: a flashing light, and a 3 second countdown that ends with LOCKDOWN. Double-click
        // "Alerted" in the editor to go inside.
        // ------------------------------------------------------------------

        [MenuItem(MenuRoot + "Create Example Security Room (sub-machines)", false, 83)]
        public static void CreateSecurityRoom()
        {
            Vector3 at = SpawnPoint();

            var root = new GameObject("Example Security Room");
            root.transform.position = at;
            var zone = root.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.center = new Vector3(0f, 1.5f, 0f);
            zone.size = new Vector3(6f, 3f, 6f);
            CreateBlock("Floor Marker", root.transform, new Vector3(0f, 0.02f, 0f), new Vector3(6f, 0.04f, 6f));

            var lampObject = new GameObject("Warning Light");
            lampObject.transform.SetParent(root.transform, false);
            lampObject.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var lamp = lampObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.55f, 0.1f);
            lamp.range = 10f;
            lamp.intensity = 5f;
            lamp.enabled = false;

            var fsm = root.AddComponent<StateMachineRunner>();
            fsm.FsmName = "Security";
            FsmGraph g = fsm.Graph;
            g.description = "Walk in: Alerted runs two sub-machines at once (a flashing light and a countdown). The countdown finishes with LOCKDOWN.";

            FsmState idle = g.AddState("Idle", new Vector2(0f, 0f));
            FsmState alerted = g.AddState("Alerted", new Vector2(260f, 0f));
            FsmState lockdown = g.AddState("Lockdown", new Vector2(520f, 0f));
            alerted.colorIndex = 4;
            lockdown.colorIndex = 5;

            idle.Add(new TriggerEvent { filter = ColliderFilter.Players, enterEvent = "INTRUDER" });
            idle.On("INTRUDER", alerted);

            // Sub-machine 1: flasher (loops forever; stops when Alerted exits)
            var flasher = alerted.Add(new RunSubMachine { machineName = "Flasher" });
            FsmState on = flasher.subMachine.AddState("Light On", new Vector2(0f, 0f));
            FsmState off = flasher.subMachine.AddState("Light Off", new Vector2(260f, 0f));
            on.Add(new EnableComponent { component = lamp, enable = true, resetOnExit = true });
            on.Add(new Wait { time = 0.3f });
            on.On(FsmEvents.Finished, off);
            off.Add(new Wait { time = 0.3f });
            off.On(FsmEvents.Finished, on);

            // Sub-machine 2: countdown, then tells the parent LOCKDOWN
            var countdown = alerted.Add(new RunSubMachine { machineName = "Countdown" });
            FsmState counting = countdown.subMachine.AddState("Counting", new Vector2(0f, 0f));
            FsmState done = countdown.subMachine.AddState("Done", new Vector2(260f, 0f));
            counting.Add(new RepeatTimer { interval = 1f, repeat = 3, finishEvent = "DONE" });
            counting.On("DONE", done);
            countdown.subMachine.AddEvent("DONE");
            done.Add(new Log { message = "Countdown over!" });
            done.Add(new FinishMachine { eventToParent = "LOCKDOWN" });

            alerted.On("LOCKDOWN", lockdown);
            lockdown.Add(new Log { message = "LOCKDOWN: doors sealed for 3 seconds.", type = LogType.Warning });
            lockdown.Add(new Wait { time = 3f });
            lockdown.On(FsmEvents.Finished, idle);

            g.AddEvent("INTRUDER");
            g.AddEvent("LOCKDOWN");

            Finish(root, "Security Room");
        }

        // ---------- Helpers ----------

        private static GameObject CreateBlock(string name, Transform parent, Vector3 localPosition, Vector3 scale)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetParent(parent, false);
            block.transform.localPosition = localPosition;
            block.transform.localScale = scale;
            return block;
        }

        private static Vector3 SpawnPoint()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null)
                return Vector3.zero;

            Vector3 pivot = view.pivot;
            if (Physics.Raycast(pivot + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
                pivot = hit.point;
            else
                pivot.y = 0f;
            return new Vector3(Mathf.Round(pivot.x), pivot.y, Mathf.Round(pivot.z));
        }

        private static void Finish(GameObject root, string what)
        {
            Undo.RegisterCreatedObjectUndo(root, "Create Example " + what);
            Selection.activeGameObject = root;
            EditorUtility.SetDirty(root);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log($"[State Machine] Created '{root.name}'. Press Play and walk a character into it. Select it to watch the live state in the Inspector.", root);
        }
    }
}
