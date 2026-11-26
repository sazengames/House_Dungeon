// DEMON INCURSION: Life Drain Tether (Emerald AI ability).
// A beam latches onto the target and drains it every tick, healing the caster by part of the
// damage done. Breaking line of sight or getting out of range snaps the tether.
// Create: Assets > Create > Emerald AI > Ability > Demon > Life Drain Tether
using System;
using System.Collections;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Life Drain Tether Ability", menuName = "Emerald AI/Ability/Demon/Life Drain Tether")]
    public class LifeDrainTetherAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public LifeDrainData DrainSettings = new LifeDrainData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Drained", Duration = 1f };
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Drain(Owner, AttackTransform));
        }

        private IEnumerator Drain(GameObject owner, Transform attackTransform)
        {
            LifeDrainData data = DrainSettings;
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) yield break;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            Transform root = EmeraldBridge.TargetRoot(target.gameObject);
            IDamageable victim = root != null ? root.GetComponent<IDamageable>() : null;
            DemonHitModules modules = new DemonHitModules(null, null, SlowedSettings, DamageSettings);

            DemonLine tether = DemonLine.Create("Life Drain Tether", data.Tether).RemoveAfter(data.Duration + 1f);
            if (data.HoldStill) DemonHit.Hold(emerald, true);

            float elapsed = 0f;
            float nextTick = 0f;
            while (elapsed < data.Duration)
            {
                if (owner == null || target == null || !DemonHit.CanAct(emerald)) break;

                Vector3 origin = DemonHit.Muzzle(owner, attackTransform);
                if ((target.position - owner.transform.position).magnitude > data.Range) break;
                if (!DemonHit.HasLineOfSight(origin, target, data.SightBlockers, owner)) break;

                tether.Set(origin, DemonHit.AimPoint(target));
                tether.SetWidth(data.Tether.Width * (0.8f + 0.2f * Mathf.Sin(Time.time * 25f)));
                DemonHit.FaceTowards(owner, target.position, 180f);

                if (elapsed >= nextTick)
                {
                    nextTick += Mathf.Max(0.05f, data.TickRate);

                    int before = victim != null ? victim.Health : 0;
                    DemonHit.Apply(this, owner, target.gameObject, target.position - owner.transform.position, modules, null, 1f, null, false);
                    EffectSettings.ApplyTo(target.gameObject, owner);

                    int dealt = victim != null ? Mathf.Max(0, before - victim.Health) : 0;
                    if (dealt > 0 && emerald != null && emerald.HealthComponent != null)
                    {
                        EmeraldHealth health = emerald.HealthComponent;
                        int heal = Mathf.Max(1, Mathf.RoundToInt(dealt * data.HealPercent / 100f));
                        EmeraldAPI.Health.UpdateHealth(emerald, health.StartingHealth, Mathf.Min(health.StartingHealth, health.CurrentHealth + heal));
                        DemonFx.Spawn(data.HealEffect, owner.transform.position + Vector3.up, Quaternion.identity, 1f);
                    }
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            tether.Remove();
            if (data.HoldStill) DemonHit.Hold(emerald, false);
        }
    }

    [Serializable]
    public class LifeDrainData
    {
        [Tooltip("Longest the tether lasts, in seconds")]
        public float Duration = 3.5f;
        [Tooltip("Seconds between drains. Each drain deals the Damage module's damage")]
        public float TickRate = 0.5f;
        [Tooltip("The tether snaps beyond this distance")]
        public float Range = 12f;
        public LayerMask SightBlockers = 1;
        [Tooltip("Caster heals this percent of the damage dealt")]
        [Range(0f, 300f)] public float HealPercent = 100f;
        public bool HoldStill = true;
        public DemonLineData Tether = new DemonLineData { Color = new Color(0.8f, 0f, 0.15f, 0.9f), Width = 0.12f };
        public GameObject HealEffect;
    }
}
