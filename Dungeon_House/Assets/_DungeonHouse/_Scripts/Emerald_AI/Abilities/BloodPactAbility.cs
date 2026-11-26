// DEMON INCURSION: Blood Pact (Emerald AI ability).
// Pays with its own health to heal the most hurt ally nearby. Kill the healer, or let it
// bleed itself out.
// Create: Assets > Create > Emerald AI > Ability > Demon > Blood Pact
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Blood Pact Ability", menuName = "Emerald AI/Ability/Demon/Blood Pact")]
    public class BloodPactAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public BloodPactData PactSettings = new BloodPactData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            BloodPactData data = PactSettings;
            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            if (caster == null || caster.HealthComponent == null) return;

            EmeraldSystem patient = null;
            float lowest = data.OnlyBelowPercent / 100f;

            foreach (Transform root in DemonHit.InRadius(Owner, Owner.transform.position, data.Radius, false))
            {
                if (!DemonHit.IsFriendly(Owner, root)) continue;
                EmeraldSystem ai = root.GetComponent<EmeraldSystem>();
                if (ai == null || ai == caster || EmeraldBridge.IsDead(ai) || ai.HealthComponent == null) continue;

                float percent = ai.HealthComponent.StartingHealth > 0
                    ? ai.HealthComponent.CurrentHealth / (float) ai.HealthComponent.StartingHealth
                    : 1f;
                if (percent < lowest) { lowest = percent; patient = ai; }
            }

            if (patient == null) return;

            EmeraldHealth mine = caster.HealthComponent;
            int cost = Mathf.Max(1, Mathf.RoundToInt(mine.CurrentHealth * data.CostPercent / 100f));
            if (!data.CanKillSelf) cost = Mathf.Min(cost, mine.CurrentHealth - 1);
            if (cost <= 0) return;

            EmeraldHealth theirs = patient.HealthComponent;
            int heal = Mathf.RoundToInt(theirs.StartingHealth * data.HealPercent / 100f);

            mine.Damage(cost, null, 0, false);
            EmeraldAPI.Health.UpdateHealth(patient, theirs.StartingHealth, Mathf.Min(theirs.StartingHealth, theirs.CurrentHealth + heal));

            DemonFx.Spawn(data.HealEffect, patient.transform.position + Vector3.up, Quaternion.identity, 2f);
            DemonFx.Sound(data.PactSounds, Owner.transform.position);

            if (data.ShowLine) caster.StartCoroutine(Flash(caster.transform, patient.transform, data));
        }

        private static IEnumerator Flash(Transform from, Transform to, BloodPactData data)
        {
            DemonLine line = DemonLine.Create("Blood Pact", data.Line).RemoveAfter(1f);
            float t = 0f;
            while (t < 0.6f && from != null && to != null)
            {
                line.Set(from.position + Vector3.up * 1.2f, to.position + Vector3.up * 1.2f);
                line.SetAlpha(1f - t / 0.6f);
                t += Time.deltaTime;
                yield return null;
            }

            line.Remove();
        }
    }

    [Serializable]
    public class BloodPactData
    {
        public float Radius = 12f;
        [Tooltip("Only allies below this health percent are helped")]
        [Range(1f, 100f)] public float OnlyBelowPercent = 60f;
        [Tooltip("Percent of the caster's current health it pays")]
        [Range(1f, 100f)] public float CostPercent = 30f;
        [Tooltip("Percent of the ally's max health restored")]
        [Range(1f, 100f)] public float HealPercent = 60f;
        [Tooltip("Off = it always keeps at least 1 health")]
        public bool CanKillSelf = false;
        public bool ShowLine = true;
        public DemonLineData Line = new DemonLineData { Color = new Color(0.8f, 0f, 0f, 1f), Width = 0.08f };
        public GameObject HealEffect;
        public List<AudioClip> PactSounds = new List<AudioClip>();
    }
}
