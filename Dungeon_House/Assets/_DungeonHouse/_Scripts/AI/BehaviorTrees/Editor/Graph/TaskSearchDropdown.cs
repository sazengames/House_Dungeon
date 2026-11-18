// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>Searchable "Add Task" popup, grouped by category. Type to filter.</summary>
    public class TaskSearchDropdown : AdvancedDropdown
    {
        private class TypeItem : AdvancedDropdownItem
        {
            public readonly Type Type;
            public TypeItem(string name, Type type) : base(name) => Type = type;
        }

        private readonly Action<Type> _onPick;
        private readonly Type _baseType;

        public TaskSearchDropdown(Action<Type> onPick, Type baseType = null)
            : base(new AdvancedDropdownState())
        {
            _onPick = onPick;
            _baseType = baseType;
            minimumSize = new Vector2(260f, 340f);
        }

        /// <summary>Opens the popup at a screen-space GUI rect (use a small rect at the mouse).</summary>
        public static void Show(Rect guiRect, Action<Type> onPick, Type baseType = null)
        {
            new TaskSearchDropdown(onPick, baseType).Show(guiRect);
        }

        protected override AdvancedDropdownItem BuildRoot()
        {
            var root = new AdvancedDropdownItem("Add Task");
            var categories = new Dictionary<string, AdvancedDropdownItem>();

            foreach (Type type in TaskTypes.AllTaskTypes)
            {
                if (_baseType != null && !_baseType.IsAssignableFrom(type))
                    continue;

                AdvancedDropdownItem parent = root;
                string category = TaskTypes.GetCategory(type);
                string path = "";
                foreach (string part in category.Split('/'))
                {
                    path = path.Length == 0 ? part : path + "/" + part;
                    if (!categories.TryGetValue(path, out AdvancedDropdownItem group))
                    {
                        group = new AdvancedDropdownItem(part);
                        categories[path] = group;
                        parent.AddChild(group);
                    }

                    parent = group;
                }

                parent.AddChild(new TypeItem(TaskTypes.Nicify(type), type));
            }

            return root;
        }

        protected override void ItemSelected(AdvancedDropdownItem item)
        {
            if (item is TypeItem typeItem)
                _onPick?.Invoke(typeItem.Type);
        }
    }
}
