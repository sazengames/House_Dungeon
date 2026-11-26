// DEMON INCURSION: Doom Mark (Emerald AI ability).
// Marks the target with a countdown ("Doomed", show it in GC2). When it runs out, the target
// takes a big hit, unless it broke line of sight with the caster or the caster died first.
// Create: Assets > Create > Emerald AI > Ability > Demon > Doom Mark
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Doom Mark Ability", menuName = "Emerald AI/Ability/Demon/Doom Mark")]
    public class DoomMarkAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public DoomMarkData DoomSettings = new DoomMarkData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Doomed", Duration = 4f };
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) return;

            Transform root = EmeraldBridge.TargetRoot(target.gameObject);
            if (root == null) return;

            EffectSettings.ApplyTo(root.gameObject, Owner);
            DemonFx.Sound(DoomSettings.MarkSounds, root.position);

            GameObject host = new GameObject("Doom Mark");
            host.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Countdown(host, Owner, root));
        }

        private IEnumerator Countdown(GameObject host, GameObject owner, Transform root)
        {
            DoomMarkData data = DoomSettings;
            GameObject mark = DemonFx.Spawn(data.MarkEffect, root.position + Vector3.up * data.MarkHeight, Quaternion.identity, EffectSettings.Duration, root);
            EmeraldSystem caster = owner != null ? owner.GetComponent<EmeraldSystem>() : null;

            float elapsed = 0f;
            float unseen = 0f;
            bool broken = false;

            while (elapsed < EffectSettings.Duration)
            {
                if (owner == null || root == null || EmeraldBridge.IsDead(caster)) { broken = true; break; }

                if (DemonHit.HasLineOfSight(DemonHit.Muzzle(owner, null), root, data.SightBlockers, owner)) unseen = 0f;
                else unseen += Time.deltaTime;

                if (unseen >= data.BreakSightTime) { broken = true; break; }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (mark != null) UnityEngine.Object.Destroy(mark);

            if (broken)
            {
                if (root != null)
                {
                    DemonEffects.Remove(root.gameObject, EffectSettings.EffectName);
                    DemonFx.Sound(data.BreakSounds, root.position);
                }
            }
            else
            {
                DemonFx.Spawn(data.DoomEffect, root.position, Quaternion.identity, 2f);
                DemonFx.Sound(data.DoomSounds, root.position);
                DemonHit.Apply(this, owner, root.gameObject, Vector3.up,
                    new DemonHitModules(null, StunnedSettings, null, DamageSettings), null, 1f, host.GetComponent<DemonCoroutineHost>(), false);
            }

            UnityEngine.Object.Destroy(host, 1f);
        }
    }

    [Serializable]
    public class DoomMarkData
    {
        [Tooltip("Breaking line of sight with the caster this long removes the mark")]
        public float BreakSightTime = 0.75f;
        public LayerMask SightBlockers = 1;
        [Tooltip("Floats above the target during the countdown (skull, sigil)")]
        public GameObject MarkEffect;
        public float MarkHeight = 2.3f;
        public GameObject DoomEffect;
        public List<AudioClip> MarkSounds = new List<AudioClip>();
        public List<AudioClip> DoomSounds = new List<AudioClip>();
        public List<AudioClip> BreakSounds = new List<AudioClip>();
    }
}
