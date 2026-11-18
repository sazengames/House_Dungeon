// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees.EditorTools
{
    /// <summary>
    /// Structural edits on a tree asset used by the graph editor: connecting, disconnecting,
    /// deleting, ordering children by position, and auto layout. Each public edit records Undo.
    /// </summary>
    public static class GraphOps
    {
        public const float NodeWidth = 190f;
        public const float LayoutGapX = 30f;
        public const float LayoutGapY = 120f;

        // ---------- Queries ----------

        /// <summary>Every task drawn as a node: the Entry tree plus detached roots and their subtrees.</summary>
        public static void GetNodes(BehaviorTreeAsset asset, List<Task> results)
        {
            results.Clear();
            AddSubtree(asset.Entry, results);
            for (int i = 0; i < asset.DetachedTasks.Count; i++)
                AddSubtree(asset.DetachedTasks[i], results);
        }

        private static void AddSubtree(Task task, List<Task> results)
        {
            if (task == null || results.Contains(task))
                return;

            results.Add(task);
            if (task is ParentTask parent)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                    AddSubtree(parent.Children[i], results);
            }
        }

        /// <summary>The task's parent in the graph (null for the Entry and detached roots).</summary>
        public static ParentTask FindParent(BehaviorTreeAsset asset, Task task)
        {
            var nodes = new List<Task>();
            GetNodes(asset, nodes);
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] is ParentTask parent && parent.Children.Contains(task))
                    return parent;
            }

            return null;
        }

        /// <summary>True if <paramref name="descendant"/> is <paramref name="ancestor"/> or under it.</summary>
        public static bool IsInSubtree(Task ancestor, Task descendant)
        {
            if (ancestor == null || descendant == null)
                return false;

            if (ancestor == descendant)
                return true;

            if (ancestor is ParentTask parent)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                {
                    if (IsInSubtree(parent.Children[i], descendant))
                        return true;
                }
            }

            return false;
        }

        /// <summary>True if the task is hidden because an ancestor is collapsed.</summary>
        public static bool IsHiddenByCollapse(BehaviorTreeAsset asset, Task task)
        {
            ParentTask parent = FindParent(asset, task);
            while (parent != null)
            {
                if (parent.Collapsed)
                    return true;
                parent = FindParent(asset, parent);
            }

            return false;
        }

        public static int CountDescendants(Task task)
        {
            if (!(task is ParentTask parent))
                return 0;

            int count = 0;
            for (int i = 0; i < parent.Children.Count; i++)
            {
                if (parent.Children[i] != null)
                    count += 1 + CountDescendants(parent.Children[i]);
            }

            return count;
        }

        /// <summary>Why <paramref name="child"/> can't go under <paramref name="parent"/>, or null if it can.</summary>
        public static string CanConnect(Task parent, Task child)
        {
            if (!(parent is ParentTask))
                return "Only composites, decorators and the Entry can have children.";
            if (child == null || child is EntryTask)
                return "The Entry can't be a child.";
            if (parent == child)
                return "A task can't be its own child.";
            if (IsInSubtree(child, parent))
                return "That would make a loop.";
            return null;
        }

        // ---------- Edits ----------

        public static void Record(BehaviorTreeAsset asset, string action)
        {
            Undo.RegisterCompleteObjectUndo(asset, action);
        }

        public static void MarkDirty(BehaviorTreeAsset asset)
        {
            EditorUtility.SetDirty(asset);
        }

        /// <summary>Creates a task of <paramref name="type"/> at a position, connected under <paramref name="parent"/> (or detached).</summary>
        public static Task CreateTask(BehaviorTreeAsset asset, Type type, Vector2 position, ParentTask parent)
        {
            Record(asset, "Add Task");

            var task = (Task)Activator.CreateInstance(type);
            task.Position = position;

            if (parent != null && CanConnect(parent, task) == null)
                AttachUnder(asset, parent, task);
            else
                asset.DetachedTasks.Add(task);

            MarkDirty(asset);
            return task;
        }

        /// <summary>Puts <paramref name="child"/> under <paramref name="parent"/>, taking it from wherever it was.</summary>
        public static bool Connect(BehaviorTreeAsset asset, ParentTask parent, Task child)
        {
            if (CanConnect(parent, child) != null)
                return false;

            Record(asset, "Connect Tasks");
            AttachUnder(asset, parent, child);
            MarkDirty(asset);
            return true;
        }

        private static void AttachUnder(BehaviorTreeAsset asset, ParentTask parent, Task child)
        {
            RemoveFromGraph(asset, child);

            // A single-child parent (decorator, Entry) swaps its old child out to the side
            if (parent.Children.Count >= parent.MaxChildren)
            {
                Task old = parent.Children[parent.Children.Count - 1];
                parent.Children.RemoveAt(parent.Children.Count - 1);
                if (old != null)
                    asset.DetachedTasks.Add(old);
            }

            parent.Children.Add(child);
            SortChildren(parent);
        }

        /// <summary>Takes a task off its parent; it (and its subtree) stays in the graph, unconnected.</summary>
        public static void Disconnect(BehaviorTreeAsset asset, Task child)
        {
            ParentTask parent = FindParent(asset, child);
            if (parent == null)
                return;

            Record(asset, "Disconnect Task");
            parent.Children.Remove(child);
            asset.DetachedTasks.Add(child);
            MarkDirty(asset);
        }

        /// <summary>Deletes tasks. Their children stay in the graph, unconnected. The Entry can't be deleted.</summary>
        public static void Delete(BehaviorTreeAsset asset, ICollection<Task> tasks)
        {
            Record(asset, "Delete Tasks");

            foreach (Task task in tasks)
            {
                if (task == null || task is EntryTask)
                    continue;

                ParentTask parent = FindParent(asset, task);
                RemoveFromGraph(asset, task);

                if (task is ParentTask taskParent)
                {
                    foreach (Task child in taskParent.Children)
                    {
                        if (child != null && !tasks.Contains(child))
                            asset.DetachedTasks.Add(child);
                    }

                    taskParent.Children.Clear();
                }

                if (parent != null)
                    SortChildren(parent);
            }

            MarkDirty(asset);
        }

        private static void RemoveFromGraph(BehaviorTreeAsset asset, Task task)
        {
            asset.DetachedTasks.Remove(task);
            ParentTask parent = FindParent(asset, task);
            if (parent != null)
                parent.Children.Remove(task);
        }

        /// <summary>Orders children by X position: left runs first.</summary>
        public static void SortChildren(ParentTask parent)
        {
            if (parent == null || parent.Children.Count < 2)
                return;

            // Stable insertion sort (keeps the current order for equal X)
            List<Task> children = parent.Children;
            for (int i = 1; i < children.Count; i++)
            {
                Task key = children[i];
                float x = key != null ? key.Position.x : float.MaxValue;
                int j = i - 1;
                while (j >= 0 && (children[j] != null ? children[j].Position.x : float.MaxValue) > x)
                {
                    children[j + 1] = children[j];
                    j--;
                }

                children[j + 1] = key;
            }
        }

        /// <summary>Re-sorts the parents of these tasks after they were moved.</summary>
        public static void SortParentsOf(BehaviorTreeAsset asset, IEnumerable<Task> moved)
        {
            foreach (Task task in moved)
                SortChildren(FindParent(asset, task));
        }

        // ---------- Auto layout ----------

        /// <summary>Lays the Entry tree out neatly top-down, and stacks detached trees to its right.</summary>
        public static void AutoLayout(BehaviorTreeAsset asset, Func<Task, float> heightOf)
        {
            Record(asset, "Auto Layout");

            Vector2 origin = asset.Entry.Position;
            float width = Measure(asset.Entry);
            Place(asset.Entry, origin.x + NodeWidth * 0.5f - width * 0.5f, origin.y, heightOf);

            float x = origin.x + width * 0.5f + 160f;
            foreach (Task detached in asset.DetachedTasks)
            {
                if (detached == null)
                    continue;

                float w = Measure(detached);
                Place(detached, x, origin.y, heightOf);
                x += w + 80f;
            }

            MarkDirty(asset);
        }

        private static float Measure(Task task)
        {
            if (!(task is ParentTask parent) || parent.Collapsed || parent.Children.Count == 0)
                return NodeWidth;

            float total = 0f;
            int count = 0;
            for (int i = 0; i < parent.Children.Count; i++)
            {
                if (parent.Children[i] == null)
                    continue;

                total += Measure(parent.Children[i]);
                count++;
            }

            if (count == 0)
                return NodeWidth;

            total += (count - 1) * LayoutGapX;
            return Mathf.Max(NodeWidth, total);
        }

        private static void Place(Task task, float left, float y, Func<Task, float> heightOf)
        {
            float width = Measure(task);
            task.Position = new Vector2(left + width * 0.5f - NodeWidth * 0.5f, y);

            if (!(task is ParentTask parent) || parent.Collapsed)
                return;

            float childrenWidth = 0f;
            int count = 0;
            foreach (Task child in parent.Children)
            {
                if (child == null)
                    continue;
                childrenWidth += Measure(child);
                count++;
            }

            if (count == 0)
                return;

            childrenWidth += (count - 1) * LayoutGapX;
            float x = left + (width - childrenWidth) * 0.5f;
            float childY = y + Mathf.Max(70f, heightOf != null ? heightOf(task) : 70f) + LayoutGapY * 0.6f;

            foreach (Task child in parent.Children)
            {
                if (child == null)
                    continue;

                Place(child, x, childY, heightOf);
                x += Measure(child) + LayoutGapX;
            }
        }

        // ---------- Validation ----------

        /// <summary>A short problem description for the node, or null if it looks fine.</summary>
        public static string Validate(BehaviorTreeAsset asset, Task task)
        {
            if (task is EntryTask entry)
                return entry.Children.Count == 0 ? "Connect a task under the Entry to give the tree something to do." : null;

            if (task is CompositeTask composite && composite.Children.Count == 0)
                return "This composite has no children.";

            if (task is DecoratorTask decorator && decorator.Children.Count == 0)
                return "This decorator needs one child.";

            if (task is BehaviorTreeReference reference && reference.tree == null)
                return "No tree assigned.";

            if (task is BehaviorTreeReference self && self.tree == asset)
                return "A tree can't reference itself.";

            if (task is ConditionalEvaluator evaluator && evaluator.condition == null)
                return "Pick a condition.";

            string missing = FindMissingVariable(asset, task);
            if (missing != null)
                return missing;

            return null;
        }

        private static string FindMissingVariable(BehaviorTreeAsset asset, Task task)
        {
            for (Type type = task.GetType(); type != null && type != typeof(object); type = type.BaseType)
            {
                foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                                                      System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (!typeof(SharedVariable).IsAssignableFrom(field.FieldType))
                        continue;

                    if (!(field.GetValue(task) is SharedVariable setting) || !setting.IsShared)
                        continue;

                    if (string.IsNullOrEmpty(setting.Name))
                        return $"'{ObjectNames.NicifyVariableName(field.Name)}' is set to use a variable, but none is picked.";

                    SharedVariable variable = asset.FindVariable(setting.Name);
                    if (variable == null)
                    {
                        var globals = Resources.Load<BehaviorGlobalVariables>(BehaviorGlobalVariables.ResourceName);
                        variable = globals != null ? globals.Find(setting.Name) : null;
                    }

                    if (variable == null)
                        return $"Variable '{setting.Name}' doesn't exist.";

                    if (!field.FieldType.IsInstanceOfType(variable))
                        return $"Variable '{setting.Name}' is the wrong type for '{ObjectNames.NicifyVariableName(field.Name)}'.";
                }
            }

            return null;
        }
    }
}
