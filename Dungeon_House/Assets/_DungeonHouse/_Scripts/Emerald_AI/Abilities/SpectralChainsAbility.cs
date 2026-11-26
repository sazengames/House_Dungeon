// DEMON INCURSION: Spectral Chains (Emerald AI ability).
// Ghostly chains burst from the ground and pin the target in place for a moment: it can
// still turn and shoot, but can't walk away. Needs line of sight.
// Create: Assets > Create > Emerald AI > Ability > Demon > Spectral Chains
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Spectral Chains Ability", menuName = "Emerald AI/Ability/Demon/Spectral Chains")]
    public class SpectralChainsAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public SpectralChainsData ChainSettings = new SpectralChainsData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Rooted", Duration = 2.5f };
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            SpectralChainsData data = ChainSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) return;
            if ((target.position - Owner.transform.position).magnitude > data.Range) return;

            Vector3 origin = DemonHit.Muzzle(Owner, AttackTransform);
            if (!DemonHit.HasLineOfSight(origin, target, data.SightBlockers, Owner)) return;
            if (!DemonHit.Roll(EmeraldCombatModifiers.HitChanceFor(Owner, data.HitChance))) return;

            Transform root = EmeraldBridge.TargetRoot(target.gameObject);
            if (root == null) return;

            DemonRoot.Pin(root, EffectSettings.Duration, data.Slack);
            EffectSettings.ApplyTo(root.gameObject, Owner);
            DemonHit.Apply(this, Owner, root.gameObject, root.position - Owner.transform.position,
                new DemonHitModules(null, null, null, DamageSettings), null, 1f, null, false);

            DemonFx.Spawn(data.ChainEffect, root.position, Quaternion.identity, EffectSettings.Duration, root);
            DemonFx.Sound(data.ChainSounds, root.position);

            if (data.DrawChains) root.gameObject.AddComponent<DemonCoroutineHost>().StartCoroutine(Chains(root, data, EffectSettings.Duration));
        }

        private static IEnumerator Chains(Transform root, SpectralChainsData data, float seconds)
        {
            List<DemonLine> lines = new List<DemonLine>();
            List<Vector3> anchors = new List<Vector3>();
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + 0.4f;
                anchors.Add(DemonGroundMarker.GroundPoint(root.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 1.4f));
                lines.Add(DemonLine.Create("Spectral Chain", data.Chain).RemoveAfter(seconds + 0.5f));
            }

            float t = 0f;
            while (t < seconds && root != null)
            {
                for (int i = 0; i < lines.Count; i++) if (lines[i] != null) lines[i].Set(anchors[i], root.position + Vector3.up);
                t += Time.deltaTime;
                yield return null;
            }

            foreach (DemonLine line in lines) if (line != null) line.Remove();
            if (root != null)
            {
                DemonCoroutineHost host = root.GetComponent<DemonCoroutineHost>();
                if (host != null) UnityEngine.Object.Destroy(host);
            }
        }
    }

    [Serializable]
    public class SpectralChainsData
    {
        public float Range = 14f;
        [Tooltip("Chance (0-100%) to catch the target (the AI's modifiers apply)")]
        [Range(0f, 100f)] public float HitChance = 75f;
        public LayerMask SightBlockers = 1;
        [Tooltip("How far the target can still shuffle, in metres")]
        public float Slack = 0.3f;
        [Tooltip("Draw chains from the ground to the target")]
        public bool DrawChains = true;
        public DemonLineData Chain = new DemonLineData { Color = new Color(0.5f, 0.85f, 1f, 0.8f), Width = 0.05f };
        public GameObject ChainEffect;
        public List<AudioClip> ChainSounds = new List<AudioClip>();
    }
}
