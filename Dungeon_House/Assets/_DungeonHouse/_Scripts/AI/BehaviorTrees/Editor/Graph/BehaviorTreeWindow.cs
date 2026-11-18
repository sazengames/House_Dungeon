// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
// Unity 6 marks some older editor APIs obsolete
// in some versions; they still work, so the warnings are silenced here.
#pragma warning disable CS0618

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// The Demon Incursion Behavior graph editor: a node canvas on the left and a settings panel on the right
    /// (selected task, variables, tree info). Open it with the asset's "Open Graph Editor" button,
    /// by double-clicking a tree asset, or from Window ▸ Demon Incursion ▸ Behavior Tree Editor.
    /// </summary>
    public class BehaviorTreeWindow : EditorWindow
    {
        private enum Tab { Task, Variables, Log, Tree }

        [SerializeField] private BehaviorTreeAsset _asset;
        [SerializeField] private bool _followSelection = true;
        [SerializeField] private Tab _tab;
        [SerializeField] private bool _showMinimap = true;
        [SerializeField] private bool _logHideStarts = true;

        private GraphCanvas _canvas;
        private ObjectField _assetField;
        private Label _liveLabel;
        private Label _emptyLabel;
        private IMGUIContainer _panel;
        private readonly Button[] _tabButtons = new Button[4];
        private ToolbarMenu _aiMenu;
        private VisualElement _banner;
        private Label _bannerLabel;
        private Label _watchLabel;
        private SerializedObject _serialized;
        private Vector2 _panelScroll;

        private BehaviorTreeRunner _runner;
        private bool _pinnedRunner;
        private double _nextLiveUpdate;
        private bool _liveShown;
        private readonly Dictionary<string, Task> _liveTasks = new Dictionary<string, Task>();

        private BehaviorDebugLog _log;
        private BehaviorTreeRunner _logOwner;
        private int _logVersionSeen = -1;
        private string _breakTaskId;
        private readonly List<string> _watched = new List<string>();

        /// <summary>Frames a start/finish stays highlighted.</summary>
        private const int FreshFrames = 12;

        // ---------- Opening ----------

        [MenuItem("Window/Demon Incursion/Behavior Tree Editor")]
        public static void OpenEmpty() => Open(null);

        public static void Open(BehaviorTreeAsset asset)
        {
            var window = GetWindow<BehaviorTreeWindow>();
            window.titleContent = new GUIContent("Behavior Tree", EditorGUIUtility.IconContent("d_SceneViewTools").image);
            window.minSize = new Vector2(640f, 360f);
            if (asset != null)
                window.SetAsset(asset);
            window.Show();
            window.Focus();
        }

        [OnOpenAsset]
        public static bool OnOpenAsset(EntityId entityId, int line)
        {
            // Unity 6.6 passes an EntityId (the int version is no longer accepted)
            var asset = EditorUtility.EntityIdToObject(entityId) as BehaviorTreeAsset;
            if (asset == null)
                asset = Selection.activeObject as BehaviorTreeAsset;

            if (asset != null)
            {
                Open(asset);
                return true;
            }

            return false;
        }

        // ---------- Lifecycle ----------

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            BehaviorDebug.BreakpointHit += OnBreakpointHit;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            BehaviorDebug.BreakpointHit -= OnBreakpointHit;
            DetachLog();
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.style.flexDirection = FlexDirection.Column;

            // Toolbar
            var toolbar = new Toolbar();
            _assetField = new ObjectField { objectType = typeof(BehaviorTreeAsset), allowSceneObjects = false };
            _assetField.style.width = 230;
            _assetField.RegisterValueChangedCallback(evt => SetAsset(evt.newValue as BehaviorTreeAsset));
            toolbar.Add(_assetField);

            toolbar.Add(new ToolbarButton(() => _canvas.AutoLayout()) { text = "Auto Layout", tooltip = "Arrange the tree neatly (Ctrl+L)" });
            toolbar.Add(new ToolbarButton(() => _canvas.FrameAll()) { text = "Frame All", tooltip = "Fit everything in view (A)" });
            toolbar.Add(new ToolbarButton(() => { if (_asset != null) { EditorGUIUtility.PingObject(_asset); Selection.activeObject = _asset; } }) { text = "Select Asset" });

            var follow = new ToolbarToggle { text = "Follow Selection", value = _followSelection, tooltip = "When you select a GameObject with a Behavior Tree Runner, show its tree (and its live state in Play mode)." };
            follow.RegisterValueChangedCallback(evt => _followSelection = evt.newValue);
            toolbar.Add(follow);

            var minimap = new ToolbarToggle { text = "Minimap", value = _showMinimap };
            minimap.RegisterValueChangedCallback(evt =>
            {
                _showMinimap = evt.newValue;
                if (_canvas != null)
                    _canvas.MinimapVisible = _showMinimap;
            });
            toolbar.Add(minimap);

            _aiMenu = new ToolbarMenu { text = "AI: none", tooltip = "Which AI to debug in Play mode" };
            _aiMenu.RegisterCallback<PointerDownEvent>(_ => BuildAIMenu(), TrickleDown.TrickleDown);
            toolbar.Add(_aiMenu);

            toolbar.Add(new ToolbarSpacer { flex = true });
            _liveLabel = new Label();
            _liveLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            _liveLabel.style.marginRight = 6;
            toolbar.Add(_liveLabel);
            root.Add(toolbar);

            // Canvas + side panel
            var split = new TwoPaneSplitView(1, 330f, TwoPaneSplitViewOrientation.Horizontal);
            split.style.flexGrow = 1;
            root.Add(split);

            var canvasHolder = new VisualElement();
            canvasHolder.style.flexGrow = 1;
            _canvas = new GraphCanvas();
            _canvas.SelectionChanged += () => _panel?.MarkDirtyRepaint();
            _canvas.GraphChanged += () => _panel?.MarkDirtyRepaint();
            _canvas.NodeDoubleClicked += OnNodeDoubleClicked;
            canvasHolder.Add(_canvas);
            _canvas.MinimapVisible = _showMinimap;

            // Watched variables (top-left)
            _watchLabel = new Label { pickingMode = PickingMode.Ignore };
            _watchLabel.style.position = Position.Absolute;
            _watchLabel.style.left = 8;
            _watchLabel.style.top = 8;
            _watchLabel.style.paddingLeft = _watchLabel.style.paddingRight = 6;
            _watchLabel.style.paddingTop = _watchLabel.style.paddingBottom = 4;
            _watchLabel.style.backgroundColor = new Color(0f, 0f, 0f, 0.55f);
            _watchLabel.style.color = new Color(0.9f, 0.95f, 1f);
            _watchLabel.style.borderTopLeftRadius = _watchLabel.style.borderTopRightRadius = 4;
            _watchLabel.style.borderBottomLeftRadius = _watchLabel.style.borderBottomRightRadius = 4;
            _watchLabel.style.display = DisplayStyle.None;
            canvasHolder.Add(_watchLabel);

            // Breakpoint banner (top-center)
            _banner = new VisualElement();
            _banner.style.position = Position.Absolute;
            _banner.style.top = 8;
            _banner.style.left = new Length(50, LengthUnit.Percent);
            _banner.style.translate = new Translate(new Length(-50, LengthUnit.Percent), 0);
            _banner.style.flexDirection = FlexDirection.Row;
            _banner.style.alignItems = Align.Center;
            _banner.style.paddingLeft = 10;
            _banner.style.paddingRight = 4;
            _banner.style.paddingTop = _banner.style.paddingBottom = 3;
            _banner.style.backgroundColor = new Color(0.55f, 0.15f, 0.15f, 0.95f);
            _banner.style.borderTopLeftRadius = _banner.style.borderTopRightRadius = 5;
            _banner.style.borderBottomLeftRadius = _banner.style.borderBottomRightRadius = 5;
            _banner.style.display = DisplayStyle.None;
            _bannerLabel = new Label();
            _bannerLabel.style.color = Color.white;
            _bannerLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _bannerLabel.style.marginRight = 8;
            _banner.Add(_bannerLabel);
            _banner.Add(new Button(() => EditorApplication.isPaused = false) { text = "Continue", tooltip = "Resume the game" });
            _banner.Add(new Button(EditorApplication.Step) { text = "Step", tooltip = "Advance one frame" });
            _banner.Add(new Button(() => { if (_breakTaskId != null) _canvas.FocusTask(_breakTaskId); }) { text = "Show" });
            canvasHolder.Add(_banner);

            _emptyLabel = new Label("Pick a Behavior Tree asset in the toolbar, or create one: Assets ▸ Create ▸ Demon Incursion ▸ AI ▸ Behavior Tree.");
            _emptyLabel.style.position = Position.Absolute;
            _emptyLabel.style.left = 0;
            _emptyLabel.style.right = 0;
            _emptyLabel.style.top = new Length(45, LengthUnit.Percent);
            _emptyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _emptyLabel.style.color = new Color(1f, 1f, 1f, 0.5f);
            _emptyLabel.pickingMode = PickingMode.Ignore;
            canvasHolder.Add(_emptyLabel);
            split.Add(canvasHolder);

            var side = new VisualElement();
            side.style.minWidth = 240;
            side.style.backgroundColor = new Color(0.22f, 0.22f, 0.22f);

            var tabs = new VisualElement();
            tabs.style.flexDirection = FlexDirection.Row;
            tabs.style.flexShrink = 0;
            string[] names = { "Task", "Variables", "Log", "Tree" };
            for (int i = 0; i < names.Length; i++)
            {
                Tab tab = (Tab)i;
                var button = new Button(() => SetTab(tab)) { text = names[i] };
                button.style.flexGrow = 1;
                button.style.marginLeft = button.style.marginRight = 0;
                button.style.borderTopLeftRadius = button.style.borderTopRightRadius = 0;
                button.style.borderBottomLeftRadius = button.style.borderBottomRightRadius = 0;
                _tabButtons[i] = button;
                tabs.Add(button);
            }

            side.Add(tabs);
            _panel = new IMGUIContainer(DrawPanel);
            _panel.style.flexGrow = 1;
            side.Add(_panel);
            split.Add(side);

            SetTab(_tab);
            SetAsset(_asset, true);
        }

        private void OnUndoRedo()
        {
            if (_asset == null || _canvas == null)
                return;

            _serialized?.Update();
            _canvas.Rebuild();
            _panel?.MarkDirtyRepaint();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            DetachLog();
            _runner = null;
            _pinnedRunner = false;
            _breakTaskId = null;
            if (_banner != null)
                _banner.style.display = DisplayStyle.None;
            _liveTasks.Clear();
            _canvas?.SetLiveStatus(null);
            _liveShown = false;
            UpdateLiveLabel();
        }

        // ---------- Asset ----------

        public void SetAsset(BehaviorTreeAsset asset, bool force = false)
        {
            if (asset == _asset && !force)
                return;

            _asset = asset;
            _serialized = asset != null ? new SerializedObject(asset) : null;

            if (_runner != null && _runner.Tree != asset && !_pinnedRunner)
                _runner = null;

            if (_assetField != null)
                _assetField.SetValueWithoutNotify(asset);
            if (_emptyLabel != null)
                _emptyLabel.style.display = asset == null ? DisplayStyle.Flex : DisplayStyle.None;

            titleContent = new GUIContent(asset != null ? asset.name : "Behavior Tree", EditorGUIUtility.IconContent("d_SceneViewTools").image);

            _liveTasks.Clear();
            LoadWatched();
            UpdateWatchLabel();
            _canvas?.SetAsset(asset);
            _canvas?.SetLiveStatus(null);
            _liveShown = false;
            UpdateLiveLabel();
            _panel?.MarkDirtyRepaint();
        }

        private void SetTab(Tab tab)
        {
            _tab = tab;
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (_tabButtons[i] == null)
                    continue;

                bool active = (int)tab == i;
                _tabButtons[i].style.backgroundColor = active ? new Color(0.30f, 0.30f, 0.30f) : new Color(0.18f, 0.18f, 0.18f);
                _tabButtons[i].style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
            }

            _panelScroll = Vector2.zero;
            _panel?.MarkDirtyRepaint();
        }

        private void OnSelectionChange()
        {
            if (!_followSelection || _pinnedRunner)
                return;

            if (Selection.activeGameObject != null &&
                Selection.activeGameObject.TryGetComponent(out BehaviorTreeRunner runner) && runner.Tree != null)
            {
                if (runner.Tree != _asset)
                    SetAsset(runner.Tree);
                _runner = runner;
                UpdateLiveLabel();
            }
            else if (Selection.activeObject is BehaviorTreeAsset asset && asset != _asset)
            {
                SetAsset(asset);
            }
        }

        private void OnNodeDoubleClicked(Task task)
        {
            if (task is BehaviorTreeReference reference && reference.tree != null)
                SetAsset(reference.tree);
        }

        // ---------- AI picker ----------

        private void BuildAIMenu()
        {
            DropdownMenu menu = _aiMenu.menu;
            menu.MenuItems().Clear();

            if (!EditorApplication.isPlaying)
            {
                menu.AppendAction("Enter Play mode to pick an AI", null, DropdownMenuAction.Status.Disabled);
                return;
            }

            menu.AppendAction("Auto (selected AI, or the first one using this tree)", _ =>
            {
                _pinnedRunner = false;
                _runner = null;
                UpdateLiveLabel();
            }, _ => _pinnedRunner ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Checked);

            menu.AppendSeparator();

            IReadOnlyList<BehaviorTreeRunner> runners = BehaviorTreeRunner.All;
            if (runners.Count == 0)
                menu.AppendAction("No AI is running", null, DropdownMenuAction.Status.Disabled);

            var usedNames = new HashSet<string>();
            foreach (BehaviorTreeRunner runner in runners)
            {
                if (runner == null)
                    continue;

                string treeName = runner.Tree != null ? runner.Tree.name : "no tree";
                string label = $"{(runner.Tree == _asset ? "This tree" : "Other trees")}/{runner.name}  ({treeName})";
                while (!usedNames.Add(label))
                    label += " ";

                BehaviorTreeRunner captured = runner;
                menu.AppendAction(label, _ => PickRunner(captured),
                    _ => _pinnedRunner && _runner == captured ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            }
        }

        private void PickRunner(BehaviorTreeRunner runner)
        {
            if (runner == null)
                return;

            _pinnedRunner = true;
            if (runner.Tree != null && runner.Tree != _asset)
                SetAsset(runner.Tree);
            _runner = runner;
            AttachLog(runner);
            UpdateLiveLabel();
            _nextLiveUpdate = 0;
        }

        // ---------- Breakpoints ----------

        private void OnBreakpointHit(BehaviorTreeRunner runner, Task task)
        {
            if (runner == null || task == null)
                return;

            // Only react if this window shows that tree, or is free to follow
            bool relevant = runner.Tree == _asset || _asset == null || (_followSelection && !_pinnedRunner);
            if (!relevant)
                return;

            if (runner.Tree != null && runner.Tree != _asset)
                SetAsset(runner.Tree);

            _runner = runner;
            _breakTaskId = task.Id;
            AttachLog(runner);
            UpdateLiveLabel();

            if (_banner != null)
            {
                _bannerLabel.text = $"Paused at breakpoint: {task.DisplayName}  ({runner.name})";
                _banner.style.display = DisplayStyle.Flex;
            }

            string id = task.Id;
            _canvas?.schedule.Execute(() => _canvas.FocusTask(id));
            _nextLiveUpdate = 0;
            Focus();
        }

        // ---------- Debug log ----------

        private void AttachLog(BehaviorTreeRunner runner)
        {
            if (runner == _logOwner && _log != null)
                return;

            DetachLog();
            if (runner == null)
                return;

            if (runner.DebugLog == null)
                runner.DebugLog = new BehaviorDebugLog();
            _log = runner.DebugLog;
            _logOwner = runner;
            _logVersionSeen = -1;
        }

        private void DetachLog()
        {
            // Stop recording on the AI we no longer watch (no cost when nobody is looking)
            if (_logOwner != null && _logOwner.DebugLog == _log)
                _logOwner.DebugLog = null;
            _log = null;
            _logOwner = null;
        }

        // ---------- Watched variables ----------

        private string WatchKey => _asset != null ? "DemonAIBT.Watch." + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_asset)) : null;

        private void LoadWatched()
        {
            _watched.Clear();
            string key = WatchKey;
            if (string.IsNullOrEmpty(key))
                return;

            string saved = EditorPrefs.GetString(key, "");
            foreach (string name in saved.Split('|'))
            {
                if (!string.IsNullOrEmpty(name))
                    _watched.Add(name);
            }
        }

        private void SaveWatched()
        {
            string key = WatchKey;
            if (!string.IsNullOrEmpty(key))
                EditorPrefs.SetString(key, string.Join("|", _watched));
        }

        private void UpdateWatchLabel()
        {
            if (_watchLabel == null)
                return;

            if (_asset == null || _watched.Count == 0)
            {
                _watchLabel.style.display = DisplayStyle.None;
                return;
            }

            var lines = new System.Text.StringBuilder();
            lines.Append(EditorApplication.isPlaying && _runner != null ? $"Watching ({_runner.name})" : "Watching (default values)");
            foreach (string name in _watched)
            {
                SharedVariable variable = EditorApplication.isPlaying && _runner != null ? _runner.GetVariable(name) : null;
                if (variable == null)
                {
                    variable = _asset.FindVariable(name);
                    if (variable == null)
                    {
                        var globals = Resources.Load<BehaviorGlobalVariables>(BehaviorGlobalVariables.ResourceName);
                        variable = globals != null ? globals.Find(name) : null;
                    }
                }

                lines.Append('\n').Append(name).Append(" = ").Append(FormatValue(variable));
            }

            _watchLabel.text = lines.ToString();
            _watchLabel.style.display = DisplayStyle.Flex;
        }

        private static string FormatValue(SharedVariable variable)
        {
            if (variable == null)
                return "(missing)";

            object value = variable.BoxedValue;
            if (value is Object unityObject)
                return unityObject != null ? unityObject.name : "None";
            if (value is float f)
                return f.ToString("0.###");
            if (value is Vector3 v3)
                return $"({v3.x:0.##}, {v3.y:0.##}, {v3.z:0.##})";
            if (value is Vector2 v2)
                return $"({v2.x:0.##}, {v2.y:0.##})";
            return value?.ToString() ?? "null";
        }

        // ---------- Live state (Play mode) ----------

        private void OnEditorUpdate()
        {
            if (_banner != null && _banner.style.display == DisplayStyle.Flex && !EditorApplication.isPaused)
            {
                _banner.style.display = DisplayStyle.None;
                _breakTaskId = null;
            }

            if (!EditorApplication.isPlaying || _asset == null || _canvas == null)
                return;

            if (EditorApplication.timeSinceStartup < _nextLiveUpdate)
                return;
            _nextLiveUpdate = EditorApplication.timeSinceStartup + 0.1;

            BehaviorTreeRunner runner = FindRunner();
            if (runner != _runner)
            {
                _runner = runner;
                UpdateLiveLabel();
            }

            if (_runner != null)
                AttachLog(_runner);

            _liveTasks.Clear();
            if (_runner != null && _runner.Tasks != null)
            {
                foreach (Task task in _runner.Tasks)
                {
                    if (task != null)
                        _liveTasks[task.Id] = task;
                }
            }

            if (_runner != null || _liveShown)
            {
                _canvas.SetLiveStatus(LiveStatusOf, IsFresh);
                _liveShown = _runner != null;
            }

            UpdateWatchLabel();

            if (_tab != Tab.Log || (_log != null && _log.Version != _logVersionSeen))
                _panel?.MarkDirtyRepaint();
        }

        private TaskStatus? LiveStatusOf(Task asset)
        {
            if (!_liveTasks.TryGetValue(asset.Id, out Task live))
                return null;
            if (live.IsRunning)
                return TaskStatus.Running;
            return live.LastResult != TaskStatus.Inactive ? live.LastResult : (TaskStatus?)null;
        }

        private bool IsFresh(Task asset) =>
            _liveTasks.TryGetValue(asset.Id, out Task live) && Time.frameCount - live.LastChangeFrame <= FreshFrames;

        private BehaviorTreeRunner FindRunner()
        {
            if (_pinnedRunner)
            {
                if (_runner != null)
                    return _runner;
                _pinnedRunner = false;
            }

            if (_runner != null && _runner.Tree == _asset)
                return _runner;

            if (Selection.activeGameObject != null &&
                Selection.activeGameObject.TryGetComponent(out BehaviorTreeRunner selected) && selected.Tree == _asset)
                return selected;

            foreach (BehaviorTreeRunner runner in BehaviorTreeRunner.All)
            {
                if (runner != null && runner.Tree == _asset)
                    return runner;
            }

            return null;
        }

        private void UpdateLiveLabel()
        {
            if (_aiMenu != null)
                _aiMenu.text = "AI: " + (_runner != null ? _runner.name : "none") + (_pinnedRunner ? " (pinned)" : "");

            if (_liveLabel == null)
                return;

            if (!EditorApplication.isPlaying)
                _liveLabel.text = "Edit mode";
            else if (_runner == null)
                _liveLabel.text = "Play mode: no AI is running this tree";
            else if (_runner.Tree != _asset)
                _liveLabel.text = $"{_runner.name} runs a different tree";
            else
                _liveLabel.text = $"Live: {_runner.name}" + (_runner.IsPaused ? " (paused)" : "");
        }

        // ---------- Side panel ----------

        private void DrawPanel()
        {
            if (_asset == null || _serialized == null || _serialized.targetObject == null)
            {
                EditorGUILayout.HelpBox("No tree open.", MessageType.None);
                return;
            }

            _serialized.Update();
            _panelScroll = EditorGUILayout.BeginScrollView(_panelScroll);
            EditorGUI.BeginChangeCheck();

            switch (_tab)
            {
                case Tab.Task: DrawTaskTab(); break;
                case Tab.Variables: DrawVariablesTab(); break;
                case Tab.Log: DrawLogTab(); break;
                case Tab.Tree: DrawTreeTab(); break;
            }

            bool changed = EditorGUI.EndChangeCheck();
            // Rebuild (not just refresh): applying properties can replace the task objects
            if (_serialized.ApplyModifiedProperties() || changed)
                _canvas.schedule.Execute(_canvas.Rebuild);

            EditorGUILayout.EndScrollView();
        }

        private void DrawTaskTab()
        {
            Task task = _canvas.ActiveTask;
            if (task == null)
            {
                int count = _canvas.SelectedTasks.Count;
                EditorGUILayout.HelpBox(count > 1
                    ? $"{count} tasks selected. Select one task to edit its settings."
                    : "Select a task to edit it.\n\n• Right-click or press Space to add a task.\n• Drag from a node's bottom port to connect a child (drop on empty space to create one).\n• Children run left to right.\n• Delete removes tasks; their children stay, unconnected.", MessageType.None);
                return;
            }

            EditorGUILayout.Space(4);
            var titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 };
            EditorGUILayout.LabelField(task.DisplayName, titleStyle);
            EditorGUILayout.LabelField($"{TaskNodeView.KindLabel(task)} • {TaskTypes.Nicify(task.GetType())}", EditorStyles.miniLabel);

            string description = TaskTypes.GetDescription(task.GetType());
            if (!string.IsNullOrEmpty(description))
                EditorGUILayout.HelpBox(description, MessageType.None);

            string problem = GraphOps.Validate(_asset, task);
            if (problem != null)
                EditorGUILayout.HelpBox(problem, MessageType.Warning);

            if (EditorApplication.isPlaying && _runner != null)
            {
                if (_liveTasks.TryGetValue(task.Id, out Task live))
                {
                    EditorGUILayout.LabelField("Live status", live.IsRunning ? "Running" : live.Status.ToString(), EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Last result", live.LastResult == TaskStatus.Inactive ? "never finished" : live.LastResult.ToString());
                    int frames = Time.frameCount - live.LastChangeFrame;
                    EditorGUILayout.LabelField("Last change", live.LastChangeFrame < 0 ? "never" : $"{frames} frames ago");
                }
                else
                {
                    EditorGUILayout.LabelField("Live status", "not part of this AI's tree", EditorStyles.boldLabel);
                }
            }

            SerializedProperty property = TaskSettingsGUI.FindTaskProperty(_serialized, task);
            if (property == null)
            {
                EditorGUILayout.HelpBox("Couldn't find this task in the asset. Try saving the project (Ctrl+S).", MessageType.Warning);
                return;
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Settings", EditorStyles.boldLabel);
            TaskSettingsGUI.DrawTaskSettings(_serialized, property);

            // Hidden-in-inspector options the graph owns
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Graph", EditorStyles.boldLabel);

            if (!(task is EntryTask))
            {
                SerializedProperty disabled = property.FindPropertyRelative("_disabled");
                if (disabled != null)
                    EditorGUILayout.PropertyField(disabled, new GUIContent("Disabled", "Disabled tasks are skipped (they report Success without running)."));
            }

            SerializedProperty breakpoint = property.FindPropertyRelative("_breakpoint");
            if (breakpoint != null)
                EditorGUILayout.PropertyField(breakpoint, new GUIContent("Breakpoint", "Pauses the editor when this task starts (Play mode)."));

            SerializedProperty comment = property.FindPropertyRelative("_comment");
            if (comment != null)
            {
                EditorGUILayout.LabelField("Comment");
                comment.stringValue = EditorGUILayout.TextArea(comment.stringValue, GUILayout.MinHeight(40));
            }

            if (task is BehaviorTreeReference reference && reference.tree != null)
            {
                EditorGUILayout.Space(6);
                if (GUILayout.Button("Open Referenced Tree"))
                    SetAsset(reference.tree);
            }
        }

        private void DrawVariablesTab()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Tree Variables", EditorStyles.boldLabel);
            TaskSettingsGUI.DrawVariables(_serialized, "_variables", name => _asset.FindVariable(name) != null);

            if (EditorApplication.isPlaying && _runner != null && _runner.Variables != null)
            {
                EditorGUILayout.Space(10);
                EditorGUILayout.LabelField($"Live values ({_runner.name})", EditorStyles.boldLabel);
                foreach (KeyValuePair<string, SharedVariable> pair in _runner.Variables)
                {
                    object value = pair.Value?.BoxedValue;
                    string text = value is Object unityObject ? (unityObject != null ? unityObject.name : "None") : value?.ToString() ?? "null";
                    EditorGUILayout.LabelField(pair.Key, text);
                }
            }

            // Watch list
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField(new GUIContent("Watch on canvas", "Ticked variables are shown in the top-left of the graph, with live values in Play mode."), EditorStyles.boldLabel);
            var names = new List<string>();
            foreach (SharedVariable variable in _asset.Variables)
            {
                if (variable != null && !string.IsNullOrEmpty(variable.Name) && !names.Contains(variable.Name))
                    names.Add(variable.Name);
            }

            var globals = Resources.Load<BehaviorGlobalVariables>(BehaviorGlobalVariables.ResourceName);
            int localCount = names.Count;
            if (globals != null)
            {
                foreach (SharedVariable variable in globals.Variables)
                {
                    if (variable != null && !string.IsNullOrEmpty(variable.Name) && !names.Contains(variable.Name))
                        names.Add(variable.Name);
                }
            }

            if (names.Count == 0)
                EditorGUILayout.LabelField("No variables to watch.", EditorStyles.miniLabel);

            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                bool watched = _watched.Contains(name);
                bool now = EditorGUILayout.ToggleLeft(i < localCount ? name : name + "  (global)", watched);
                if (now != watched)
                {
                    if (now) _watched.Add(name); else _watched.Remove(name);
                    SaveWatched();
                    UpdateWatchLabel();
                }
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.HelpBox("Global variables (shared by every tree) live in Resources/AIBehaviorGlobals. Create it from Tools ▸ Demon Incursion ▸ AI ▸ Behavior Trees.", MessageType.None);
        }

        private void DrawLogTab()
        {
            EditorGUILayout.Space(4);
            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("The execution log records every task start, finish and abort of the AI you're watching. Enter Play mode and pick an AI (toolbar AI menu, or select it in the scene).", MessageType.None);
                return;
            }

            if (_log == null || _logOwner == null)
            {
                EditorGUILayout.HelpBox("No AI is being watched. Pick one from the AI menu in the toolbar.", MessageType.None);
                return;
            }

            EditorGUILayout.LabelField($"Log: {_logOwner.name}", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            _log.Paused = !GUILayout.Toggle(!_log.Paused, "Record", EditorStyles.miniButtonLeft);
            _logHideStarts = GUILayout.Toggle(_logHideStarts, "Hide starts", EditorStyles.miniButtonMid);
            if (GUILayout.Button("Clear", EditorStyles.miniButtonRight))
                _log.Clear();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("Newest first. Click a line to show the task.", EditorStyles.miniLabel);

            _logVersionSeen = _log.Version;
            Color previous = GUI.color;
            int shown = 0;
            for (int i = 0; i < _log.Count && shown < 150; i++)
            {
                BehaviorDebugEntry entry = _log[i];
                if (_logHideStarts && entry.Kind == BehaviorDebugEntryKind.Started)
                    continue;

                string result;
                Color color;
                switch (entry.Kind)
                {
                    case BehaviorDebugEntryKind.Started: result = "started"; color = TaskNodeView.RunningColor; break;
                    case BehaviorDebugEntryKind.Aborted: result = "aborted"; color = new Color(0.7f, 0.7f, 0.7f); break;
                    default:
                        result = entry.Status == TaskStatus.Success ? "success" : "failure";
                        color = entry.Status == TaskStatus.Success ? TaskNodeView.SuccessColor : TaskNodeView.FailureColor;
                        break;
                }

                GUI.color = color;
                if (GUILayout.Button($"{entry.TreeTime,7:0.00}s   {entry.TaskName}  →  {result}", EditorStyles.miniLabel))
                    _canvas.FocusTask(entry.TaskId);
                shown++;
            }

            GUI.color = previous;
            if (shown == 0)
                EditorGUILayout.LabelField("Nothing yet.", EditorStyles.miniLabel);
        }

        private void DrawTreeTab()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(_asset.name, new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 });

            SerializedProperty description = _serialized.FindProperty("_description");
            if (description != null)
            {
                EditorGUILayout.LabelField("Description");
                description.stringValue = EditorGUILayout.TextArea(description.stringValue, GUILayout.MinHeight(50));
            }

            var nodes = new List<Task>();
            GraphOps.GetNodes(_asset, nodes);
            int detached = 0;
            foreach (Task root in _asset.DetachedTasks)
                detached += root != null ? 1 + GraphOps.CountDescendants(root) : 0;

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Tasks", (nodes.Count - 1).ToString());
            EditorGUILayout.LabelField("Not connected", detached.ToString());
            EditorGUILayout.LabelField("Variables", _asset.Variables.Count.ToString());
            EditorGUILayout.LabelField("Groups", _asset.Groups.Count.ToString());

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Problems", EditorStyles.boldLabel);
            bool any = false;
            foreach (Task task in nodes)
            {
                string problem = GraphOps.Validate(_asset, task);
                if (problem == null)
                    continue;

                any = true;
                if (GUILayout.Button($"{task.DisplayName}: {problem}", EditorStyles.helpBox))
                {
                    _canvas.Select(new[] { task });
                    _canvas.FrameSelection();
                    SetTab(Tab.Task);
                }
            }

            if (!any)
                EditorGUILayout.LabelField("None", EditorStyles.miniLabel);

            // Breakpoints
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Breakpoints", EditorStyles.boldLabel);
            var withBreakpoints = nodes.FindAll(t => t.Breakpoint);
            if (withBreakpoints.Count == 0)
                EditorGUILayout.LabelField("None. Right-click a task > Breakpoint to pause the game when it starts.", EditorStyles.wordWrappedMiniLabel);

            foreach (Task task in withBreakpoints)
            {
                if (GUILayout.Button("● " + task.DisplayName, EditorStyles.helpBox))
                    _canvas.FocusTask(task.Id);
            }

            if (withBreakpoints.Count > 0 && GUILayout.Button("Clear All Breakpoints"))
            {
                GraphOps.Record(_asset, "Clear Breakpoints");
                foreach (Task task in withBreakpoints)
                    task.Breakpoint = false;
                GraphOps.MarkDirty(_asset);
                _serialized.Update();
                _canvas.schedule.Execute(_canvas.Rebuild);
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Controls", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Add task: right-click, or Space\n" +
                "Connect: drag from a bottom port onto a task (or onto empty space to create one)\n" +
                "Re-parent: drag a top port onto another parent; drop on empty space to disconnect\n" +
                "Pan: middle-drag or Alt+drag   Zoom: mouse wheel\n" +
                "Select: click, Shift/Ctrl+click, or drag a box\n" +
                "Move: drag tasks (hold Ctrl to snap)   Children run left → right\n" +
                "Delete / Ctrl+C / Ctrl+V / Ctrl+D / Ctrl+A\n" +
                "F: frame selection   A: frame all   Ctrl+L: auto layout   Ctrl+G: group\n" +
                "Click an edge then Delete to disconnect\n" +
                "Double-click a Behavior Tree Reference to open it", MessageType.None);
        }
    }
}
