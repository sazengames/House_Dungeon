using System;
using GameCreator.Runtime.Behavior;
using GameCreator.Runtime.Common;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace GameCreator.Editor.Behavior
{
    internal abstract class TToolbar :
        TGraphOverlay, 
        ICreateHorizontalToolbar,
        ICreateVerticalToolbar
    {
        protected const string NAME = "Toolbar";
        protected const string ID = "GC-Overlay-Graph-Toolbar";
        
        private const string NAME_ROOT = "GC-Overlay-Graph-Toolbar-Root";

        private const string KEY_SNAP = "gc:behavior:graph-snap-to-grid";
        
        private static readonly IIcon ICON_FRAME = new IconFrame(ColorTheme.Type.TextNormal);
        
        private static readonly IIcon ICON_SNAP_ON = new IconGridOn(ColorTheme.Type.TextNormal);
        private static readonly IIcon ICON_SNAP_OFF = new IconGridOff(ColorTheme.Type.TextLight);
        
        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] protected OverlayToolbar m_Toolbar;

        [NonSerialized] private EditorToolbarButton m_ButtonFrame;
        [NonSerialized] private EditorToolbarToggle m_ToggleSnap;
        
        // PROPERTIES: ----------------------------------------------------------------------------
        
        protected override Layout supportedLayouts => Layout.HorizontalToolbar |
                                                      Layout.VerticalToolbar;

        public static bool Snap
        {
            get => EditorPrefs.GetBool(KEY_SNAP, false);
            private set => EditorPrefs.SetBool(KEY_SNAP, value);
        }
        
        // INITIALIZERS: --------------------------------------------------------------------------

        public override void OnCreated()
        {
            base.OnCreated();
            this.GraphWindow.Overlays.Toolbar = this;
            
            EditorApplication.playModeStateChanged += this.OnChangePlayMode;
        }

        // CONTENT: -------------------------------------------------------------------------------

        public override VisualElement CreatePanelContent() => this.CreateOverlay();
        public virtual OverlayToolbar CreateHorizontalToolbarContent() => this.CreateOverlay();
        public virtual OverlayToolbar CreateVerticalToolbarContent() => this.CreateOverlay();

        private OverlayToolbar CreateOverlay()
        {
            this.m_Toolbar = new OverlayToolbar { name = NAME_ROOT };
            
            this.CreateButtons();
            this.m_Toolbar.SetupChildrenAsButtonStrip();
            return this.m_Toolbar;
        }
        
        // PROTECTED METHODS: ---------------------------------------------------------------------

        protected virtual void CreateButtons()
        {
            this.m_ButtonFrame = new EditorToolbarButton(
                string.Empty,
                ICON_FRAME.Texture,
                this.Frame
            )
            {
                tooltip = "Focus on selection [F]"
            };
            
            this.m_ToggleSnap = new EditorToolbarToggle(
                string.Empty,
                ICON_SNAP_ON.Texture,
                ICON_SNAP_OFF.Texture
            )
            {
                value = Snap,
                tooltip = "Toggle snapping to grid"
            };

            this.m_ToggleSnap.RegisterValueChangedCallback(ToggleSnap);

            this.m_Toolbar.Add(this.m_ButtonFrame);
            this.m_Toolbar.Add(this.m_ToggleSnap);

            // DEMON INCURSION: modern editor tools
            this.m_Toolbar.Add(new EditorToolbarButton("+ Node", this.AddNode) { tooltip = "Add a node by name [Space]" });
            this.m_Toolbar.Add(new EditorToolbarButton("Frame All", this.FrameAll) { tooltip = "Show every node [A]" });
            this.m_Toolbar.Add(ModernToggle("Minimap", "Show the overview map [M]",
                () => GraphModern.ShowMinimap, value => GraphModern.ShowMinimap = value));
            this.m_Toolbar.Add(ModernToggle("Curves", "Smooth curved wires [W]",
                () => GraphModern.CurvedWires, value => GraphModern.CurvedWires = value));
            this.m_Toolbar.Add(ModernToggle("Flow", "Animated dots on wires into running nodes (Play mode)",
                () => GraphModern.ShowFlow, value => GraphModern.ShowFlow = value));
        }

        // DEMON INCURSION: ----------------------------------------------------------------------

        private void AddNode()
        {
            TGraphTool page = this.GraphWindow.CurrentPage;
            if (page == null) return;
            page.OpenSearch(page.layout.size * 0.5f - new Vector2(140f, 150f));
        }

        private void FrameAll()
        {
            GraphModern.FrameAll(this.GraphWindow.CurrentPage);
        }

        private static EditorToolbarToggle ModernToggle(string text, string tooltip,
            Func<bool> getter, Action<bool> setter)
        {
            EditorToolbarToggle toggle = new EditorToolbarToggle(text) { value = getter(), tooltip = tooltip };
            toggle.RegisterValueChangedCallback(evt => setter(evt.newValue));
            GraphModern.EventChange += () => toggle.SetValueWithoutNotify(getter());
            return toggle;
        }

        // PRIVATE METHODS: -----------------------------------------------------------------------
        
        private void Frame()
        {
            TGraphTool currentPage = this.GraphWindow.CurrentPage;
            currentPage?.FrameSelection();
        }

        private static void ToggleSnap(ChangeEvent<bool> eventChange)
        {
            Snap = !Snap;
        }
        
        private void OnChangePlayMode(PlayModeStateChange modeChange)
        {
            if (modeChange != PlayModeStateChange.EnteredEditMode) return;
            
            if (this.m_ButtonFrame != null) this.m_ButtonFrame.icon = ICON_FRAME.Texture;

            if (this.m_ToggleSnap != null)
            {
                this.m_ToggleSnap.onIcon = ICON_SNAP_ON.Texture;
                this.m_ToggleSnap.offIcon = ICON_SNAP_OFF.Texture;
            }
        }
    }
}