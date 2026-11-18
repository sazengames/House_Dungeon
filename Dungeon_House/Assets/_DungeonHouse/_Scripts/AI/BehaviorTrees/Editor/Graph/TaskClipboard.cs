// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// Copy / paste / duplicate for graph tasks. Copies are deep (Unity serialization clones the
    /// [SerializeReference] graph); children that weren't selected are left out; pasted tasks get new IDs.
    /// </summary>
    public class TaskClipboard : ScriptableObject
    {
        [SerializeReference] public List<Task> roots = new List<Task>();

        private static TaskClipboard _current;

        public static bool HasContent => _current != null && _current.roots.Count > 0;

        /// <summary>Stores copies of the selected tasks (the Entry is skipped).</summary>
        public static void Copy(BehaviorTreeAsset asset, ICollection<Task> selection)
        {
            TaskClipboard copy = MakeCopy(asset, selection);
            if (copy == null)
                return;

            if (_current != null)
                DestroyImmediate(_current);
            _current = copy;
        }

        /// <summary>Fresh copies of the clipboard, ready to add to a tree (new IDs).</summary>
        public static List<Task> PasteCopies()
        {
            if (!HasContent)
                return new List<Task>();

            TaskClipboard clone = Instantiate(_current);
            clone.hideFlags = HideFlags.HideAndDontSave;
            var results = new List<Task>(clone.roots);
            foreach (Task task in results)
                RegenerateIds(task, new HashSet<object>());
            DestroyImmediate(clone);
            return results;
        }

        /// <summary>Copies of the selection with new IDs, without touching the clipboard.</summary>
        public static List<Task> Duplicate(BehaviorTreeAsset asset, ICollection<Task> selection)
        {
            TaskClipboard copy = MakeCopy(asset, selection);
            if (copy == null)
                return new List<Task>();

            var results = new List<Task>(copy.roots);
            foreach (Task task in results)
                RegenerateIds(task, new HashSet<object>());
            DestroyImmediate(copy);
            return results;
        }

        private static TaskClipboard MakeCopy(BehaviorTreeAsset asset, ICollection<Task> selection)
        {
            var ids = new HashSet<string>();
            var topLevel = new List<Task>();

            foreach (Task task in selection)
            {
                if (task == null || task is EntryTask)
                    continue;
                ids.Add(task.Id);
            }

            foreach (Task task in selection)
            {
                if (task == null || task is EntryTask)
                    continue;

                ParentTask parent = GraphOps.FindParent(asset, task);
                if (parent == null || !ids.Contains(parent.Id))
                    topLevel.Add(task);
            }

            if (topLevel.Count == 0)
                return null;

            // Put the originals in a holder, clone the holder (deep copy), then empty the original holder
            var holder = CreateInstance<TaskClipboard>();
            holder.hideFlags = HideFlags.HideAndDontSave;
            holder.roots.AddRange(topLevel);

            TaskClipboard clone = Instantiate(holder);
            clone.hideFlags = HideFlags.HideAndDontSave;
            holder.roots.Clear();
            DestroyImmediate(holder);

            foreach (Task task in clone.roots)
                Prune(task, ids);

            return clone;
        }

        /// <summary>Removes children that weren't part of the selection.</summary>
        private static void Prune(Task task, HashSet<string> ids)
        {
            if (!(task is ParentTask parent))
                return;

            parent.Children.RemoveAll(child => child == null || !ids.Contains(child.Id));
            foreach (Task child in parent.Children)
                Prune(child, ids);
        }

        /// <summary>New IDs for a task and every task it owns (children, nested conditions, stacked tasks).</summary>
        private static void RegenerateIds(Task task, HashSet<object> visited)
        {
            if (task == null || !visited.Add(task))
                return;

            task.RegenerateId();

            for (System.Type type = task.GetType(); type != null && type != typeof(object); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    object value = field.GetValue(task);
                    if (value is Task nested)
                    {
                        RegenerateIds(nested, visited);
                    }
                    else if (value is IList list && !(value is string))
                    {
                        foreach (object item in list)
                        {
                            if (item is Task listed)
                                RegenerateIds(listed, visited);
                        }
                    }
                }
            }
        }
    }
}
