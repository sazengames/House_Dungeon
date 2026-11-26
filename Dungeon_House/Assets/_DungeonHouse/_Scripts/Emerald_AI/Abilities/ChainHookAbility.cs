// DEMON INCURSION: Chain Hook (Emerald AI ability).
// Throws a chain at the target. If it connects, the target is hit, gets "Hooked" and is
// dragged toward the AI, out of cover. Walls stop the chain; Hit Chance (with the AI's
// modifiers) decides whether it's thrown true or beside the target.
// Create: Assets > Create > Emerald AI > Ability > Demon > Chain Hook
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Chain Hook Ability", menuName = "Emerald AI/Ability/Demon/Chain Hook")]
    public class ChainHookAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public ChainHookData HookSettings = new ChainHookData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Hooked", Duration = 1.5f };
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
            if (runner != null) runner.StartCoroutine(this.Throw(Owner, AttackTransform));
        }

        private IEnumerator Throw(GameObject owner, Transform attackTransform)
        {
            ChainHookData data = HookSettings;
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null) yield break;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            Transform muzzle = attackTransform != null ? attackTransform : owner.transform;
            Vector3 origin = DemonHit.Muzzle(owner, attackTransform);

            Vector3 aim = HitscanData.AimDirection(owner, muzzle, origin, target, out float targetDistance);
            if (!DemonHit.Roll(EmeraldCombatModifiers.HitChanceFor(owner, data.HitChance)))
            {
                CombatModifierValues mods = EmeraldCombatModifiers.ValuesOf(owner);
                aim = DemonHit.MissDirection(origin, aim, targetDistance, data.MissDistance, mods.MissDistanceMultiplier);
            }

            DemonLine chain = DemonLine.Create("Chain Hook", data.Chain).RemoveAfter(data.Range / Mathf.Max(1f, data.ThrowSpeed) * 2f + data.MaxPullTime + 2f);
            DemonFx.Sound(data.ThrowSound, origin);
            if (data.HoldStill) DemonHit.Hold(emerald, true);

            // 1. the chain flies out
            float reach = 0f;
            Transform hooked = null;
            GameObject hitObject = null;
            Vector3 tip = origin;

            while (reach < data.Range && hooked == null)
            {
                if (owner == null || !DemonHit.CanAct(emerald)) break;

                reach += data.ThrowSpeed * Time.deltaTime;
                origin = DemonHit.Muzzle(owner, attackTransform);

                bool blocked = false;
                GameObject found = null;
                Vector3 end = DemonHit.Ray(owner, origin, aim, Mathf.Min(reach, data.Range), data.LayerMask, 0, false, hit =>
                {
                    found = hit.collider.gameObject;
                    blocked = true;
                });

                tip = end;
                chain.Set(origin, tip);

                if (blocked)
                {
                    Transform root = EmeraldBridge.TargetRoot(found);
                    if (root != null && root.GetComponent<IDamageable>() != null && DemonHit.IsHostile(owner, root))
                    {
                        hooked = root;
                        hitObject = found;
                    }
                    break; // hooked, or hit a wall
                }

                yield return null;
            }

            // 2. hooked: hit and drag
            if (hooked != null && owner != null)
            {
                DemonFx.Spawn(data.HookEffect, tip, Quaternion.identity, data.HookEffectSeconds);
                DemonFx.Sound(data.HookSound, tip);

                DemonHit.Apply(this, owner, hitObject, aim, new DemonHitModules(null, StunnedSettings, SlowedSettings, DamageSettings));
                EffectSettings.ApplyTo(hooked.gameObject, owner);

                float pulled = 0f;
                while (pulled < data.MaxPullTime && owner != null && hooked != null)
                {
                    if (!DemonHit.CanAct(emerald)) break;
                    if (EmeraldBridge.GetAI(hooked.gameObject) is EmeraldSystem hookedAI && EmeraldBridge.IsDead(hookedAI)) break;

                    Vector3 toOwner = owner.transform.position - hooked.position;
                    toOwner.y = 0f;
                    if (toOwner.magnitude <= data.StopDistance) break;

                    DemonHit.MoveCharacter(hooked, toOwner.normalized * Mathf.Min(data.PullSpeed * Time.deltaTime, toOwner.magnitude - data.StopDistance));
                    chain.Set(DemonHit.Muzzle(owner, attackTransform), DemonHit.AimPoint(hooked));

                    pulled += Time.deltaTime;
                    yield return null;
                }
            }
            else if (owner != null)
            {
                // 3. missed: the chain snaps back
                float back = 0.15f;
                float t = 0f;
                Vector3 from = tip;
                while (t < back && owner != null)
                {
                    origin = DemonHit.Muzzle(owner, attackTransform);
                    chain.Set(origin, Vector3.Lerp(from, origin, t / back));
                    t += Time.deltaTime;
                    yield return null;
                }
            }

            chain.Remove();
            if (data.HoldStill) DemonHit.Hold(emerald, false);
        }
    }

    [Serializable]
    public class ChainHookData
    {
        [Tooltip("How far the chain reaches, in metres")]
        public float Range = 14f;
        [Tooltip("How fast the chain flies, metres per second")]
        public float ThrowSpeed = 35f;
        [Tooltip("Chance (0-100%) the chain is thrown at the target (the AI's modifiers apply)")]
        [Range(0f, 100f)] public float HitChance = 80f;
        [Tooltip("How far beside the target a missed throw goes, in metres (min, max)")]
        public Vector2 MissDistance = new Vector2(0.8f, 1.6f);
        [Tooltip("What the chain hits (targets and walls)")]
        public LayerMask LayerMask = Physics.DefaultRaycastLayers;

        [Header("Pull")]
        [Tooltip("How fast the target is dragged, metres per second")]
        public float PullSpeed = 12f;
        [Tooltip("Stop pulling this far from the AI")]
        public float StopDistance = 1.8f;
        [Tooltip("Longest pull, in seconds")]
        public float MaxPullTime = 1.2f;
        [Tooltip("Stop moving while throwing and pulling")]
        public bool HoldStill = true;

        [Header("Look")]
        public DemonLineData Chain = new DemonLineData { Color = new Color(0.55f, 0.5f, 0.45f, 1f), Width = 0.06f };
        public GameObject HookEffect;
        public float HookEffectSeconds = 1f;
        public AudioClip ThrowSound;
        public AudioClip HookSound;
    }
}
