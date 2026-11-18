// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>A coloured box with a title drawn behind nodes in the graph editor (no effect at runtime).</summary>
    [Serializable]
    public class TaskGroup
    {
        public string title = "Group";
        public Rect rect = new Rect(0f, 0f, 300f, 200f);
        public Color color = new Color(0.3f, 0.5f, 0.8f, 0.18f);
    }

    /// <summary>
    /// A behavior tree, saved as an asset (Behavior Designer's "external tree"). One asset can be
    /// used by any number of AIs: each AI's <see cref="BehaviorTreeRunner"/> makes its own copy
    /// when it starts, so the asset itself is never changed in Play mode.
    /// Create one with Assets > Create > Demon Incursion > AI > Behavior Tree.
    /// </summary>
    [CreateAssetMenu(menuName = "Demon Incursion/AI/Behavior Tree", fileName = "New Behavior Tree", order = 0)]
    public class BehaviorTreeAsset : ScriptableObject
    {
        [TextArea(2, 6)]
        [SerializeField] private string _description = "";

        [SerializeReference] private EntryTask _entry = new EntryTask();

        [Tooltip("Tasks placed in the graph but not connected to the tree (they never run).")]
        [SerializeReference] private List<Task> _detached = new List<Task>();

        [SerializeReference] private List<SharedVariable> _variables = new List<SharedVariable>();

        [SerializeField, HideInInspector] private List<TaskGroup> _groups = new List<TaskGroup>();
        [SerializeField, HideInInspector] private Vector2 _viewPosition;
        [SerializeField, HideInInspector] private float _viewZoom = 1f;

        public string Description
        {
            get => _description;
            set => _description = value ?? "";
        }

        /// <summary>The root of the tree. Its single child is where the AI's behavior starts.</summary>
        public EntryTask Entry
        {
            get
            {
                if (_entry == null)
                    _entry = new EntryTask();
                return _entry;
            }
        }

        /// <summary>Convenience: the first task under the Entry (or null).</summary>
        public Task Root
        {
            get => Entry.Children.Count > 0 ? Entry.Children[0] : null;
            set
            {
                Entry.Children.Clear();
                if (value != null)
                    Entry.Children.Add(value);
            }
        }

        public List<Task> DetachedTasks => _detached;

        /// <summary>Editor: group boxes in the graph.</summary>
        public List<TaskGroup> Groups => _groups;

        /// <summary>Editor: where the graph view was panned / zoomed to.</summary>
        public Vector2 ViewPosition { get => _viewPosition; set => _viewPosition = value; }
        public float ViewZoom { get => _viewZoom <= 0f ? 1f : _viewZoom; set => _viewZoom = value; }

        /// <summary>The tree's own (local) variables. Each AI gets its own copy.</summary>
        public List<SharedVariable> Variables => _variables;

        public SharedVariable FindVariable(string variableName)
        {
            for (int i = 0; i < _variables.Count; i++)
            {
                if (_variables[i] != null && _variables[i].Name == variableName)
                    return _variables[i];
            }

            return null;
        }

        /// <summary>Adds a variable (or returns the existing one with that name).</summary>
        public T AddVariable<T>(string variableName) where T : SharedVariable, new()
        {
            if (FindVariable(variableName) is T existing)
                return existing;

            var variable = new T { Name = variableName };
            _variables.Add(variable);
            return variable;
        }

        /// <summary>Every task in the tree, including detached ones and tasks inside other tasks.</summary>
        public void GetAllTasks(List<Task> results)
        {
            Gather(Entry, results);
            for (int i = 0; i < _detached.Count; i++)
                Gather(_detached[i], results);
        }

        private static void Gather(Task task, List<Task> results)
        {
            if (task == null)
                return;

            results.Add(task);

            if (task is ParentTask parent)
            {
                for (int i = 0; i < parent.Children.Count; i++)
                    Gather(parent.Children[i], results);
            }

            var owned = new List<Task>();
            task.CollectOwnedTasks(owned);
            for (int i = 0; i < owned.Count; i++)
                Gather(owned[i], results);
        }

        private void OnEnable()
        {
            if (_entry == null)
                _entry = new EntryTask();
        }
    }
}
