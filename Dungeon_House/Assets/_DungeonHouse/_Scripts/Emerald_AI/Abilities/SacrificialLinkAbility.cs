// DEMON INCURSION: Sacrificial Link (Emerald AI ability).
// Chains the caster to nearby allies for a while: a share of every hit the caster takes is
// sent to them instead. Kill the minions first (or out-damage the link).
// Create: Assets > Create > Emerald AI > Ability > Demon > Sacrificial Link
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Sacrificial Link Ability", menuName = "Emerald AI/Ability/Demon/Sacrificial Link")]
    public class SacrificialLinkAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public SacrificialLinkData LinkSettings = new SacrificialLinkData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            SacrificialLinkData data = LinkSettings;
            List<EmeraldSystem> links = new List<EmeraldSystem>();

            List<Transform> near = DemonHit.InRadius(Owner, Owner.transform.position, data.Radius, false);
            near.Sort((a, b) => (a.position - Owner.transform.position).sqrMagnitude.CompareTo((b.position - Owner.transform.position).sqrMagnitude));

            foreach (Transform root in near)
            {
                if (links.Count >= Mathf.Max(1, data.MaxLinks)) break;
                if (!DemonHit.IsFriendly(Owner, root)) continue;

                EmeraldSystem ai = root.GetComponent<EmeraldSystem>();
                if (ai == null || ai.gameObject == Owner || EmeraldBridge.IsDead(ai)) continue;
                links.Add(ai);
            }

            if (links.Count == 0) return;

            DemonDamageLink link = Owner.GetComponent<DemonDamageLink>();
            if (link == null) link = Owner.AddComponent<DemonDamageLink>();
            link.Link(links, data.SharePercent, data.Duration, data.Line, data.EffectName);

            DemonFx.Spawn(data.CastEffect, Owner.transform.position, Quaternion.identity, 2f);
            DemonFx.Sound(data.CastSounds, Owner.transform.position);
        }
    }

    [Serializable]
    public class SacrificialLinkData
    {
        public float Radius = 12f;
        [Tooltip("Most allies linked (closest first)")]
        public int MaxLinks = 3;
        [Tooltip("Percent of each hit sent to the linked allies (split between them)")]
        [Range(0f, 100f)] public float SharePercent = 75f;
        public float Duration = 10f;
        [Tooltip("Ability effect put on linked allies (for GC2). Empty = none")]
        public string EffectName = "Linked";
        public DemonLineData Line = new DemonLineData { Color = new Color(0.9f, 0.1f, 0.2f, 0.7f), Width = 0.05f };
        public GameObject CastEffect;
        public List<AudioClip> CastSounds = new List<AudioClip>();
    }
}
