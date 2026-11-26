// DEMON INCURSION: Loot Thief (Emerald AI ability).
// When it reaches its target, it steals random items from the target's GC2 Inventory bag
// (equipped items are safe) and runs away. Kill it to get the items back: they drop where it
// dies. If it gets away (Vanish), the items are gone. Puts "Robbed" on the target so GC2 can
// show a message.
// Create: Assets > Create > Emerald AI > Ability > Demon > Loot Thief
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using GameCreator.Runtime.Inventory;
using UnityEngine;
using Item = GameCreator.Runtime.Inventory.Item;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Loot Thief Ability", menuName = "Emerald AI/Ability/Demon/Loot Thief")]
    public class LootThiefAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public LootThiefData ThiefSettings = new LootThiefData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Robbed", Duration = 3f };
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            LootThiefData data = ThiefSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) return;

            Vector3 flat = target.position - Owner.transform.position;
            float height = Mathf.Abs(flat.y);
            flat.y = 0f;
            if (flat.magnitude > data.StealRange || height > 2f) return;
            if (Vector3.Angle(Owner.transform.forward, flat) > data.MaxAngle * 0.5f) return;

            // the grab itself can hurt and shove
            DemonHit.Apply(this, Owner, target.gameObject, flat, new DemonHitModules(KnockbackSettings, null, null, DamageSettings), null, 1f, null, false);

            Bag bag = target.GetComponent<Bag>();
            if (bag == null) bag = target.GetComponentInChildren<Bag>();
            if (bag == null) return;

            List<RuntimeItem> stolen = Steal(bag, data);
            if (stolen.Count == 0) return;

            DemonFx.Spawn(data.StealEffect, DemonHit.AimPoint(target), Quaternion.identity, data.StealEffectSeconds);
            DemonFx.Sound(data.StealSounds, target.position);
            EffectSettings.ApplyTo(target.gameObject, Owner);

            StolenLoot loot = Owner.GetComponent<StolenLoot>();
            if (loot == null) loot = Owner.AddComponent<StolenLoot>();
            loot.Add(bag, stolen, data);
            loot.Flee(target, data);
        }

        private static List<RuntimeItem> Steal(Bag bag, LootThiefData data)
        {
            List<RuntimeItem> candidates = new List<RuntimeItem>();
            HashSet<RuntimeItem> seen = new HashSet<RuntimeItem>();

            foreach (Cell cell in bag.Content.CellList)
            {
                RuntimeItem item = cell?.RootRuntimeItem;
                if (item == null || !seen.Add(item)) continue;
                if (data.SkipEquipped && bag.Equipment.IsEquipped(item)) continue;
                candidates.Add(item);
            }

            List<RuntimeItem> stolen = new List<RuntimeItem>();
            int count = Mathf.Max(1, data.ItemsToSteal);

            while (stolen.Count < count && candidates.Count > 0)
            {
                int index = UnityEngine.Random.Range(0, candidates.Count);
                RuntimeItem pick = candidates[index];
                candidates.RemoveAt(index);

                RuntimeItem removed = bag.Content.Remove(pick);
                if (removed != null) stolen.Add(removed);
            }

            return stolen;
        }
    }

    [Serializable]
    public class LootThiefData
    {
        [Tooltip("Has to be this close to steal, in metres")]
        public float StealRange = 2.5f;
        [Tooltip("Target has to be in front, within this angle")]
        public float MaxAngle = 120f;
        [Tooltip("Items taken per grab")]
        public int ItemsToSteal = 1;
        [Tooltip("Equipped items (weapon, armour, secure slot) can't be stolen")]
        public bool SkipEquipped = true;

        [Header("Getaway")]
        [Tooltip("Seconds it runs away after stealing. 0 = no fleeing")]
        public float FleeSeconds = 10f;
        [Tooltip("After fleeing, if still this far from the target, it escapes with the loot (despawns)")]
        public bool VanishAfterFleeing = true;
        public float VanishDistance = 15f;
        public GameObject VanishEffect;

        [Header("Loot")]
        [Tooltip("Stolen items drop where it dies")]
        public bool DropOnDeath = true;
        [Tooltip("Spread of the dropped items, in metres")]
        public float DropScatter = 0.8f;

        [Header("Effects")]
        public GameObject StealEffect;
        public float StealEffectSeconds = 1f;
        public List<AudioClip> StealSounds = new List<AudioClip>();
    }

    /// <summary>Holds what a Loot Thief took, drops it on death, and runs the getaway.</summary>
    [AddComponentMenu("")]
    public class StolenLoot : MonoBehaviour
    {
        private readonly List<RuntimeItem> m_Items = new List<RuntimeItem>();
        private Bag m_FromBag;
        private LootThiefData m_Data;
        private EmeraldSystem m_Emerald;
        private Coroutine m_Flee;
        private EmeraldBehaviors.BehaviorTypes m_Behavior;
        private bool m_Fleeing;

        public int Count => this.m_Items.Count;

        public void Add(Bag from, List<RuntimeItem> items, LootThiefData data)
        {
            this.m_FromBag = from;
            this.m_Data = data;
            this.m_Items.AddRange(items);

            this.m_Emerald = this.GetComponent<EmeraldSystem>();
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
            {
                this.m_Emerald.HealthComponent.OnDeath -= this.OnDeath;
                this.m_Emerald.HealthComponent.OnDeath += this.OnDeath;
            }
        }

        public void Flee(Transform from, LootThiefData data)
        {
            if (data.FleeSeconds <= 0f || this.m_Emerald == null) return;
            if (this.m_Flee != null) this.StopCoroutine(this.m_Flee);
            this.m_Flee = this.StartCoroutine(this.Getaway(from, data));
        }

        private IEnumerator Getaway(Transform from, LootThiefData data)
        {
            if (!this.m_Fleeing) this.m_Behavior = this.m_Emerald.BehaviorsComponent.CurrentBehaviorType;
            this.m_Fleeing = true;
            EmeraldAPI.Combat.FleeFromTarget(this.m_Emerald, from);

            yield return new WaitForSeconds(data.FleeSeconds);

            if (EmeraldBridge.IsDead(this.m_Emerald)) yield break;

            bool far = from == null || (from.position - this.transform.position).magnitude >= data.VanishDistance;
            if (data.VanishAfterFleeing && far && this.m_Items.Count > 0)
            {
                DemonFx.Spawn(data.VanishEffect, this.transform.position, Quaternion.identity, 3f);
                this.m_Items.Clear();
                this.gameObject.SetActive(false);
                yield break;
            }

            this.m_Emerald.BehaviorsComponent.CurrentBehaviorType = this.m_Behavior;
            this.m_Fleeing = false;
            this.m_Flee = null;
        }

        private void OnDeath()
        {
            if (this.m_Data == null || !this.m_Data.DropOnDeath) return;

            foreach (RuntimeItem item in this.m_Items)
            {
                Vector2 scatter = UnityEngine.Random.insideUnitCircle * this.m_Data.DropScatter;
                Vector3 point = this.transform.position + new Vector3(scatter.x, 0.2f, scatter.y);

                GameObject dropped = item.Item != null && item.Item.HasPrefab
                    ? Item.Drop(item, point, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f))
                    : null;

                // no world model: give it back instead of losing it
                if (dropped == null && this.m_FromBag != null) this.m_FromBag.Content.Add(item, true);
            }

            this.m_Items.Clear();
        }

        private void OnDisable()
        {
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null) this.m_Emerald.HealthComponent.OnDeath -= this.OnDeath;
            this.m_Flee = null;
            this.m_Fleeing = false;
        }
    }
}
