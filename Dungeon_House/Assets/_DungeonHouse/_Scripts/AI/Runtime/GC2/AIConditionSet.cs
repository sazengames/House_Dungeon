// DEMON INCURSION AI: a named list of GC2 Conditions the behavior trees and state machines can
// check ("Check GC2 Conditions"). Put it on the AI (or a child) and give the GameObject a name,
// e.g. "Can Attack". Self = the AI character, Target = the task's target.
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace DemonIncursion.AI
{
    [AddComponentMenu("Demon Incursion/AI/AI Condition Set (GC2)")]
    public class AIConditionSet : MonoBehaviour
    {
        [Tooltip("Name the trees and machines use. Empty = this GameObject's name.")]
        [SerializeField] private string _setName = "";
        [SerializeField] private CheckMode _mode = CheckMode.And;
        [SerializeField] private ConditionList _conditions = new ConditionList();

        public string SetName => string.IsNullOrEmpty(_setName) ? gameObject.name : _setName;

        public bool Check(GameObject self, GameObject target)
        {
            if (_conditions.Length == 0)
                return true;
            Args args = new Args(self != null ? self : gameObject, target);
            return _conditions.Check(args, _mode);
        }
    }

    /// <summary>Finds GC2 Actions and AI Condition Sets on an AI by name.</summary>
    public static class GC2Lookup
    {
        /// <summary>The AI's root: its GC2 Character, else the top of the hierarchy.</summary>
        public static GameObject Root(Component component)
        {
            if (component == null)
                return null;
            GameCreator.Runtime.Characters.Character character =
                component.GetComponentInParent<GameCreator.Runtime.Characters.Character>();
            return character != null ? character.gameObject : component.transform.root.gameObject;
        }

        public static Actions FindActions(Component owner, string name)
        {
            GameObject root = Root(owner);
            if (root == null || string.IsNullOrEmpty(name))
                return null;

            Actions[] all = root.GetComponentsInChildren<Actions>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].gameObject.name, name, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            }

            return null;
        }

        public static AIConditionSet FindConditions(Component owner, string name)
        {
            GameObject root = Root(owner);
            if (root == null || string.IsNullOrEmpty(name))
                return null;

            AIConditionSet[] all = root.GetComponentsInChildren<AIConditionSet>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].SetName, name, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            }

            return null;
        }
    }
}
