// DEMON INCURSION: Corrupted Ground Trail (Emerald AI ability).
// For a while the AI leaves burning/corrupted ground behind it as it moves. Each patch hurts
// and slows hostiles standing in it, then fades. Chasing it is a bad idea.
// Create: Assets > Create > Emerald AI > Ability > Demon > Corrupted Trail
using System;
using System.Collections;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Corrupted Trail Ability", menuName = "Emerald AI/Ability/Demon/Corrupted Trail")]
    public class CorruptedTrailAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public CorruptedTrailData TrailSettings = new CorruptedTrailData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Corrupted", Duration = 1f };
        public AbilityData.SlowedData SlowedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Trail(Owner));
        }

        private IEnumerator Trail(GameObject owner)
        {
            CorruptedTrailData data = TrailSettings;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();

            float elapsed = 0f;
            Vector3 last = owner.transform.position + Vector3.one * 1000f;

            while (elapsed < data.Duration)
            {
                if (owner == null || (emerald != null && EmeraldBridge.IsDead(emerald))) yield break;

                Vector3 here = owner.transform.position;
                if ((here - last).sqrMagnitude >= data.Spacing * data.Spacing)
                {
                    last = here;
                    Vector3 point = DemonGroundMarker.GroundPoint(here);

                    DemonFx.Spawn(data.PatchEffect, point, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f), data.PatchLifetime + 0.5f);

                    DemonHazardZone zone = DemonHazardZone.Spawn(point, data.PatchRadius, data.PatchLifetime, data.TickRate);
                    zone.Ability = this;
                    zone.Owner = owner;
                    zone.Modules = new DemonHitModules(null, null, SlowedSettings, DamageSettings);
                    zone.Effect = EffectSettings;
                    zone.HostileOnly = true;
                    zone.Begin();
                }

                elapsed += data.CheckInterval;
                yield return new WaitForSeconds(data.CheckInterval);
            }
        }
    }

    [Serializable]
    public class CorruptedTrailData
    {
        [Tooltip("Seconds the AI leaves a trail")]
        public float Duration = 6f;
        [Tooltip("A new patch every this many metres moved")]
        public float Spacing = 1.2f;
        public float CheckInterval = 0.15f;
        public float PatchRadius = 1f;
        [Tooltip("Seconds each patch lasts")]
        public float PatchLifetime = 4f;
        [Tooltip("Seconds between damage ticks on each patch")]
        public float TickRate = 0.5f;
        [Tooltip("Look of each patch (decal, flames)")]
        public GameObject PatchEffect;
    }
}
