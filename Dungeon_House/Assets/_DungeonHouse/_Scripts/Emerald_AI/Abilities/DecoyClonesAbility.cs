// DEMON INCURSION: Decoy Clones (Emerald AI ability).
// Spawns look-alike Emerald AIs (a variant of the same prefab works best) that move and fight
// like the real one but deal no damage and vanish when hit. The real AI swaps places with one
// of them, so the player has to guess.
// Create: Assets > Create > Emerald AI > Ability > Demon > Decoy Clones
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Decoy Clones Ability", menuName = "Emerald AI/Ability/Demon/Decoy Clones")]
    public class DecoyClonesAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public DecoyData DecoySettings = new DecoyData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            DecoyData data = DecoySettings;
            if (data.ClonePrefab == null) return;

            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            Transform target = caster != null ? caster.CombatTarget : null;
            List<EmeraldSystem> clones = new List<EmeraldSystem>();

            DemonFx.Spawn(data.PuffEffect, Owner.transform.position, Quaternion.identity, 1.5f);
            DemonFx.Sound(data.CastSounds, Owner.transform.position);

            int count = Mathf.Max(1, data.Clones);
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count + UnityEngine.Random.value;
                Vector3 point = Owner.transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * data.SpawnRadius;
                if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;

                GameObject spawned = EmeraldObjectPool.Spawn(data.ClonePrefab, hit.position, Owner.transform.rotation);
                EmeraldSystem clone = spawned != null ? spawned.GetComponent<EmeraldSystem>() : null;
                if (clone == null) continue;

                DemonDecoy decoy = spawned.GetComponent<DemonDecoy>();
                if (decoy == null) decoy = spawned.AddComponent<DemonDecoy>();
                decoy.Setup(clone, data);

                DemonFx.Spawn(data.PuffEffect, hit.position, Quaternion.identity, 1.5f);
                if (target != null) EmeraldAPI.Combat.OverrideCombatTarget(clone, target);
                clones.Add(clone);
            }

            // the real one swaps with a random clone
            if (data.SwapPlaces && clones.Count > 0 && caster != null && caster.m_NavMeshAgent != null && caster.m_NavMeshAgent.isOnNavMesh)
            {
                EmeraldSystem other = clones[UnityEngine.Random.Range(0, clones.Count)];
                Vector3 mine = caster.transform.position;
                Vector3 theirs = other.transform.position;

                caster.m_NavMeshAgent.Warp(theirs);
                if (other.m_NavMeshAgent != null && other.m_NavMeshAgent.isOnNavMesh) other.m_NavMeshAgent.Warp(mine);
            }
        }
    }

    [Serializable]
    public class DecoyData
    {
        [Tooltip("Emerald AI prefab used for the clones (a variant of this AI)")]
        public GameObject ClonePrefab;
        public int Clones = 3;
        public float SpawnRadius = 2.5f;
        [Tooltip("Seconds before the clones fade away")]
        public float Lifetime = 12f;
        [Tooltip("The real AI swaps places with one of the clones")]
        public bool SwapPlaces = true;
        [Tooltip("Spawned when a clone appears or pops")]
        public GameObject PuffEffect;
        public List<AudioClip> CastSounds = new List<AudioClip>();
        public List<AudioClip> PopSounds = new List<AudioClip>();
    }

    /// <summary>Makes a spawned AI a harmless decoy that pops on the first hit.</summary>
    [AddComponentMenu("")]
    public class DemonDecoy : MonoBehaviour
    {
        private EmeraldSystem m_Emerald;
        private DecoyData m_Data;
        private bool m_Popped;

        public void Setup(EmeraldSystem emerald, DecoyData data)
        {
            this.m_Emerald = emerald;
            this.m_Data = data;
            this.m_Popped = false;

            EmeraldCombatModifiers modifiers = EmeraldCombatModifiers.Get(emerald.gameObject, true);
            modifiers.SetBase(CombatModifierStat.DamageMultiplier, 0f);

            if (emerald.HealthComponent != null)
            {
                emerald.HealthComponent.OnTakeAnyDamage -= this.Pop;
                emerald.HealthComponent.OnTakeAnyDamage += this.Pop;
            }

            this.StopAllCoroutines();
            this.StartCoroutine(this.Expire(data.Lifetime));
        }

        private IEnumerator Expire(float seconds)
        {
            yield return new WaitForSeconds(Mathf.Max(0.5f, seconds));
            this.Pop();
        }

        private void Pop()
        {
            if (this.m_Popped || this.m_Emerald == null) return;
            this.m_Popped = true;

            DemonFx.Spawn(this.m_Data.PuffEffect, this.transform.position + Vector3.up, Quaternion.identity, 1.5f);
            DemonFx.Sound(this.m_Data.PopSounds, this.transform.position);

            this.Cleanup();
            EmeraldObjectPool.Despawn(this.gameObject);
        }

        private void Cleanup()
        {
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
                this.m_Emerald.HealthComponent.OnTakeAnyDamage -= this.Pop;

            // pooled clones could be reused as real AIs: give them their damage back
            EmeraldCombatModifiers modifiers = EmeraldCombatModifiers.Get(this.gameObject);
            if (modifiers != null) modifiers.SetBase(CombatModifierStat.DamageMultiplier, 1f);
        }

        private void OnDisable()
        {
            this.Cleanup();
            Destroy(this);
        }
    }
}
