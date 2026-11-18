using System.Text;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEditor;
using UnityEngine;

namespace UnifiedEvents.EditorTools
{
    /// <summary>
    /// Draws a small lightning badge in the Hierarchy on every object with Game Creator visual
    /// scripting: Unified Events, Triggers, Actions, Conditions and Hotspots. Hover it to see
    /// what the object holds. Toggle it from Tools › Game Creator › Unified Events.
    /// </summary>
    [InitializeOnLoad]
    internal static class UnifiedEventsHierarchyBadges
    {
        private const string MENU = "Tools/Game Creator/Unified Events/Hierarchy Badges";
        private const string PREF = "UnifiedEvents.HierarchyBadges";
        private const float SIZE = 14f;

        private static Texture2D s_Unified;
        private static Texture2D s_Trigger;
        private static Texture2D s_Actions;
        private static Texture2D s_Conditions;
        private static Texture2D s_Hotspot;

        private static readonly StringBuilder TOOLTIP = new StringBuilder();

        private static bool Enabled
        {
            get => EditorPrefs.GetBool(PREF, true);
            set => EditorPrefs.SetBool(PREF, value);
        }

        static UnifiedEventsHierarchyBadges()
        {
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI -= OnHierarchyItem;
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += OnHierarchyItem;
        }

        [MenuItem(MENU, priority = 100)]
        private static void Toggle()
        {
            Enabled = !Enabled;
            EditorApplication.RepaintHierarchyWindow();
        }

        [MenuItem(MENU, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MENU, Enabled);
            return true;
        }

        private static void LoadIcons()
        {
            if (s_Unified != null) return;

            s_Unified = new IconBoltSolid(ColorTheme.Type.Yellow, null).Texture;
            s_Trigger = new IconBoltSolid(ColorTheme.Type.Blue, null).Texture;
            s_Actions = new IconBoltSolid(ColorTheme.Type.Red, null).Texture;
            s_Conditions = new IconBoltSolid(ColorTheme.Type.Green, null).Texture;
            s_Hotspot = new IconBoltSolid(ColorTheme.Type.Purple, null).Texture;
        }

        private static void OnHierarchyItem(EntityId entityId, Rect rect)
        {
            if (!Enabled) return;

            GameObject gameObject = EditorUtility.EntityIdToObject(entityId) as GameObject;
            if (gameObject == null) return;

            UnifiedEvent[] unified = gameObject.GetComponents<UnifiedEvent>();
            int triggers = gameObject.GetComponents<Trigger>().Length - unified.Length;
            int actions = gameObject.GetComponents<Actions>().Length;
            int conditions = gameObject.GetComponents<Conditions>().Length;
            int hotspots = gameObject.GetComponents<Hotspot>().Length;

            if (unified.Length + triggers + actions + conditions + hotspots == 0) return;

            LoadIcons();

            Texture2D icon = unified.Length > 0 ? s_Unified
                : triggers > 0 ? s_Trigger
                : actions > 0 ? s_Actions
                : conditions > 0 ? s_Conditions
                : s_Hotspot;

            TOOLTIP.Clear();
            foreach (UnifiedEvent item in unified) TOOLTIP.AppendLine($"⚡ {item.EventName}");
            if (triggers > 0) TOOLTIP.AppendLine(triggers == 1 ? "Trigger" : $"Triggers ×{triggers}");
            if (actions > 0) TOOLTIP.AppendLine(actions == 1 ? "Actions" : $"Actions ×{actions}");
            if (conditions > 0) TOOLTIP.AppendLine(conditions == 1 ? "Conditions" : $"Conditions ×{conditions}");
            if (hotspots > 0) TOOLTIP.AppendLine(hotspots == 1 ? "Hotspot" : $"Hotspots ×{hotspots}");

            // Leave room for the prefab override arrow Unity draws on prefab roots.
            float offset = PrefabUtility.IsAnyPrefabInstanceRoot(gameObject) ? 18f : 2f;
            Rect badge = new Rect(rect.xMax - SIZE - offset, rect.y + (rect.height - SIZE) * 0.5f, SIZE, SIZE);

            GUI.Label(badge, new GUIContent(icon, TOOLTIP.ToString().TrimEnd()));
        }
    }
}
