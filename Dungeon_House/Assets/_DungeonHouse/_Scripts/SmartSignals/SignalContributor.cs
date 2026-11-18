using System;
using System.Collections.Generic;
using GameCreator.Runtime.Common;
using UnityEngine;

namespace SmartSignals
{
    public enum SignalValueKind { Number, Bool, Text, Object }

    /// <summary>
    /// One live answer to a signal: whenever the signal is read, this value is read fresh.
    /// </summary>
    [Serializable]
    public class SignalContribution : ISignalProvider
    {
        [SerializeField] private Signal m_Signal;

        [Tooltip("Optional. Lets this object answer the same signal more than once, e.g. helmet and chest")]
        [SerializeField] private string m_Key = string.Empty;

        [SerializeField] private SignalValueKind m_Kind = SignalValueKind.Number;

        [SerializeField] private PropertyGetDecimal m_Number = new PropertyGetDecimal();
        [SerializeField] private PropertyGetBool m_Bool = new PropertyGetBool();
        [SerializeField] private PropertyGetString m_Text = new PropertyGetString();
        [SerializeField] private PropertyGetGameObject m_Object = new PropertyGetGameObject();

        [NonSerialized] private GameObject m_Owner;
        [NonSerialized] private Args m_Args;

        public Signal Signal => this.m_Signal;
        public GameObject Owner => this.m_Owner;
        public string Key => this.m_Key ?? string.Empty;

        internal void Bind(GameObject owner)
        {
            this.m_Owner = owner;
            this.m_Args = new Args(owner);
        }

        public object GetValue()
        {
            switch (this.m_Kind)
            {
                case SignalValueKind.Number: return this.m_Number.Get(this.m_Args);
                case SignalValueKind.Bool: return this.m_Bool.Get(this.m_Args);
                case SignalValueKind.Text: return this.m_Text.Get(this.m_Args);
                default: return this.m_Object.Get(this.m_Args);
            }
        }
    }

    /// <summary>
    /// Answers one or more Smart Signals with live values while this object is active. Read a
    /// signal with Sum, Max, All, Any and so on to combine the answers of every contributor.
    /// Example: every armor piece answers "armor" with its value, and the player reads Sum.
    /// </summary>
    [AddComponentMenu("Game Creator/Visual Scripting/Signal Contributor")]
    public class SignalContributor : MonoBehaviour
    {
        [SerializeField] private List<SignalContribution> m_Contributions = new List<SignalContribution>();

        private void OnEnable()
        {
            foreach (SignalContribution contribution in this.m_Contributions)
            {
                if (contribution == null) continue;
                contribution.Bind(this.gameObject);
                SignalHub.AddProvider(contribution.Signal.Value, contribution.Signal.ToString(), contribution);
            }
        }

        private void OnDisable()
        {
            foreach (SignalContribution contribution in this.m_Contributions)
            {
                if (contribution == null) continue;
                SignalHub.RemoveProvider(contribution.Signal.Value, contribution);
            }
        }
    }
}
