// Demon Incursion Behavior Trees (ported from SazenEngine for Game Creator 2).
using System.Collections.Generic;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>
    /// Variables shared by every behavior tree in the game (Behavior Designer's "global variables"),
    /// e.g. an alarm flag or the squad's current target. Create it with
    /// Tools > Demon Incursion > AI > Behavior Trees > Create Global Variables (it must be called "AIBehaviorGlobals"
    /// and live in a Resources folder). Trees look here when a variable isn't found locally.
    /// In Play mode a copy is used, so the asset itself never changes.
    /// </summary>
    [CreateAssetMenu(menuName = "Demon Incursion/AI/Behavior Global Variables", fileName = ResourceName)]
    public class BehaviorGlobalVariables : ScriptableObject
    {
        public const string ResourceName = "AIBehaviorGlobals";

        [SerializeReference] private List<SharedVariable> _variables = new List<SharedVariable>();

        public List<SharedVariable> Variables => _variables;

        private static BehaviorGlobalVariables _runtime;
        private static bool _loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _runtime = null;
            _loaded = false;
        }

        /// <summary>The Play-mode copy of the global variables (null if there's no asset).</summary>
        public static BehaviorGlobalVariables Runtime
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    var asset = Resources.Load<BehaviorGlobalVariables>(ResourceName);
                    if (asset != null)
                        _runtime = Instantiate(asset);
                }

                return _runtime;
            }
        }

        public SharedVariable Find(string variableName)
        {
            for (int i = 0; i < _variables.Count; i++)
            {
                if (_variables[i] != null && _variables[i].Name == variableName)
                    return _variables[i];
            }

            return null;
        }

        /// <summary>Finds a global variable in Play mode. Null if there's none with that name.</summary>
        public static SharedVariable FindGlobal(string variableName)
        {
            BehaviorGlobalVariables globals = Runtime;
            return globals != null ? globals.Find(variableName) : null;
        }
    }
}
