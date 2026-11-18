// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2): searchable "Add Action" popup, grouped by category.
using System;
using System.Collections.Generic;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace DemonIncursion.StateMachines.EditorTools
{
    public class ActionSearchDropdown : AdvancedDropdown
    {
        private sealed class TypeItem : AdvancedDropdownItem
        {
            public readonly Type Type;

            public TypeItem(string name, Type type) : base(name)
            {
                Type = type;
            }
        }

        private readonly Action<Type> _onPick;

        public ActionSearchDropdown(Action<Type> onPick) : base(new AdvancedDropdownState())
        {
            _onPick = onPick;
            minimumSize = new Vector2(280f, 360f);
        }

        /// <summary>Opens the popup under a GUI rect (e.g. the "Add Action" button).</summary>
        public static void Show(Rect guiRect, Action<Type> onPick) => new ActionSearchDropdown(onPick).Show(guiRect);

        protected override AdvancedDropdownItem BuildRoot()
        {
            var root = new AdvancedDropdownItem("Add Action");
            var categories = new Dictionary<string, AdvancedDropdownItem>();

            foreach (Type type in FsmEditorUtility.ActionTypes)
            {
                AdvancedDropdownItem parent = root;
                string path = "";
                foreach (string part in FsmEditorUtility.ActionCategory(type).Split('/'))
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

                parent.AddChild(new TypeItem(FsmEditorUtility.ActionName(type), type));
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
