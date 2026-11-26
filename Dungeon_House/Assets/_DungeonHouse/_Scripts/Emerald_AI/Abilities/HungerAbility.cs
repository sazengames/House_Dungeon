// DEMON INCURSION: Hunger (Emerald AI ability).
// Walks to the nearest corpse, feeds on it (the body is used up, so it can't be raised), heals
// and grows stronger and bigger. Stacks up to a limit, so don't leave bodies around it.
// Create: Assets > Create > Emerald AI > Ability > Demon > Hunger
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Hunger Ability", menuName = "Emerald AI/Ability/Demon/Hunger")]
    public class HungerAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public HungerData HungerSettings = new HungerData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Gorged", Duration = 0f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            EmeraldSystem emerald = Owner.GetComponent<EmeraldSystem>();
            if (emerald == null) return;

            HungerStacks stacks = Owner.GetComponent<HungerStacks>();
            if (stacks == null) stacks = Owner.AddComponent<HungerStacks>();
            if (stacks.Feeding || stacks.Count >= HungerSettings.MaxStacks) return;

            EmeraldSystem corpse = this.NearestCorpse(emerald);
            if (corpse == null) return;

            emerald.StartCoroutine(this.Feed(emerald, stacks, corpse));
        }

        private EmeraldSystem NearestCorpse(EmeraldSystem self)
        {
            EmeraldSystem best = null;
            float bestDistance = HungerSettings.SearchRadius * HungerSettings.SearchRadius;

            foreach (EmeraldSystem ai in UnityEngine.Object.FindObjectsByType<EmeraldSystem>(FindObjectsSortMode.None))
            {
                if (ai == null || ai == self || !ai.gameObject.activeInHierarchy || !EmeraldBridge.IsDead(ai)) continue;
                if (ai.GetComponent<EatenMarker>() != null) continue;

                float distance = (ai.transform.position - self.transform.position).sqrMagnitude;
                if (distance < bestDistance) { best = ai; bestDistance = distance; }
            }

            return best;
        }

        private IEnumerator Feed(EmeraldSystem self, HungerStacks stacks, EmeraldSystem corpse)
        {
            HungerData data = HungerSettings;
            stacks.Feeding = true;
            corpse.gameObject.AddComponent<EatenMarker>(); // claimed

            // walk to the body
            float walk = 0f;
            while (walk < data.MaxWalkTime && corpse != null && self != null && !EmeraldBridge.IsDead(self))
            {
                if ((corpse.transform.position - self.transform.position).magnitude <= data.EatDistance) break;
                if (self.m_NavMeshAgent != null && self.m_NavMeshAgent.isOnNavMesh) self.m_NavMeshAgent.SetDestination(corpse.transform.position);

                walk += 0.25f;
                yield return new WaitForSeconds(0.25f);
            }

            if (self == null || corpse == null || EmeraldBridge.IsDead(self) ||
                (corpse.transform.position - self.transform.position).magnitude > data.EatDistance + 0.5f)
            {
                if (stacks != null) stacks.Feeding = false;
                if (corpse != null) UnityEngine.Object.Destroy(corpse.GetComponent<EatenMarker>());
                yield break;
            }

            // feed
            DemonHit.Hold(self, true);
            DemonHit.FaceTowards(self.gameObject, corpse.transform.position, 999f);
            DemonFx.Spawn(data.FeedEffect, corpse.transform.position, Quaternion.identity, data.EatTime + 0.5f);

            float eat = 0f;
            float nextSound = 0f;
            while (eat < data.EatTime)
            {
                if (self == null || EmeraldBridge.IsDead(self) || self.AnimationComponent.IsGettingHit && data.InterruptedByHits)
                {
                    if (self != null) DemonHit.Hold(self, false);
                    if (stacks != null) stacks.Feeding = false;
                    yield break;
                }

                if (eat >= nextSound) { DemonFx.Sound(data.FeedSounds, self.transform.position); nextSound += 0.6f; }
                eat += Time.deltaTime;
                yield return null;
            }

            DemonHit.Hold(self, false);

            // the body is gone
            if (corpse != null) corpse.gameObject.SetActive(false);

            EmeraldHealth health = self.HealthComponent;
            if (health != null)
            {
                int max = health.StartingHealth + data.MaxHealthPerStack;
                int heal = Mathf.RoundToInt(max * data.HealPercent / 100f);
                EmeraldAPI.Health.UpdateHealth(self, max, Mathf.Min(max, health.CurrentHealth + heal));
            }

            stacks.Count++;
            stacks.Feeding = false;
            EmeraldCombatModifiers.Get(self.gameObject, true).AddTimed(Scaled(data.BuffPerStack, stacks.Count), 0f, "Hunger");
            self.transform.localScale = stacks.BaseScale * (1f + data.GrowPerStack * stacks.Count);

            DemonFx.Spawn(data.GrowEffect, self.transform.position, Quaternion.identity, 2f);
            if (!string.IsNullOrEmpty(EffectSettings.EffectName)) DemonEffects.Apply(self.gameObject, EffectSettings.EffectName, 9999f, self.gameObject);
        }

        private static CombatModifierValues Scaled(CombatModifierValues one, int stacks)
        {
            CombatModifierValues total = new CombatModifierValues();
            for (int i = 0; i < stacks; i++) total.Stack(one);
            return total;
        }
    }

    [Serializable]
    public class HungerData
    {
        [Tooltip("Looks for corpses within this many metres")]
        public float SearchRadius = 15f;
        public float EatDistance = 1.6f;
        [Tooltip("Gives up walking to the body after this many seconds")]
        public float MaxWalkTime = 6f;
        [Tooltip("Seconds of feeding")]
        public float EatTime = 2.5f;
        [Tooltip("Getting hit stops the meal")]
        public bool InterruptedByHits = true;
        public int MaxStacks = 3;
        [Tooltip("Percent of max health healed per meal")]
        [Range(0f, 100f)] public float HealPercent = 40f;
        public int MaxHealthPerStack = 20;
        [Tooltip("Added per stack (stacks multiply)")]
        public CombatModifierValues BuffPerStack = new CombatModifierValues { DamageMultiplier = 1.2f, DamageTakenMultiplier = 0.9f };
        [Tooltip("Size increase per stack (0.1 = 10% bigger)")]
        public float GrowPerStack = 0.1f;
        public GameObject FeedEffect;
        public GameObject GrowEffect;
        public List<AudioClip> FeedSounds = new List<AudioClip>();
    }

    [AddComponentMenu("")]
    public class HungerStacks : MonoBehaviour
    {
        public int Count;
        public bool Feeding;
        public Vector3 BaseScale;

        private void Awake() => this.BaseScale = this.transform.localScale;

        private void OnDisable()
        {
            // a respawned AI starts hungry again
            this.Count = 0;
            this.Feeding = false;
            this.transform.localScale = this.BaseScale;
            EmeraldCombatModifiers modifiers = EmeraldCombatModifiers.Get(this.gameObject);
            if (modifiers != null) modifiers.RemoveTimed("Hunger");
        }
    }

    /// <summary>Marks a corpse as eaten (can't be eaten or raised again).</summary>
    [AddComponentMenu("")]
    public class EatenMarker : MonoBehaviour { }
}
