// DEMON INCURSION: Martyr / Detonate (Emerald AI ability).
// A short fuse (flashing effect, beeps), then the AI explodes and dies. Give it a small attack
// distance and a fast run speed so it charges in. Optionally it still blows up if killed
// during the fuse.
// Create: Assets > Create > Emerald AI > Ability > Demon > Martyr Detonate
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Martyr Detonate Ability", menuName = "Emerald AI/Ability/Demon/Martyr Detonate")]
    public class MartyrDetonateAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public MartyrData DetonateSettings = new MartyrData();
        public DemonEffectData EffectSettings = new DemonEffectData();
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MartyrFuse fuse = Owner.GetComponent<MartyrFuse>();
            if (fuse != null && fuse.Lit) return;

            if (fuse == null) fuse = Owner.AddComponent<MartyrFuse>();
            fuse.Light(this);
        }

        internal void Explode(GameObject owner)
        {
            MartyrData data = DetonateSettings;
            Vector3 center = owner.transform.position;
            DemonHitModules modules = new DemonHitModules(KnockbackSettings, StunnedSettings, null, DamageSettings);

            DemonFx.Spawn(data.ExplosionEffect, center, Quaternion.identity, data.ExplosionEffectSeconds);
            DemonFx.Sound(data.ExplosionSounds, center);

            // runner on a separate object: the AI is about to die
            GameObject runnerObject = new GameObject("Martyr Blast");
            DemonCoroutineHost runner = runnerObject.AddComponent<DemonCoroutineHost>();
            UnityEngine.Object.Destroy(runnerObject, Mathf.Max(2f, KnockbackSettings != null ? KnockbackSettings.KnockbackDuration + KnockbackSettings.MovementDelay + 1f : 2f));

            List<Transform> hit = DemonHit.Explode(this, owner, center, data.BlastRadius, modules, true, data.EdgeDamage, runner);

            if (data.HurtsAllies)
            {
                // Emerald ignores damage from friendly attackers, so allies are hit with no attacker
                foreach (Transform ally in DemonHit.InRadius(owner, center, data.BlastRadius, false))
                {
                    if (!DemonHit.IsFriendly(owner, ally)) continue;
                    float scale = Mathf.Lerp(1f, data.EdgeDamage, Vector3.Distance(center, ally.position) / data.BlastRadius);
                    if (DemonHit.Apply(this, null, ally.gameObject, ally.position - center, modules, null, scale, runner, false)) hit.Add(ally);
                }
            }

            foreach (Transform root in hit) EffectSettings.ApplyTo(root.gameObject, owner);

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            if (emerald != null && !EmeraldBridge.IsDead(emerald)) EmeraldAPI.Combat.KillAI(emerald);

            if (data.HideBody)
            {
                foreach (Renderer renderer in owner.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
            }
        }
    }

    [Serializable]
    public class MartyrData
    {
        [Tooltip("Seconds from starting the fuse to the blast")]
        public float FuseTime = 1.2f;
        [Tooltip("Keep running at the target during the fuse (off = stand still)")]
        public bool MoveDuringFuse = true;
        [Tooltip("Blow up anyway if killed during the fuse")]
        public bool DetonateIfKilled = true;
        [Tooltip("Spawned on the AI during the fuse (glow, sparks)")]
        public GameObject FuseEffect;
        [Tooltip("Played over and over, faster near the end")]
        public AudioClip BeepSound;

        [Header("Blast")]
        public float BlastRadius = 4.5f;
        [Tooltip("Damage at the edge of the blast (1 = full)")]
        [Range(0f, 1f)] public float EdgeDamage = 0.4f;
        [Tooltip("Also hurts the AI's allies")]
        public bool HurtsAllies = false;
        [Tooltip("Hide the AI's body after the blast")]
        public bool HideBody = true;
        public GameObject ExplosionEffect;
        public float ExplosionEffectSeconds = 3f;
        public List<AudioClip> ExplosionSounds = new List<AudioClip>();
    }

    /// <summary>Added to a Martyr AI while its fuse burns.</summary>
    [AddComponentMenu("")]
    public class MartyrFuse : MonoBehaviour
    {
        public bool Lit { get; private set; }

        private MartyrDetonateAbility m_Ability;
        private EmeraldSystem m_Emerald;
        private bool m_Done;

        public void Light(MartyrDetonateAbility ability)
        {
            this.m_Ability = ability;
            this.m_Emerald = this.GetComponent<EmeraldSystem>();
            this.Lit = true;
            this.m_Done = false;

            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
            {
                this.m_Emerald.HealthComponent.OnDeath -= this.OnDeath;
                this.m_Emerald.HealthComponent.OnDeath += this.OnDeath;
            }

            this.StartCoroutine(this.Burn());
        }

        private IEnumerator Burn()
        {
            MartyrData data = this.m_Ability.DetonateSettings;
            GameObject fx = DemonFx.Spawn(data.FuseEffect, this.transform.position, this.transform.rotation, data.FuseTime + 0.2f, this.transform);
            if (!data.MoveDuringFuse) DemonHit.Hold(this.m_Emerald, true);

            float elapsed = 0f;
            float nextBeep = 0f;
            while (elapsed < data.FuseTime && !this.m_Done)
            {
                if (elapsed >= nextBeep)
                {
                    DemonFx.Sound(data.BeepSound, this.transform.position);
                    float left = 1f - elapsed / data.FuseTime;
                    nextBeep += Mathf.Lerp(0.08f, 0.4f, left);
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            if (fx != null) fx.transform.SetParent(null, true);
            this.Detonate();
        }

        private void OnDeath()
        {
            if (this.m_Done || this.m_Ability == null) return;
            if (this.m_Ability.DetonateSettings.DetonateIfKilled) this.Detonate();
            else this.Stop();
        }

        private void Detonate()
        {
            if (this.m_Done) return;
            this.m_Done = true;
            this.Lit = false;
            this.m_Ability.Explode(this.gameObject);
            this.Stop();
        }

        private void Stop()
        {
            this.m_Done = true;
            this.Lit = false;
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null) this.m_Emerald.HealthComponent.OnDeath -= this.OnDeath;
            this.StopAllCoroutines();
        }

        private void OnDisable()
        {
            // pooled AIs come back clean
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null) this.m_Emerald.HealthComponent.OnDeath -= this.OnDeath;
            this.Lit = false;
            this.m_Done = false;
        }
    }
}
