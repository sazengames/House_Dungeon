// DEMON INCURSION: Soul Totem (Emerald AI ability).
// Plants a totem near the caster that keeps healing nearby allies until it's shot down or
// runs out. Shoot the totem first.
// Create: Assets > Create > Emerald AI > Ability > Demon > Soul Totem
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Soul Totem Ability", menuName = "Emerald AI/Ability/Demon/Soul Totem")]
    public class SoulTotemAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public SoulTotemData TotemSettings = new SoulTotemData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            SoulTotemData data = TotemSettings;
            Vector3 point = Owner.transform.position - Owner.transform.forward * data.PlaceDistance;
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) point = hit.position;

            GameObject totem = data.TotemPrefab != null
                ? Instantiate(data.TotemPrefab, point, Quaternion.identity)
                : MakeDefaultTotem(point);

            DemonDestructible destructible = totem.GetComponent<DemonDestructible>();
            if (destructible == null) destructible = totem.AddComponent<DemonDestructible>();
            destructible.Setup(data.Health);
            destructible.DestroyEffect = data.BreakEffect;
            destructible.DestroySounds = data.BreakSounds;
            DemonDestructible.EnsureCollider(totem, 0.5f);

            DemonFx.Sound(data.PlantSounds, point);
            destructible.StartCoroutine(Heal(destructible, Owner, data));
        }

        private static IEnumerator Heal(DemonDestructible totem, GameObject caster, SoulTotemData data)
        {
            float elapsed = 0f;
            WaitForSeconds wait = new WaitForSeconds(Mathf.Max(0.1f, data.TickRate));

            while (elapsed < data.Duration && totem != null && !totem.Broken)
            {
                foreach (Transform root in DemonHit.InRadius(caster, totem.transform.position, data.Radius, false, true))
                {
                    if (caster != null && !DemonHit.IsFriendly(caster, root)) continue;
                    EmeraldSystem ai = root.GetComponent<EmeraldSystem>();
                    if (ai == null || EmeraldBridge.IsDead(ai) || ai.HealthComponent == null) continue;

                    EmeraldHealth health = ai.HealthComponent;
                    if (health.CurrentHealth >= health.StartingHealth) continue;

                    EmeraldAPI.Health.UpdateHealth(ai, health.StartingHealth, Mathf.Min(health.StartingHealth, health.CurrentHealth + data.HealPerTick));
                    DemonFx.Spawn(data.HealEffect, ai.transform.position + Vector3.up, Quaternion.identity, 1f);
                }

                elapsed += data.TickRate;
                yield return wait;
            }

            if (totem != null && !totem.Broken) totem.Shatter();
        }

        private static GameObject MakeDefaultTotem(Vector3 point)
        {
            GameObject totem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            totem.name = "Soul Totem";
            totem.transform.position = point + Vector3.up;
            totem.transform.localScale = new Vector3(0.4f, 1f, 0.4f);
            Renderer renderer = totem.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null) renderer.material.color = new Color(0.3f, 0.9f, 0.6f);
            return totem;
        }
    }

    [Serializable]
    public class SoulTotemData
    {
        [Tooltip("Planted this far behind the caster")]
        public float PlaceDistance = 1.5f;
        [Tooltip("Allies within this many metres of the totem are healed")]
        public float Radius = 8f;
        public int HealPerTick = 5;
        public float TickRate = 1f;
        [Tooltip("Seconds before it crumbles by itself")]
        public float Duration = 20f;
        public int Health = 40;
        [Tooltip("Totem model. Empty = a plain green pillar")]
        public GameObject TotemPrefab;
        public GameObject HealEffect;
        public GameObject BreakEffect;
        public List<AudioClip> PlantSounds = new List<AudioClip>();
        public List<AudioClip> BreakSounds = new List<AudioClip>();
    }
}
