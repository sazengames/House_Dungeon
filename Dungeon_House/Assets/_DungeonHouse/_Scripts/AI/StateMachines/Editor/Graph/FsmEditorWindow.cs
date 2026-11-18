// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): the visual state machine editor (graph + side panel).
#pragma warning disable CS0618

using System;
using System.Collections.Generic;
using DemonIncursion.BehaviorTrees;
using DemonIncursion.BehaviorTrees.EditorTools;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.StateMachines.EditorTools
{
    /// <summary>
    /// The Demon Incursion State Machine editor: states and transitions on the left, the selected state's actions
    /// (and the machine's events, variables and settings) on the right. In Play mode the active state
    /// is highlighted and each transition lights up as it's taken.
    /// </summary>
    public class FsmEditorWindow : EditorWindow
    {
        private enum Tab { State, Events, Variables, Machine, Log }
        private static readonly string[] TabNames = { "State", "Events", "Variables", "Machine", "Log" };

        [SerializeField] private UnityEngine.Object _ownerRef;
        [SerializeField] private bool _followSelection = true;
        [SerializeField] private Tab _tab;
        [Tooltip("Which sub-machine is open: one \"stateId|actionIndex\" step per level.")]
        [SerializeField] private List<string> _subPath = new List<string>();
        [SerializeField] private bool _logTransitionsOnly;

        private FsmTarget _target;
        private FsmCanvas _canvas;
        private IMGUIContainer _panel;
        private Label _titleLabel;
        private Label _liveLabel;
        private Label _emptyLabel;
        private ToolbarButton _upButton;
        private VisualElement _banner;
        private Label _bannerLabel;
        private SerializedObject _so;
        private SerializedObject _fsmSo;
        private Vector2 _scroll;
        private readonly HashSet<FsmAction> _collapsed = new HashSet<FsmAction>();
        private readonly HashSet<FsmAction> _showComment = new HashSet<FsmAction>();
        private Action _pending;
        private string _newEvent = "";
        private double _nextLive;
        private StateMachineRunner _liveFsm;
        private static FsmAction _actionClipboard;

        // ---------- Opening ----------

        [MenuItem("Window/Demon Incursion/State Machine Editor")]
        [MenuItem("Tools/Demon Incursion/AI/State Machines/Open State Machine Editor", false, 60)]
        public static void OpenEmpty()
        {
            UnityEngine.Object owner = null;
            if (Selection.activeGameObject != null)
                owner = Selection.activeGameObject.GetComponent<StateMachineRunner>();
            if (owner == null)
                owner = Selection.activeObject as StateMachineTemplate;
            Open(owner);
        }

        /// <summary>Opens the editor on a StateMachineRunner or a State Machine Template.</summary>
        public static void Open(UnityEngine.Object owner)
        {
            var window = GetWindow<FsmEditorWindow>();
            window.titleContent = new GUIContent("State Machine", EditorGUIUtility.IconContent("d_AnimatorController Icon").image);
            window.minSize = new Vector2(640f, 360f);
            if (owner != null)
                window.SetOwner(owner);
            window.Show();
            window.Focus();
        }

        [OnOpenAsset]
        public static bool OnOpenAsset(EntityId entityId, int line)
        {
            var template = EditorUtility.EntityIdToObject(entityId) as StateMachineTemplate;
            if (template == null)
                return false;
            Open(template);
            return true;
        }

        // ---------- Lifecycle ----------

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            StateMachineRunner.BreakpointHit += OnBreakpointHit;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            StateMachineRunner.BreakpointHit -= OnBreakpointHit;
            WatchLive(null);
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.style.flexDirection = FlexDirection.Column;

            var toolbar = new Toolbar();
            _upButton = new ToolbarButton(GoUp) { text = "▲ Up", tooltip = "Back to the machine this sub-machine is in." };
            toolbar.Add(_upButton);

            _titleLabel = new Label();
            _titleLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            _titleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _titleLabel.style.marginLeft = 6;
            _titleLabel.style.marginRight = 8;
            _titleLabel.style.minWidth = 160;
            toolbar.Add(_titleLabel);

            toolbar.Add(new ToolbarButton(AddStateFromToolbar) { text = "Add State", tooltip = "Add a state in the middle of the view (or right-click the graph)." });
            toolbar.Add(new ToolbarButton(() => _canvas.FrameAll()) { text = "Frame All", tooltip = "Fit everything in view (A)" });
            toolbar.Add(new ToolbarButton(() => _canvas.AutoLayout()) { text = "Auto Layout", tooltip = "Arrange the states from the start state, left to right (Ctrl+L)" });
            toolbar.Add(new ToolbarButton(SelectOwner) { text = "Select Object", tooltip = "Select the object (or template) this machine belongs to." });

            var follow = new ToolbarToggle { text = "Follow Selection", value = _followSelection, tooltip = "Show the state machine of whatever object you select." };
            follow.RegisterValueChangedCallback(evt => _followSelection = evt.newValue);
            toolbar.Add(follow);

            toolbar.Add(new ToolbarSpacer { flex = true });
            _liveLabel = new Label();
            _liveLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            _liveLabel.style.marginRight = 6;
            toolbar.Add(_liveLabel);
            root.Add(toolbar);

            var split = new TwoPaneSplitView(1, 340f, TwoPaneSplitViewOrientation.Horizontal);
            split.style.flexGrow = 1;
            root.Add(split);

            var canvasHolder = new VisualElement();
            canvasHolder.style.flexGrow = 1;
            _canvas = new FsmCanvas();
            _canvas.SelectionChanged += OnCanvasSelection;
            _canvas.GraphChanged += () => _panel?.MarkDirtyRepaint();
            _canvas.OpenSubMachine += OpenSub;
            canvasHolder.Add(_canvas);

            // Breakpoint banner (top-center)
            _banner = new VisualElement();
            _banner.style.position = Position.Absolute;
            _banner.style.top = 8;
            _banner.style.left = new Length(50, LengthUnit.Percent);
            _banner.style.translate = new UnityEngine.UIElements.Translate(new Length(-50, LengthUnit.Percent), 0);
            _banner.style.flexDirection = FlexDirection.Row;
            _banner.style.alignItems = Align.Center;
            _banner.style.paddingLeft = 10;
            _banner.style.paddingRight = 4;
            _banner.style.paddingTop = _banner.style.paddingBottom = 3;
            _banner.style.backgroundColor = new Color(0.55f, 0.15f, 0.15f, 0.95f);
            FsmStateView.SetRadius(_banner, 5f);
            _banner.style.display = DisplayStyle.None;
            _bannerLabel = new Label();
            _bannerLabel.style.color = Color.white;
            _bannerLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _bannerLabel.style.marginRight = 8;
            _banner.Add(_bannerLabel);
            _banner.Add(new Button(() => EditorApplication.isPaused = false) { text = "Continue", tooltip = "Resume the game" });
            _banner.Add(new Button(EditorApplication.Step) { text = "Step", tooltip = "Advance one frame" });
            canvasHolder.Add(_banner);

            _emptyLabel = new Label { pickingMode = PickingMode.Ignore };
            _emptyLabel.style.position = Position.Absolute;
            _emptyLabel.style.left = 0;
            _emptyLabel.style.right = 0;
            _emptyLabel.style.top = new Length(42, LengthUnit.Percent);
            _emptyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _emptyLabel.style.fontSize = 13;
            _emptyLabel.style.color = new Color(1f, 1f, 1f, 0.4f);
            canvasHolder.Add(_emptyLabel);
            split.Add(canvasHolder);

            _panel = new IMGUIContainer(DrawPanel);
            _panel.style.flexGrow = 1;
            _panel.style.minWidth = 260;
            split.Add(_panel);

            if (_ownerRef == null && _followSelection)
                FollowSelection();
            ResolveTarget(true);
        }

        private void OnSelectionChange()
        {
            if (_followSelection && FollowSelection())
                ResolveTarget(false);
        }

        private bool FollowSelection()
        {
            UnityEngine.Object owner = null;
            if (Selection.activeGameObject != null)
                owner = Selection.activeGameObject.GetComponent<StateMachineRunner>();
            if (owner == null && Selection.activeObject is StateMachineTemplate template)
                owner = template;
            if (owner == null || owner == _ownerRef)
                return false;
            _ownerRef = owner;
            _subPath.Clear();
            return true;
        }

        public void SetOwner(UnityEngine.Object owner)
        {
            if (owner != _ownerRef)
                _subPath.Clear();
            _ownerRef = owner;
            ResolveTarget(false);
        }

        private void OnUndoRedo()
        {
            _so?.Update();
            _canvas?.Rebuild();
            _panel?.MarkDirtyRepaint();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            // Objects are recreated around Play mode; pick the selection again
            if (change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.EnteredEditMode)
            {
                if (_ownerRef == null && _followSelection)
                    FollowSelection();
                _target = null;
                ResolveTarget(false);
            }
        }

        /// <summary>Works out what to show (and switches to an object's running copy in Play mode).</summary>
        private void ResolveTarget(bool force)
        {
            if (_canvas == null)
                return;

            FsmTarget target = _ownerRef == null ? null
                : _ownerRef is StateMachineRunner fsm ? FsmTarget.From(fsm)
                : _ownerRef is StateMachineTemplate template ? FsmTarget.From(template) : null;

            // Walk down into the open sub-machine (drop the steps that no longer exist)
            if (target != null)
            {
                for (int i = 0; i < _subPath.Count; i++)
                {
                    string[] parts = _subPath[i].Split('|');
                    FsmTarget sub = parts.Length == 2 && int.TryParse(parts[1], out int actionIndex) ? FsmTarget.ForSub(target, parts[0], actionIndex) : null;
                    if (sub == null)
                    {
                        _subPath.RemoveRange(i, _subPath.Count - i);
                        break;
                    }

                    target = sub;
                }
            }

            if (!force && target != null && target.SameAs(_target))
                return;
            if (!force && target == null && _target == null)
                return;

            _target = target;
            _so = target != null ? new SerializedObject(target.Owner) : null;
            _fsmSo = target != null && target.Fsm != null ? new SerializedObject(target.Fsm) : null;
            _canvas.SetTarget(target);
            WatchLive(target?.Fsm);
            UpdateLabels();
            _panel?.MarkDirtyRepaint();
        }

        private void OnEditorUpdate()
        {
            if (_canvas == null)
                return;

            if (EditorApplication.timeSinceStartup < _nextLive)
                return;
            _nextLive = EditorApplication.timeSinceStartup + 0.1;

            // Template assigned / removed, object destroyed, Play mode copy created...
            ResolveTarget(false);
            if (_target != null && _target.Owner == null)
            {
                _target = null;
                _canvas.SetTarget(null);
            }

            if (Application.isPlaying && _target?.Fsm != null)
            {
                StateMachineRunner fsm = _target.Fsm;
                FsmState current = fsm.IsRunning ? fsm.CurrentState : null;
                float progress = 0f;
                if (current != null)
                    foreach (FsmAction action in current.actions)
                        if (action != null && action.IsStarted && !action.IsFinished)
                            progress = Mathf.Max(progress, action.Progress);

                _canvas.SetActiveState(current?.Id, progress);
                _panel?.MarkDirtyRepaint();
            }

            UpdateLabels();
        }

        private void WatchLive(StateMachineRunner fsm)
        {
            if (_liveFsm == fsm)
                return;
            if (_liveFsm != null)
                _liveFsm.StateChanged -= OnLiveStateChanged;
            _liveFsm = fsm;
            if (_liveFsm != null)
                _liveFsm.StateChanged += OnLiveStateChanged;
        }

        private void OnLiveStateChanged(StateMachineRunner fsm, FsmState from, FsmState to)
        {
            if (_canvas == null || fsm != _liveFsm)
                return;
            _canvas.FlashTransition(from, fsm.LastEvent.Name);
            _canvas.SetActiveState(to?.Id, 0f);
        }

        private void UpdateLabels()
        {
            if (_titleLabel == null)
                return;

            _titleLabel.text = _target != null ? _target.Breadcrumb : "No state machine selected";
            _upButton.style.display = _target != null && _target.IsSub ? DisplayStyle.Flex : DisplayStyle.None;
            if (_banner != null && !EditorApplication.isPaused)
                _banner.style.display = DisplayStyle.None;

            if (_target == null)
                _emptyLabel.text = "Select an object with a State Machine (or a State Machine Template).";
            else if (_target.Graph.states.Count == 0)
                _emptyLabel.text = "Right-click to add your first state.";
            else
                _emptyLabel.text = "";

            if (Application.isPlaying && _target?.Fsm != null)
            {
                StateMachineRunner fsm = _target.Fsm;
                _liveLabel.text = fsm.IsRunning ? $"● {fsm.CurrentStateName}   {fsm.TimeInState:0.0} s" : "■ not running";
                _liveLabel.style.color = fsm.IsRunning ? FsmStateView.ActiveColor : new Color(1f, 1f, 1f, 0.5f);
            }
            else
            {
                _liveLabel.text = "";
            }
        }

        private void OnCanvasSelection()
        {
            if (_canvas.SelectedStates.Count > 0 && _tab != Tab.State)
                _tab = Tab.State;
            _panel?.MarkDirtyRepaint();
        }

        private void OpenSub(FsmState state, int actionIndex)
        {
            if (_target == null || state == null)
                return;
            _subPath.Add($"{state.Id}|{actionIndex}");
            _tab = Tab.State;
            ResolveTarget(true);
        }

        private void GoUp()
        {
            if (_subPath.Count == 0)
                return;
            _subPath.RemoveAt(_subPath.Count - 1);
            ResolveTarget(true);
        }

        private void OnBreakpointHit(StateMachineRunner fsm, FsmState state)
        {
            if (_banner == null || fsm == null)
                return;

            _bannerLabel.text = $"Breakpoint: '{fsm.gameObject.name}' entered '{state.name}'";
            _banner.style.display = DisplayStyle.Flex;

            // Show the machine that hit it (top-level machines only; sub-machines are opened from their parent)
            if (!fsm.IsSubMachine && (_target == null || _target.Fsm != fsm))
                SetOwner(fsm);
            _canvas.SetActiveState(state.Id, 0f);
            Focus();
        }

        private void AddStateFromToolbar()
        {
            if (_target == null)
                return;
            FsmState state = FsmEditorUtility.AddState(_target, _canvas.ViewCenterContent());
            _canvas.Rebuild();
            _canvas.Select(state);
            _canvas.schedule.Execute(() => _canvas.BeginRename(state)).ExecuteLater(30);
        }

        private void SelectOwner()
        {
            if (_target == null)
                return;
            UnityEngine.Object obj = _target.Fsm != null ? _target.Fsm.gameObject : _target.Owner;
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
        }

        // ======================================================================
        // Side panel
        // ======================================================================

        private void DrawPanel()
        {
            if (_target == null || !_target.IsValid)
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox("Select a GameObject with a State Machine component, or a State Machine Template asset.", MessageType.Info);
                if (Selection.activeGameObject != null && GUILayout.Button($"Add a State Machine to '{Selection.activeGameObject.name}'"))
                {
                    var fsm = Undo.AddComponent<StateMachineRunner>(Selection.activeGameObject);
                    SetOwner(fsm);
                }

                return;
            }

            if (_so == null || _so.targetObject != _target.Owner)
                _so = new SerializedObject(_target.Owner);
            _so.Update();

            EditorGUILayout.Space(2);
            _tab = (Tab)GUILayout.Toolbar((int)_tab, TabNames);

            if (Application.isPlaying && (_target.Owner is Component || _target.IsRunningCopy))
                EditorGUILayout.HelpBox("Play mode: you're editing the running machine. Changes are lost when you stop.", MessageType.None);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            switch (_tab)
            {
                case Tab.State: DrawStateTab(); break;
                case Tab.Events: DrawEventsTab(); break;
                case Tab.Variables: DrawVariablesTab(); break;
                case Tab.Machine: DrawMachineTab(); break;
                case Tab.Log: DrawLogTab(); break;
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.EndScrollView();

            if (_so.ApplyModifiedProperties())
                _canvas.RefreshNodes();

            // Run deferred edits after this GUI pass: changing the data between IMGUI's layout and repaint
            // passes gives "Getting control N's position in a group with only N controls"
            if (_pending != null && !_pendingScheduled)
            {
                _pendingScheduled = true;
                EditorApplication.delayCall += RunPending;
            }
        }

        private bool _pendingScheduled;

        private void RunPending()
        {
            _pendingScheduled = false;
            if (_pending == null || _target == null || !_target.IsValid)
            {
                _pending = null;
                return;
            }

            Action action = _pending;
            _pending = null;
            action();
            FsmEditorUtility.Changed(_target);
            _so?.Update();
            _canvas?.RefreshNodes();
            _panel?.MarkDirtyRepaint();
        }

        /// <summary>Runs a direct edit after this GUI pass (so it never fights the serialized fields being drawn).</summary>
        private void Later(string undoName, Action edit)
        {
            _pending += () =>
            {
                FsmEditorUtility.Record(_target, undoName);
                edit();
            };
            _panel?.MarkDirtyRepaint();
        }

        private string GraphPath => _target.GraphPath;

        // ---------- State tab ----------

        private void DrawStateTab()
        {
            List<FsmState> selected = _canvas.SelectedStates;
            FsmGraph graph = _target.Graph;

            if (selected.Count == 0)
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Click a state on the graph to edit its actions and transitions.", EditorStyles.wordWrappedLabel);
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("How it works", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(
                    "• One state is active at a time. Its actions run (top to bottom).\n" +
                    "• Events move the machine to another state, following the state's transitions.\n" +
                    "• FINISHED is sent when every action in the state is done.\n" +
                    "• Global transitions jump from any state when their event arrives.\n" +
                    "• Right-click a state to add transitions; drag an event onto a state to connect it.",
                    EditorStyles.wordWrappedMiniLabel);
                return;
            }

            if (selected.Count > 1)
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField($"{selected.Count} states selected", EditorStyles.boldLabel);
                int color = EditorGUILayout.Popup("Color", selected[0].colorIndex, FsmEditorUtility.StateColorNames);
                if (color != selected[0].colorIndex)
                    Later("State Color", () => { foreach (FsmState s in selected) s.colorIndex = color; });
                if (GUILayout.Button("Delete States"))
                    EditorApplication.delayCall += () => _canvas.DeleteSelection();
                return;
            }

            FsmState state = selected[0];
            int index = graph.states.IndexOf(state);
            SerializedProperty stateProperty = _so.FindProperty($"{GraphPath}.states.Array.data[{index}]");
            if (stateProperty == null)
                return;

            bool active = Application.isPlaying && _target.Fsm != null && _target.Fsm.CurrentState == state;

            // --- Header ---
            EditorGUILayout.Space(4);
            Rect band = EditorGUILayout.GetControlRect(false, 4f);
            EditorGUI.DrawRect(band, FsmEditorUtility.ColorOf(state));

            EditorGUILayout.PropertyField(stateProperty.FindPropertyRelative("name"), new GUIContent("State"));

            using (new EditorGUILayout.HorizontalScope())
            {
                SerializedProperty colorProperty = stateProperty.FindPropertyRelative("colorIndex");
                colorProperty.intValue = EditorGUILayout.Popup("Color", colorProperty.intValue, FsmEditorUtility.StateColorNames);

                if (graph.startState == state.Id)
                    GUILayout.Label("★ Start", EditorStyles.boldLabel, GUILayout.Width(56));
                else if (GUILayout.Button("Set as Start", EditorStyles.miniButton, GUILayout.Width(80)))
                    Later("Set Start State", () => graph.startState = state.Id);
            }

            EditorGUILayout.PropertyField(stateProperty.FindPropertyRelative("sequence"), new GUIContent("Run In Sequence", "Run actions one at a time, in order, instead of all together."));
            EditorGUILayout.PropertyField(stateProperty.FindPropertyRelative("comment"), new GUIContent("Comment"));

            if (active)
            {
                var style = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = FsmStateView.ActiveColor } };
                EditorGUILayout.LabelField($"● Active for {_target.Fsm.TimeInState:0.0} s", style);
            }

            // --- Actions ---
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Actions", EditorStyles.boldLabel);
            SerializedProperty actions = stateProperty.FindPropertyRelative("actions");
            if (actions.arraySize == 0)
                EditorGUILayout.LabelField("No actions: this state just waits for an event.", EditorStyles.wordWrappedMiniLabel);

            for (int j = 0; j < actions.arraySize; j++)
                DrawAction(state, j, actions.GetArrayElementAtIndex(j), active);

            Rect addRect = GUILayoutUtility.GetRect(new GUIContent("+ Add Action"), GUI.skin.button, GUILayout.Height(24));
            if (GUI.Button(addRect, "+ Add Action"))
            {
                ActionSearchDropdown.Show(addRect, type =>
                {
                    FsmEditorUtility.Record(_target, "Add Action");
                    state.actions.Add((FsmAction)Activator.CreateInstance(type));
                    FsmEditorUtility.Changed(_target);
                    _so.Update();
                    _canvas.RefreshNodes();
                    _panel.MarkDirtyRepaint();
                });
            }

            // --- Transitions ---
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Transitions", EditorStyles.boldLabel);
            if (state.transitions.Count == 0)
                EditorGUILayout.LabelField("No transitions: nothing can leave this state (except global transitions).", EditorStyles.wordWrappedMiniLabel);

            for (int i = 0; i < state.transitions.Count; i++)
            {
                FsmTransition transition = state.transitions[i];
                if (transition == null)
                    continue;

                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect eventRect = GUILayoutUtility.GetRect(new GUIContent(transition.eventName), EditorStyles.popup, GUILayout.MinWidth(90));
                    if (EditorGUI.DropdownButton(eventRect, new GUIContent(transition.eventName), FocusType.Passive))
                        ShowEventMenu(transition.eventName, name => Later("Change Transition Event", () =>
                        {
                            graph.AddEvent(name);
                            transition.eventName = name;
                        }));

                    GUILayout.Label("→", GUILayout.Width(16));
                    DrawStatePopup(transition.targetState, id => Later("Connect Transition", () => transition.targetState = id));

                    if (GUILayout.Button("✕", GUILayout.Width(22)))
                    {
                        int removeAt = i;
                        Later("Delete Transition", () => state.transitions.RemoveAt(removeAt));
                    }
                }
            }

            if (GUILayout.Button("+ Add Transition"))
                ShowEventMenu(null, name => Later("Add Transition", () =>
                {
                    graph.AddEvent(name);
                    state.transitions.Add(new FsmTransition(name, ""));
                }), state);
        }

        private void DrawAction(FsmState state, int index, SerializedProperty property, bool stateActive)
        {
            var action = property.managedReferenceValue as FsmAction;
            if (action == null)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("Missing action (its script was renamed or deleted)", EditorStyles.wordWrappedMiniLabel);
                    if (GUILayout.Button("Remove", GUILayout.Width(60)))
                        Later("Remove Action", () => state.actions.RemoveAt(index));
                }

                return;
            }

            Type type = action.GetType();
            bool expanded = !_collapsed.Contains(action);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect foldRect = GUILayoutUtility.GetRect(12f, EditorGUIUtility.singleLineHeight, GUILayout.Width(12f));
                bool newExpanded = EditorGUI.Foldout(foldRect, expanded, GUIContent.none, true);
                if (newExpanded != expanded)
                {
                    if (newExpanded) _collapsed.Remove(action);
                    else _collapsed.Add(action);
                }

                SerializedProperty enabled = property.FindPropertyRelative("_enabled");
                if (enabled != null)
                    enabled.boolValue = EditorGUILayout.Toggle(enabled.boolValue, GUILayout.Width(16));

                var nameStyle = new GUIStyle(EditorStyles.boldLabel);
                if (enabled != null && !enabled.boolValue)
                    nameStyle.normal.textColor = new Color(0.6f, 0.6f, 0.6f);
                GUILayout.Label(new GUIContent(FsmEditorUtility.ActionName(type), FsmEditorUtility.ActionDescription(type)), nameStyle);
                GUILayout.FlexibleSpace();

                if (stateActive && action.IsStarted)
                {
                    var markStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = action.IsFinished ? new Color(0.6f, 0.6f, 0.6f) : FsmStateView.ActiveColor } };
                    GUILayout.Label(action.IsFinished ? "done" : action.Progress > 0f ? $"{action.Progress * 100f:0}%" : "running", markStyle);
                }

                List<UpdateMode> modes = FsmEditorUtility.SupportedModes(action);
                if (modes.Count > 1)
                {
                    int current = Mathf.Max(0, modes.IndexOf(action.Mode));
                    var labels = new string[modes.Count];
                    for (int m = 0; m < modes.Count; m++)
                        labels[m] = ObjectNames.NicifyVariableName(modes[m].ToString());
                    int picked = EditorGUILayout.Popup(current, labels, GUILayout.Width(92));
                    if (picked != current)
                    {
                        SerializedProperty mode = property.FindPropertyRelative("_updateMode");
                        SerializedProperty modeSet = property.FindPropertyRelative("_modeSet");
                        if (mode != null && modeSet != null)
                        {
                            mode.enumValueIndex = (int)modes[picked];
                            modeSet.boolValue = true;
                        }
                    }
                }
                else if (modes.Count == 1 && modes[0] != UpdateMode.Once)
                {
                    GUILayout.Label(ObjectNames.NicifyVariableName(modes[0].ToString()), EditorStyles.miniLabel);
                }

                if (GUILayout.Button("⋮", EditorStyles.miniButton, GUILayout.Width(20)))
                    ShowActionMenu(state, index, action);
            }

            if (action is RunSubMachine run)
            {
                if (run.source == RunSubMachine.Source.Inline)
                {
                    int captured = index;
                    if (GUILayout.Button($"Open '{run.machineName}'  ▸", GUILayout.Height(22)))
                        EditorApplication.delayCall += () => OpenSub(state, captured);
                }
                else if (run.template != null && GUILayout.Button($"Open template '{run.template.name}'  ▸", GUILayout.Height(22)))
                {
                    StateMachineTemplate t = run.template;
                    EditorApplication.delayCall += () => SetOwner(t);
                }
            }

            if (expanded)
            {
                string description = FsmEditorUtility.ActionDescription(type);
                if (!string.IsNullOrEmpty(description))
                    EditorGUILayout.LabelField(description, EditorStyles.wordWrappedMiniLabel);

                SerializedProperty comment = property.FindPropertyRelative("_comment");
                if (comment != null && (_showComment.Contains(action) || !string.IsNullOrEmpty(comment.stringValue)))
                    comment.stringValue = EditorGUILayout.TextField("Comment", comment.stringValue);

                SerializedProperty enabled = property.FindPropertyRelative("_enabled");
                EditorGUI.BeginDisabledGroup(enabled != null && !enabled.boolValue);
                TaskSettingsGUI.DrawTaskSettings(_so, property);
                EditorGUI.EndDisabledGroup();
            }
            else
            {
                string summary = SafeSummary(action);
                if (!string.IsNullOrEmpty(summary))
                    EditorGUILayout.LabelField(summary, EditorStyles.miniLabel);
            }

            EditorGUILayout.EndVertical();
        }

        private static string SafeSummary(FsmAction action)
        {
            try { return action.GetSummary(); }
            catch { return ""; }
        }

        private void ShowActionMenu(FsmState state, int index, FsmAction action)
        {
            var menu = new GenericMenu();
            if (index > 0)
                menu.AddItem(new GUIContent("Move Up"), false, () => Later("Move Action", () => Swap(state.actions, index, index - 1)));
            else
                menu.AddDisabledItem(new GUIContent("Move Up"));
            if (index < state.actions.Count - 1)
                menu.AddItem(new GUIContent("Move Down"), false, () => Later("Move Action", () => Swap(state.actions, index, index + 1)));
            else
                menu.AddDisabledItem(new GUIContent("Move Down"));

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Duplicate"), false, () => Later("Duplicate Action", () =>
            {
                FsmAction copy = FsmEditorUtility.CloneAction(action);
                if (copy != null)
                    state.actions.Insert(index + 1, copy);
            }));
            menu.AddItem(new GUIContent("Copy"), false, () => _actionClipboard = FsmEditorUtility.CloneAction(action));
            if (_actionClipboard != null)
                menu.AddItem(new GUIContent("Paste Below"), false, () => Later("Paste Action", () =>
                {
                    FsmAction copy = FsmEditorUtility.CloneAction(_actionClipboard);
                    if (copy != null)
                        state.actions.Insert(index + 1, copy);
                }));
            else
                menu.AddDisabledItem(new GUIContent("Paste Below"));

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Comment"), _showComment.Contains(action), () =>
            {
                if (!_showComment.Add(action))
                    _showComment.Remove(action);
                _panel.MarkDirtyRepaint();
            });
            menu.AddItem(new GUIContent("Reset Settings"), false, () => Later("Reset Action", () =>
                state.actions[index] = (FsmAction)Activator.CreateInstance(action.GetType())));
            menu.AddItem(new GUIContent("Edit Script"), false, () => OpenScript(action.GetType()));
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Remove"), false, () => Later("Remove Action", () => state.actions.RemoveAt(index)));
            menu.ShowAsContext();
        }

        private static void Swap<T>(List<T> list, int a, int b) => (list[a], list[b]) = (list[b], list[a]);

        private static void OpenScript(Type type)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("StateMachines") && !path.EndsWith(type.Name + ".cs"))
                    continue;

                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                string text = script != null ? script.text : "";
                int line = text.IndexOf("class " + type.Name + " ", StringComparison.Ordinal);
                if (line < 0)
                    line = text.IndexOf("class " + type.Name + "\n", StringComparison.Ordinal);
                if (line < 0)
                    continue;

                int lineNumber = 1;
                for (int i = 0; i < line; i++)
                    if (text[i] == '\n')
                        lineNumber++;
                AssetDatabase.OpenAsset(script, lineNumber);
                return;
            }

            Debug.LogWarning($"[State Machine] Couldn't find the script for {type.Name}.");
        }

        // ---------- Popups ----------

        /// <summary>A menu of events (with "New Event..." which asks for a name on the graph).</summary>
        private void ShowEventMenu(string current, Action<string> picked, FsmState excludeExisting = null)
        {
            var menu = new GenericMenu();
            foreach (string e in FsmEditorUtility.AllEvents(_target.Graph))
            {
                string eventName = e;
                bool exists = excludeExisting != null && excludeExisting.FindTransition(eventName) != null;
                if (exists)
                    menu.AddDisabledItem(new GUIContent(eventName.Replace('/', '∕')));
                else
                    menu.AddItem(new GUIContent(eventName.Replace('/', '∕')), eventName == current, () => picked(eventName));
            }

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("New Event..."), false, () =>
                _canvas.Prompt("New event name (e.g. OPEN, ALARM)", "", new Vector2(20f, 20f), value =>
                {
                    value = (value ?? "").Trim();
                    if (value.Length == 0)
                        return;
                    picked(value);
                    _panel.MarkDirtyRepaint();
                }));
            menu.ShowAsContext();
        }

        private void DrawStatePopup(string currentId, Action<string> picked)
        {
            FsmGraph graph = _target.Graph;
            var names = new List<string> { "(nothing)" };
            var ids = new List<string> { "" };
            foreach (FsmState s in graph.states)
            {
                if (s == null)
                    continue;
                names.Add(s.name.Replace('/', '∕'));
                ids.Add(s.Id);
            }

            int index = Mathf.Max(0, ids.IndexOf(currentId ?? ""));
            int chosen = EditorGUILayout.Popup(index, names.ToArray());
            if (chosen != index)
                picked(ids[chosen]);
        }

        // ---------- Events tab ----------

        private void DrawEventsTab()
        {
            FsmGraph graph = _target.Graph;
            bool live = Application.isPlaying && _target.Fsm != null && _target.Fsm.IsRunning;

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Events move the machine from state to state. Actions send them (Send Event, Trigger Event...), other machines and behavior trees send them, and scripts can call SendEvent(\"NAME\").", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(4);

            foreach (string e in FsmEditorUtility.AllEvents(graph, false))
            {
                if (e == FsmEvents.Finished)
                    continue;

                string eventName = e;
                using (new EditorGUILayout.HorizontalScope())
                {
                    string renamed = EditorGUILayout.DelayedTextField(eventName);
                    if (renamed != eventName && !string.IsNullOrEmpty(renamed))
                    {
                        _pending += () => FsmEditorUtility.RenameEvent(_target, eventName, renamed);
                        _panel.MarkDirtyRepaint();
                    }

                    int uses = FsmEditorUtility.CountUses(graph, eventName);
                    GUILayout.Label(uses == 0 ? "unused" : uses == 1 ? "1 use" : $"{uses} uses", EditorStyles.miniLabel, GUILayout.Width(50));

                    if (live && GUILayout.Button("Send", EditorStyles.miniButton, GUILayout.Width(42)))
                        _target.Fsm.SendEvent(eventName);

                    if (GUILayout.Button("✕", GUILayout.Width(22)))
                    {
                        if (uses == 0 || EditorUtility.DisplayDialog("Delete Event",
                                $"'{eventName}' is still used {uses} time(s). Delete it from the list anyway? (Transitions using it are kept.)", "Delete", "Cancel"))
                            Later("Delete Event", () => graph.events.Remove(eventName));
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _newEvent = EditorGUILayout.TextField(_newEvent);
                if (GUILayout.Button("Add Event", GUILayout.Width(80)) && !string.IsNullOrWhiteSpace(_newEvent))
                {
                    string name = _newEvent.Trim();
                    _newEvent = "";
                    GUI.FocusControl(null);
                    Later("Add Event", () => graph.AddEvent(name));
                }
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Built-in events", EditorStyles.boldLabel);
            DrawBuiltIn(FsmEvents.Finished, "Sent when every action in the active state is done.", live);
            DrawBuiltIn(FsmEvents.TriggerEnter, "Something entered a trigger collider on this object.", live);
            DrawBuiltIn(FsmEvents.TriggerExit, "Something left a trigger collider on this object.", live);
            DrawBuiltIn(FsmEvents.CollisionEnter, "Something hit this object.", live);
            DrawBuiltIn(FsmEvents.CollisionExit, "Something stopped touching this object.", live);
        }

        private void DrawBuiltIn(string eventName, string tooltip, bool live)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(eventName, tooltip), EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (live && GUILayout.Button("Send", EditorStyles.miniButton, GUILayout.Width(42)))
                    _target.Fsm.SendEvent(eventName);
            }
        }

        // ---------- Variables tab ----------

        private void DrawVariablesTab()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Variables let actions share values (a counter, a target, a speed). On an action setting, click the small V button to use one.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(4);
            FsmGraph graph = _target.Graph;
            TaskSettingsGUI.DrawVariables(_so, GraphPath + ".variables", name => graph.FindVariable(name) != null);

            if (Application.isPlaying && _target.Fsm != null)
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Live values", EditorStyles.boldLabel);
                foreach (SharedVariable variable in graph.variables)
                    if (variable != null)
                        EditorGUILayout.LabelField(variable.Name, variable.ToString());
            }
        }

        // ---------- Machine tab ----------

        private void DrawMachineTab()
        {
            FsmGraph graph = _target.Graph;
            StateMachineRunner fsm = _target.Fsm;
            EditorGUILayout.Space(4);

            if (_target.IsSub)
            {
                EditorGUILayout.LabelField($"Sub-machine '{_target.SubAction.machineName}'", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("It runs while its parent state is active. Its actions can use the parent machine's variables. " +
                                           "Use Finish Machine to end it, and Send Event (target Parent) to talk to the parent.", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.Space(6);
            }
            else if (fsm != null)
            {
                if (_fsmSo == null || _fsmSo.targetObject != fsm)
                    _fsmSo = new SerializedObject(fsm);
                _fsmSo.Update();
                EditorGUILayout.PropertyField(_fsmSo.FindProperty("_fsmName"), new GUIContent("Machine Name"));
                EditorGUILayout.PropertyField(_fsmSo.FindProperty("_template"), new GUIContent("Template"));
                EditorGUILayout.PropertyField(_fsmSo.FindProperty("_startOnStart"));
                EditorGUILayout.PropertyField(_fsmSo.FindProperty("_restartOnEnable"));
                EditorGUILayout.PropertyField(_fsmSo.FindProperty("_logChanges"));
                if (fsm.Template != null)
                    DrawVariableOverrides(fsm);
                if (_fsmSo.ApplyModifiedProperties())
                    ResolveTarget(false);
                EditorGUILayout.Space(6);
            }

            EditorGUILayout.PropertyField(_so.FindProperty(GraphPath + ".description"), new GUIContent("Description"));

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Start State");
                DrawStatePopup(graph.startState, id => Later("Set Start State", () => graph.startState = id));
            }

            // Global transitions
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Global Transitions (from any state)", EditorStyles.boldLabel);
            if (graph.globalTransitions.Count == 0)
                EditorGUILayout.LabelField("None. Example: ALARM → Panic, from wherever the machine is.", EditorStyles.wordWrappedMiniLabel);

            for (int i = 0; i < graph.globalTransitions.Count; i++)
            {
                FsmTransition transition = graph.globalTransitions[i];
                if (transition == null)
                    continue;

                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect eventRect = GUILayoutUtility.GetRect(new GUIContent(transition.eventName), EditorStyles.popup, GUILayout.MinWidth(90));
                    if (EditorGUI.DropdownButton(eventRect, new GUIContent(transition.eventName), FocusType.Passive))
                        ShowEventMenu(transition.eventName, name => Later("Change Global Transition", () =>
                        {
                            graph.AddEvent(name);
                            transition.eventName = name;
                        }));
                    GUILayout.Label("→", GUILayout.Width(16));
                    DrawStatePopup(transition.targetState, id => Later("Connect Global Transition", () => transition.targetState = id));
                    if (GUILayout.Button("✕", GUILayout.Width(22)))
                    {
                        int removeAt = i;
                        Later("Delete Global Transition", () => graph.globalTransitions.RemoveAt(removeAt));
                    }
                }
            }

            if (GUILayout.Button("+ Add Global Transition"))
            {
                List<FsmState> selected = _canvas.SelectedStates;
                FsmState to = selected.Count > 0 ? selected[0] : graph.states.Count > 0 ? graph.states[0] : null;
                ShowEventMenu(null, name => Later("Add Global Transition", () => graph.AddGlobalTransition(name, to)));
            }

            if (_target.IsSub)
                return;

            // Templates
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Template", EditorStyles.boldLabel);
            if (_target.Owner is StateMachineTemplate template && !_target.IsRunningCopy)
            {
                EditorGUILayout.LabelField($"You're editing the template '{template.name}'. Every object using it gets these changes.", EditorStyles.wordWrappedMiniLabel);
                if (fsm != null && !Application.isPlaying && GUILayout.Button("Unpack: copy the template into this object"))
                    UnpackTemplate(fsm, template);
            }
            else if (fsm != null && fsm.Template == null && !Application.isPlaying)
            {
                EditorGUILayout.LabelField("Save this machine as a template asset to reuse it on other objects (e.g. every door).", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("Save As Template..."))
                    SaveAsTemplate(fsm);
            }
            else if (_target.IsRunningCopy)
            {
                EditorGUILayout.LabelField("This is the object's running copy of its template (Play mode).", EditorStyles.wordWrappedMiniLabel);
            }
        }

        /// <summary>Per-object values for a template's variables (e.g. each door opens a different height).</summary>
        private void DrawVariableOverrides(StateMachineRunner fsm)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Values for this object only", EditorStyles.boldLabel);
            List<SharedVariable> variables = fsm.Template.graph.variables;
            if (variables.Count == 0)
            {
                EditorGUILayout.LabelField("The template has no variables. Add some to let each object use its own values.", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            SerializedProperty overrides = _fsmSo.FindProperty("_variableOverrides");
            foreach (SharedVariable variable in variables)
            {
                if (variable == null || string.IsNullOrEmpty(variable.Name))
                    continue;

                int index = -1;
                for (int i = 0; i < overrides.arraySize; i++)
                {
                    if (overrides.GetArrayElementAtIndex(i).managedReferenceValue is SharedVariable over && over.Name == variable.Name)
                    {
                        index = i;
                        break;
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    bool on = EditorGUILayout.ToggleLeft(new GUIContent(variable.Name, "Tick to give this object its own value."), index >= 0, GUILayout.Width(140));
                    if (index >= 0)
                    {
                        SerializedProperty value = overrides.GetArrayElementAtIndex(index).FindPropertyRelative("_value");
                        if (value != null)
                            EditorGUILayout.PropertyField(value, GUIContent.none, true);
                    }
                    else
                    {
                        GUILayout.Label($"{variable}  (template)", EditorStyles.miniLabel);
                    }

                    if (on && index < 0)
                    {
                        overrides.InsertArrayElementAtIndex(overrides.arraySize);
                        overrides.GetArrayElementAtIndex(overrides.arraySize - 1).managedReferenceValue = variable.CloneVariable();
                        break;
                    }

                    if (!on && index >= 0)
                    {
                        overrides.DeleteArrayElementAtIndex(index);
                        break;
                    }
                }
            }
        }

        // ---------- Log tab ----------

        private void DrawLogTab()
        {
            StateMachineRunner fsm = _target.Fsm;
            EditorGUILayout.Space(4);
            if (!Application.isPlaying || fsm == null)
            {
                EditorGUILayout.LabelField("In Play mode this shows every event the machine receives and every state change, newest first. " +
                                           "Tip: right-click a state > Breakpoint to pause the game when it's entered.", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _logTransitionsOnly = GUILayout.Toggle(_logTransitionsOnly, "State changes only", EditorStyles.miniButtonLeft);
                if (GUILayout.Button("Clear", EditorStyles.miniButtonRight, GUILayout.Width(60)))
                    fsm.ClearLog();
            }

            IReadOnlyList<FsmLogEntry> log = fsm.Log;
            if (log.Count == 0)
                EditorGUILayout.LabelField("Nothing yet.", EditorStyles.miniLabel);

            var changed = new GUIStyle(EditorStyles.miniLabel) { richText = true };
            for (int i = log.Count - 1; i >= 0; i--)
            {
                FsmLogEntry entry = log[i];
                if (_logTransitionsOnly && entry.ToState == null)
                    continue;

                string from = string.IsNullOrEmpty(entry.FromState) ? "-" : entry.FromState;
                string what = entry.ToState != null
                    ? $"<b>{from}</b>  —{entry.EventName}→  <b><color=#66E06E>{entry.ToState}</color></b>"
                    : $"<color=#999999>{entry.EventName}  (no transition from {from})</color>";
                string extra = (entry.IsGlobal ? "  [global]" : "") + (string.IsNullOrEmpty(entry.Sender) ? "" : $"  from {entry.Sender}");
                EditorGUILayout.LabelField($"{entry.Time,7:0.00}s   {what}<color=#888888>{extra}</color>", changed);
            }
        }

        private void SaveAsTemplate(StateMachineRunner fsm)
        {
            string path = EditorUtility.SaveFilePanelInProject("Save State Machine Template", fsm.FsmName, "asset",
                "Choose where to save the template. Note: references to scene objects can't be stored in an asset (use variables, or 'empty = this object' settings instead).");
            if (string.IsNullOrEmpty(path))
                return;

            var asset = CreateInstance<StateMachineTemplate>();
            asset.graph = FsmEditorUtility.CloneGraph(fsm.Graph);
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();

            if (EditorUtility.DisplayDialog("Template Saved", $"Saved '{asset.name}'. Use it on '{fsm.gameObject.name}' now?", "Use Template", "Keep As Is"))
            {
                var so = new SerializedObject(fsm);
                so.FindProperty("_template").objectReferenceValue = asset;
                so.ApplyModifiedProperties();
                ResolveTarget(true);
            }

            EditorGUIUtility.PingObject(asset);
        }

        private void UnpackTemplate(StateMachineRunner fsm, StateMachineTemplate template)
        {
            FsmGraph copy = FsmEditorUtility.CloneGraph(template.graph);
            Undo.RecordObject(fsm, "Unpack Template");
            FsmGraph graph = fsm.Graph;
            graph.description = copy.description;
            graph.states = copy.states;
            graph.startState = copy.startState;
            graph.globalTransitions = copy.globalTransitions;
            graph.events = copy.events;
            graph.variables = copy.variables;
            graph.viewPosition = copy.viewPosition;
            graph.viewZoom = copy.viewZoom;

            var so = new SerializedObject(fsm);
            so.Update();
            so.FindProperty("_template").objectReferenceValue = null;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(fsm);
            ResolveTarget(true);
        }
    }

    /// <summary>Inspector for template assets: an Open button (double-clicking the asset also opens it).</summary>
    [CustomEditor(typeof(StateMachineTemplate))]
    public class StateMachineTemplateEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var template = (StateMachineTemplate)target;
            if (GUILayout.Button("Open State Machine Editor", GUILayout.Height(28)))
                FsmEditorWindow.Open(template);

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField($"{template.graph.states.Count} states, {template.graph.events.Count} events, {template.graph.variables.Count} variables", EditorStyles.miniLabel);
            if (!string.IsNullOrEmpty(template.graph.description))
                EditorGUILayout.LabelField(template.graph.description, EditorStyles.wordWrappedMiniLabel);
        }
    }
}
