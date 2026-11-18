// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System;
using System.Collections.Generic;
using GameCreator.Runtime.Characters;
using DemonIncursion.AI;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>
    /// A value a task setting can hold directly, or take from a named variable (Behavior Designer's
    /// "shared variables"). Variables live in the tree asset (local), in the Global Variables asset
    /// (global), or are overridden per AI on its Behavior Tree Runner.
    ///
    /// In a task: <c>public SharedFloat waitTime = 1f;</c>. If the field is set to use a variable,
    /// the runner swaps in that variable when the AI starts, so reading <c>waitTime.Value</c> is free.
    /// </summary>
    [Serializable]
    public abstract class SharedVariable
    {
        [SerializeField] private string _name = "";
        [SerializeField] private bool _isShared;

        /// <summary>The variable's name (in a tree's variable list), or the variable a task setting uses.</summary>
        public string Name
        {
            get => _name;
            set => _name = value ?? "";
        }

        /// <summary>On a task setting: true = use the variable called <see cref="Name"/>, false = use this setting's own value.</summary>
        public bool IsShared
        {
            get => _isShared;
            set => _isShared = value;
        }

        public abstract Type ValueType { get; }

        /// <summary>The value as object (boxes value types; for tools and debugging, not hot paths).</summary>
        public abstract object BoxedValue { get; set; }

        /// <summary>The value changed.</summary>
        public event Action<SharedVariable> Changed;

        protected void NotifyChanged() => Changed?.Invoke(this);

        /// <summary>A copy with the same name and value, and no listeners.</summary>
        public SharedVariable CloneVariable()
        {
            var copy = (SharedVariable)MemberwiseClone();
            copy.Changed = null;
            return copy;
        }

        public override string ToString()
        {
            if (_isShared)
                return string.IsNullOrEmpty(_name) ? "(no variable)" : _name;

            object value = BoxedValue;
            if (value is UnityEngine.Object unityObject)
                return unityObject != null ? unityObject.name : "None";

            return value != null ? value.ToString() : "None";
        }
    }

    [Serializable]
    public abstract class SharedVariable<T> : SharedVariable
    {
        [SerializeField] protected T _value;

        public T Value
        {
            get => _value;
            set
            {
                if (EqualityComparer<T>.Default.Equals(_value, value))
                    return;

                _value = value;
                NotifyChanged();
            }
        }

        public override Type ValueType => typeof(T);

        public override object BoxedValue
        {
            get => _value;
            set => Value = value is T typed ? typed : default;
        }
    }

    [Serializable] public class SharedBool : SharedVariable<bool>
    {
        public static implicit operator SharedBool(bool value) => new SharedBool { _value = value };
    }

    [Serializable] public class SharedInt : SharedVariable<int>
    {
        public static implicit operator SharedInt(int value) => new SharedInt { _value = value };
    }

    [Serializable] public class SharedFloat : SharedVariable<float>
    {
        public static implicit operator SharedFloat(float value) => new SharedFloat { _value = value };

        public override string ToString() => IsShared ? base.ToString() : _value.ToString("0.##");
    }

    [Serializable] public class SharedString : SharedVariable<string>
    {
        public static implicit operator SharedString(string value) => new SharedString { _value = value };

        public override string ToString() => IsShared ? base.ToString() : $"\"{_value}\"";
    }

    [Serializable] public class SharedVector2 : SharedVariable<Vector2>
    {
        public static implicit operator SharedVector2(Vector2 value) => new SharedVector2 { _value = value };
    }

    [Serializable] public class SharedVector3 : SharedVariable<Vector3>
    {
        public static implicit operator SharedVector3(Vector3 value) => new SharedVector3 { _value = value };
    }

    [Serializable] public class SharedGameObject : SharedVariable<GameObject>
    {
        public static implicit operator SharedGameObject(GameObject value) => new SharedGameObject { _value = value };
    }

    [Serializable] public class SharedTransform : SharedVariable<Transform>
    {
        public static implicit operator SharedTransform(Transform value) => new SharedTransform { _value = value };
    }

    [Serializable] public class SharedCharacter : SharedVariable<Character>
    {
        public static implicit operator SharedCharacter(Character value) => new SharedCharacter { _value = value };
    }

    [Serializable] public class SharedObject : SharedVariable<UnityEngine.Object>
    {
        public static implicit operator SharedObject(UnityEngine.Object value) => new SharedObject { _value = value };
    }
}
