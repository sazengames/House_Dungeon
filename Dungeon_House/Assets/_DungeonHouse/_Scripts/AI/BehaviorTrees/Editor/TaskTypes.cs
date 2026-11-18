// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>Finds task and variable types for the Add menus.</summary>
    public static class TaskTypes
    {
        private static List<Type> _taskTypes;
        private static List<Type> _variableTypes;

        public static IReadOnlyList<Type> AllTaskTypes
        {
            get
            {
                if (_taskTypes == null)
                {
                    _taskTypes = TypeCache.GetTypesDerivedFrom<Task>()
                        .Where(IsCreatable)
                        .Where(t => t.GetCustomAttribute<HideInTaskMenuAttribute>() == null)
                        .OrderBy(t => GetCategory(t)).ThenBy(t => t.Name)
                        .ToList();
                }

                return _taskTypes;
            }
        }

        public static IReadOnlyList<Type> AllVariableTypes
        {
            get
            {
                if (_variableTypes == null)
                {
                    _variableTypes = TypeCache.GetTypesDerivedFrom<SharedVariable>()
                        .Where(IsCreatable)
                        .OrderBy(t => t.Name)
                        .ToList();
                }

                return _variableTypes;
            }
        }

        public static string GetCategory(Type type)
        {
            var attribute = type.GetCustomAttribute<TaskCategoryAttribute>();
            if (attribute != null)
                return attribute.Category;

            if (typeof(CompositeTask).IsAssignableFrom(type)) return "Composites";
            if (typeof(DecoratorTask).IsAssignableFrom(type)) return "Decorators";
            if (typeof(ConditionalTask).IsAssignableFrom(type)) return "Conditionals";
            return "Actions";
        }

        public static string GetDescription(Type type)
        {
            var attribute = type.GetCustomAttribute<TaskDescriptionAttribute>();
            return attribute != null ? attribute.Description : "";
        }

        public static string Nicify(Type type) => ObjectNames.NicifyVariableName(type.Name);

        /// <summary>Variable type name without the "Shared" prefix: SharedFloat → Float.</summary>
        public static string VariableTypeLabel(Type type)
        {
            string name = type.Name;
            return name.StartsWith("Shared") ? name.Substring(6) : name;
        }

        /// <summary>Shows a menu of task types (optionally limited to <paramref name="baseType"/>) and calls <paramref name="onPick"/>.</summary>
        public static void ShowTaskMenu(Type baseType, Action<Type> onPick)
        {
            var menu = new GenericMenu();

            foreach (Type type in AllTaskTypes)
            {
                if (baseType != null && !baseType.IsAssignableFrom(type))
                    continue;

                Type captured = type;
                menu.AddItem(new GUIContent($"{GetCategory(type)}/{Nicify(type)}", GetDescription(type)), false, () => onPick(captured));
            }

            if (menu.GetItemCount() == 0)
                menu.AddDisabledItem(new GUIContent("No task types"));

            menu.ShowAsContext();
        }

        public static void ShowVariableMenu(Action<Type> onPick)
        {
            var menu = new GenericMenu();
            foreach (Type type in AllVariableTypes)
            {
                Type captured = type;
                menu.AddItem(new GUIContent(VariableTypeLabel(type)), false, () => onPick(captured));
            }

            menu.ShowAsContext();
        }

        private static bool IsCreatable(Type type) =>
            !type.IsAbstract && !type.IsGenericTypeDefinition && type.GetConstructor(Type.EmptyTypes) != null;
    }
}
