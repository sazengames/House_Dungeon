// DEMON INCURSION: Shadow Step (Emerald AI ability).
// Vanishes, reappears behind the target, and after a short backstab window strikes everything
// hostile in front of it. Turning around fast enough (or dodging) beats it.
// Create: Assets > Create > Emerald AI > Ability > Demon > Shadow Step
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Shadow Step Ability", menuName = "Emerald AI/Ability/Demon/Shadow Step")]
    public class ShadowStepAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public ShadowStepData StepSettings = new ShadowStepData();
        public DemonEffectData EffectSettings = new DemonEffectData();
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
            if (runner != null) runner.StartCoroutine(this.Step(Owner));
        }

        private IEnumerator Step(GameObject owner)
        {
            ShadowStepData data = StepSettings;
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) yield break;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();

            Vector3 back = -target.forward;
            back.y = 0f;
            if (back.sqrMagnitude < 0.01f) back = (owner.transform.position - target.position).normalized;
            Vector3 wanted = target.position + back.normalized * data.DistanceBehind;

            if (!NavMesh.SamplePosition(wanted, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) yield break;

            DemonFx.Spawn(data.VanishEffect, owner.transform.position, Quaternion.identity, data.EffectSeconds);
            DemonFx.Sound(data.VanishSound, owner.transform.position);
            DemonVisibility.Set(owner, false);

            yield return new WaitForSeconds(data.HiddenTime);
            if (owner == null || DemonHit.IsDead(emerald) && emerald != null) yield break;

            if (emerald != null && emerald.m_NavMeshAgent != null && emerald.m_NavMeshAgent.isOnNavMesh) emerald.m_NavMeshAgent.Warp(hit.position);
            else owner.transform.position = hit.position;

            if (target != null)
            {
                Vector3 face = target.position - owner.transform.position;
                face.y = 0f;
                if (face.sqrMagnitude > 0.001f) owner.transform.rotation = Quaternion.LookRotation(face);
            }

            DemonVisibility.Set(owner, true);
            DemonFx.Spawn(data.AppearEffect, owner.transform.position, Quaternion.identity, data.EffectSeconds);
            DemonFx.Sound(data.AppearSound, owner.transform.position);

            DemonHit.Hold(emerald, true);
            yield return new WaitForSeconds(data.BackstabWindow);
            DemonHit.Hold(emerald, false);
            if (owner == null || !DemonHit.CanAct(emerald)) yield break;

            DemonHitModules modules = new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);
            foreach (Transform root in DemonMelee.InFront(owner, data.StrikeRange, data.StrikeAngle))
            {
                if (DemonHit.Apply(this, owner, root.gameObject, root.position - owner.transform.position, modules, null, 1f, null, false))
                {
                    EffectSettings.ApplyTo(root.gameObject, owner);
                }
            }
        }
    }

    [Serializable]
    public class ShadowStepData
    {
        [Tooltip("Reappear this far behind the target")]
        public float DistanceBehind = 1.6f;
        [Tooltip("Seconds invisible before reappearing")]
        public float HiddenTime = 0.35f;
        [Tooltip("Seconds between reappearing and striking (the player's chance to react)")]
        public float BackstabWindow = 0.45f;
        public float StrikeRange = 2.2f;
        public float StrikeAngle = 100f;
        public GameObject VanishEffect;
        public GameObject AppearEffect;
        public float EffectSeconds = 1.5f;
        public AudioClip VanishSound;
        public AudioClip AppearSound;
    }

    /// <summary>Shared helpers for close-range strikes and hiding an AI's body.</summary>
    public static class DemonMelee
    {
        /// <summary>Hostile characters within range and inside the angle in front of the owner.</summary>
        public static List<Transform> InFront(GameObject owner, float range, float angle)
        {
            List<Transform> result = new List<Transform>();
            foreach (Transform root in DemonHit.InRadius(owner, owner.transform.position, range, true))
            {
                Vector3 flat = root.position - owner.transform.position;
                flat.y = 0f;
                if (Mathf.Abs(root.position.y - owner.transform.position.y) > 2f) continue;
                if (flat.sqrMagnitude > 0.01f && Vector3.Angle(owner.transform.forward, flat) > angle * 0.5f) continue;
                result.Add(root);
            }

            return result;
        }
    }

    public static class DemonVisibility
    {
        public static void Set(GameObject owner, bool visible)
        {
            foreach (Renderer renderer in owner.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is LineRenderer || renderer is ParticleSystemRenderer) continue;
                renderer.enabled = visible;
            }

            // floating health bars / name plates too
            foreach (Canvas canvas in owner.GetComponentsInChildren<Canvas>(true)) canvas.enabled = visible;
        }
    }
}
