// DEMON INCURSION: Suppressive Fire (Emerald AI ability).
// A long, inaccurate hitscan burst. Every bullet that hits OR passes close to the target puts
// the "Suppressed" effect on it (react in GC2, e.g. worse player accuracy), and an Emerald AI
// target also gets worse aim for a while.
// Create: Assets > Create > Emerald AI > Ability > Demon > Suppressive Fire
using System;
using System.Collections;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Suppressive Fire Ability", menuName = "Emerald AI/Ability/Demon/Suppressive Fire")]
    public class SuppressiveFireAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public HitscanData BurstSettings = new HitscanData
        {
            ShotsPerAttack = 14, TimeBetweenShots = 0.08f, HitChance = 15f,
            MissDistance = new Vector2(0.3f, 1.2f), Duration = 0.15f, Width = 0.04f
        };
        public SuppressionData SuppressionSettings = new SuppressionData();
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Burst(Owner, AttackTransform));
        }

        private IEnumerator Burst(GameObject owner, Transform attackTransform)
        {
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            CombatModifierValues mods = EmeraldCombatModifiers.ValuesOf(owner);
            DemonHitModules modules = new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);

            int shots = Mathf.Max(1, BurstSettings.ShotsPerAttack + mods.ExtraShots);
            float between = BurstSettings.TimeBetweenShots * Mathf.Max(0f, mods.TimeBetweenShotsMultiplier);

            for (int shot = 0; shot < shots; shot++)
            {
                if (owner == null || !DemonHit.CanAct(emerald)) yield break;
                if (target != null) DemonHit.FaceTowards(owner, target.position, 360f);

                HitscanData.ShotResult result = BurstSettings.FireShot(this, owner, attackTransform, target, shot, modules);
                if (target != null && IsSuppressing(result, target)) Suppress(owner, target);

                if (between > 0f && shot < shots - 1) yield return new WaitForSeconds(between);
            }
        }

        private bool IsSuppressing(HitscanData.ShotResult result, Transform target)
        {
            Transform root = EmeraldBridge.TargetRoot(target.gameObject);
            if (root != null && result.Hit.Contains(root)) return true;

            Vector3 point = DemonHit.AimPoint(target);
            foreach (Vector3 end in result.Ends)
            {
                if (DemonHit.DistanceToSegment(point, result.Origin, end) <= SuppressionSettings.NearMissRadius) return true;
            }

            return false;
        }

        private void Suppress(GameObject owner, Transform target)
        {
            SuppressionSettings.Effect.ApplyTo(target.gameObject, owner);

            if (SuppressionSettings.AIHitChancePenalty != 0f && EmeraldBridge.GetAI(target.gameObject) != null)
            {
                EmeraldCombatModifiers.Get(target.gameObject, true).AddTimed(
                    EmeraldCombatModifiers.Single(CombatModifierStat.HitChanceBonus, -Mathf.Abs(SuppressionSettings.AIHitChancePenalty)),
                    SuppressionSettings.Effect.Duration, "Suppressed");
            }
        }
    }

    [Serializable]
    public class SuppressionData
    {
        [Tooltip("A bullet passing this close (metres) to the target suppresses it")]
        public float NearMissRadius = 1.5f;
        [Tooltip("Effect put on the target. React to it in GC2 with \"On Demon Ability Effect\"")]
        public DemonEffectData Effect = new DemonEffectData { EffectName = "Suppressed", Duration = 2.5f };
        [Tooltip("Emerald AI targets lose this much Hit Chance while suppressed")]
        public float AIHitChancePenalty = 25f;
    }
}
