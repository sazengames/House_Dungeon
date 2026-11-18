// Demon Incursion State Machines (ported from SazenEngine for Game Creator 2).
using UnityEngine;

namespace DemonIncursion.StateMachines
{
    /// <summary>A reusable state machine design. Objects using it get their own copy at Play.</summary>
    [CreateAssetMenu(menuName = "Demon Incursion/State Machine Template", fileName = "New State Machine")]
    public class StateMachineTemplate : ScriptableObject
    {
        public FsmGraph graph = new FsmGraph();
    }
}
