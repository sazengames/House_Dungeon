// DEMON INCURSION AI: what the AI knows about a hit (GC2 doesn't report one, so this is filled
// from the attribute change plus the last GC2 Shooter shot when it hit this character).
using UnityEngine;

namespace DemonIncursion.AI
{
    public struct DamageInfo
    {
        public float Amount;
        public GameObject Instigator;
        public Vector3 Point;
        public Vector3 Direction;

        public DamageInfo(float amount, GameObject instigator = null)
        {
            Amount = amount;
            Instigator = instigator;
            Point = Vector3.zero;
            Direction = Vector3.zero;
        }
    }
}
