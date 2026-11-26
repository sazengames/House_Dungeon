// DEMON INCURSION: runtime pieces several Demon abilities share:
//  - DemonShield: absorbs the next N hits (Bone Shield)
//  - DemonDamageLink: sends part of the damage an AI takes to linked allies (Sacrificial Link)
//  - DemonDestructible: a simple object with health (eggs, flesh walls) the player can shoot
//  - DemonSpeedBoost: timed walk/run speed multipliers (Enrage, Possession, Pack Call)
//  - DemonMirror: reflects part of incoming damage back at the attacker (Mirror Ward)
//  - DemonOvercharge: multiplies the next hit an AI deals (Overcharge)
// Shields and links are checked for every hit through EmeraldCombatModifiers.ModifyDamage.
using System;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using UnityEngine;

namespace EmeraldGC2
{
    public static class DemonDamageGuards
    {
        private static int s_Depth;

        /// <summary>Shields first, then links. Returns the damage the victim really takes.</summary>
        public static int Filter(int amount, Transform attacker, GameObject victim)
        {
            if (amount <= 0 || victim == null || s_Depth > 2) return amount;

            Transform root = EmeraldBridge.TargetRoot(victim);
            if (root == null) return amount;

            s_Depth++;
            try
            {
                // attacker side: Overcharge multiplies its next hit
                Transform attackerRoot = attacker != null ? EmeraldBridge.TargetRoot(attacker.gameObject) : null;
                DemonOvercharge overcharge = attackerRoot != null ? attackerRoot.GetComponent<DemonOvercharge>() : null;
                if (overcharge != null) amount = Mathf.Max(1, Mathf.RoundToInt(amount * overcharge.Consume()));

                DemonShield shield = root.GetComponent<DemonShield>();
                if (shield != null && shield.TryAbsorb()) return 0;

                DemonMirror mirror = root.GetComponent<DemonMirror>();
                if (mirror != null) amount = mirror.Reflect(amount, attackerRoot);

                DemonDamageLink link = root.GetComponent<DemonDamageLink>();
                if (link != null) amount = link.Redirect(amount);

                return amount;
            }
            finally
            {
                s_Depth--;
            }
        }
    }

    // SHIELD: ------------------------------------------------------------------------------------

    [AddComponentMenu("")]
    public class DemonShield : MonoBehaviour
    {
        public int HitsLeft { get; private set; }
        public bool Active => this.HitsLeft > 0 && Time.time < this.m_Until;

        private float m_Until;
        private GameObject m_Visual;
        private GameObject m_HitEffect;
        private GameObject m_BreakEffect;
        private List<AudioClip> m_HitSounds;
        private string m_EffectName;

        public static DemonShield Raise(GameObject owner, int hits, float seconds, GameObject visual, GameObject hitEffect,
            GameObject breakEffect, List<AudioClip> hitSounds, string effectName)
        {
            DemonShield shield = owner.GetComponent<DemonShield>();
            if (shield == null) shield = owner.AddComponent<DemonShield>();

            shield.Clear();
            shield.HitsLeft = Mathf.Max(1, hits);
            shield.m_Until = seconds > 0f ? Time.time + seconds : float.MaxValue;
            shield.m_HitEffect = hitEffect;
            shield.m_BreakEffect = breakEffect;
            shield.m_HitSounds = hitSounds;
            shield.m_EffectName = effectName;

            if (visual != null)
            {
                shield.m_Visual = Instantiate(visual, owner.transform.position, owner.transform.rotation, owner.transform);
            }

            if (!string.IsNullOrEmpty(effectName)) DemonEffects.Apply(owner, effectName, seconds > 0f ? seconds : 9999f, owner);
            return shield;
        }

        public bool TryAbsorb()
        {
            if (!this.Active) return false;

            this.HitsLeft--;
            Vector3 point = this.transform.position + Vector3.up;
            DemonFx.Spawn(this.m_HitEffect, point, Quaternion.identity, 1.5f);
            DemonFx.Sound(this.m_HitSounds, point);

            if (this.HitsLeft <= 0) this.Break();
            return true;
        }

        public void Break()
        {
            DemonFx.Spawn(this.m_BreakEffect, this.transform.position + Vector3.up, Quaternion.identity, 2f);
            if (!string.IsNullOrEmpty(this.m_EffectName)) DemonEffects.Remove(this.gameObject, this.m_EffectName);
            this.Clear();
        }

        private void Clear()
        {
            this.HitsLeft = 0;
            if (this.m_Visual != null) Destroy(this.m_Visual);
            this.m_Visual = null;
        }

        private void Update()
        {
            if (this.HitsLeft > 0 && Time.time >= this.m_Until) this.Break();
        }

        private void OnDisable() => this.Clear();
    }

    // DAMAGE LINK: -------------------------------------------------------------------------------

    [AddComponentMenu("")]
    public class DemonDamageLink : MonoBehaviour
    {
        private readonly List<EmeraldSystem> m_Links = new List<EmeraldSystem>();
        private readonly List<DemonLine> m_Lines = new List<DemonLine>();
        private float m_Share;
        private float m_Until;
        private DemonLineData m_LineData;
        private string m_EffectName;

        public int Count => this.m_Links.Count;

        public void Link(List<EmeraldSystem> links, float sharePercent, float seconds, DemonLineData line, string effectName)
        {
            this.Unlink();
            this.m_Links.AddRange(links);
            this.m_Share = Mathf.Clamp01(sharePercent / 100f);
            this.m_Until = Time.time + Mathf.Max(0.1f, seconds);
            this.m_LineData = line;
            this.m_EffectName = effectName;

            foreach (EmeraldSystem ally in links)
            {
                if (line != null) this.m_Lines.Add(DemonLine.Create("Sacrificial Link", line));
                if (!string.IsNullOrEmpty(effectName)) DemonEffects.Apply(ally.gameObject, effectName, seconds, this.gameObject);
            }

            this.enabled = true;
        }

        public int Redirect(int amount)
        {
            this.Prune();
            if (this.m_Links.Count == 0 || this.m_Share <= 0f) return amount;

            int moved = Mathf.RoundToInt(amount * this.m_Share);
            if (moved <= 0) return amount;

            int each = Mathf.Max(1, Mathf.CeilToInt(moved / (float) this.m_Links.Count));
            foreach (EmeraldSystem ally in this.m_Links.ToArray())
            {
                if (ally != null && ally.HealthComponent != null) ally.HealthComponent.Damage(each, null, 0, false);
            }

            return Mathf.Max(0, amount - moved);
        }

        private void Prune()
        {
            for (int i = this.m_Links.Count - 1; i >= 0; i--)
            {
                EmeraldSystem ally = this.m_Links[i];
                if (ally != null && ally.gameObject.activeInHierarchy && !EmeraldBridge.IsDead(ally)) continue;

                this.m_Links.RemoveAt(i);
                if (i < this.m_Lines.Count)
                {
                    if (this.m_Lines[i] != null) this.m_Lines[i].Remove();
                    this.m_Lines.RemoveAt(i);
                }
            }
        }

        private void Update()
        {
            if (Time.time >= this.m_Until || EmeraldBridge.IsDead(this.GetComponent<EmeraldSystem>()))
            {
                this.Unlink();
                this.enabled = false;
                return;
            }

            this.Prune();
            Vector3 from = this.transform.position + Vector3.up * 1.2f;
            for (int i = 0; i < this.m_Links.Count && i < this.m_Lines.Count; i++)
            {
                if (this.m_Lines[i] != null) this.m_Lines[i].Set(from, this.m_Links[i].transform.position + Vector3.up * 1.2f);
            }
        }

        public void Unlink()
        {
            foreach (DemonLine line in this.m_Lines) if (line != null) line.Remove();
            this.m_Lines.Clear();

            if (!string.IsNullOrEmpty(this.m_EffectName))
            {
                foreach (EmeraldSystem ally in this.m_Links) if (ally != null) DemonEffects.Remove(ally.gameObject, this.m_EffectName);
            }

            this.m_Links.Clear();
        }

        private void OnDisable() => this.Unlink();
    }

    // DESTRUCTIBLE: ------------------------------------------------------------------------------

    /// <summary>Something with health that Emerald and the player's damage can hit (eggs, walls).</summary>
    [AddComponentMenu("")]
    public class DemonDestructible : MonoBehaviour, IDamageable
    {
        [SerializeField] private int m_Health = 30;
        [SerializeField] private int m_StartHealth = 30;
        [SerializeField] private List<string> m_ActiveEffects = new List<string>();

        public GameObject DestroyEffect;
        public float DestroyEffectSeconds = 2f;
        public List<AudioClip> DestroySounds = new List<AudioClip>();
        public event Action<DemonDestructible> EventDestroyed;

        public int Health { get => this.m_Health; set => this.m_Health = value; }
        public int StartHealth { get => this.m_StartHealth; set => this.m_StartHealth = value; }
        public List<string> ActiveEffects { get => this.m_ActiveEffects; set => this.m_ActiveEffects = value; }
        public bool Broken { get; private set; }

        public void Setup(int health)
        {
            this.m_StartHealth = Mathf.Max(1, health);
            this.m_Health = this.m_StartHealth;
            this.Broken = false;
        }

        public void Damage(int DamageAmount, Transform AttackerTransform = null, int RagdollForce = 100, bool CriticalHit = false)
        {
            if (this.Broken || DamageAmount <= 0) return;

            this.m_Health -= DamageAmount;
            if (CombatTextSystem.Instance != null)
            {
                CombatTextSystem.Instance.CreateCombatText(DamageAmount, this.transform.position + Vector3.up, CriticalHit, false, false);
            }

            if (this.m_Health <= 0) this.Shatter();
        }

        public void Shatter()
        {
            if (this.Broken) return;
            this.Broken = true;
            this.m_Health = 0;

            DemonFx.Spawn(this.DestroyEffect, this.transform.position, Quaternion.identity, this.DestroyEffectSeconds);
            DemonFx.Sound(this.DestroySounds, this.transform.position);
            this.EventDestroyed?.Invoke(this);
            Destroy(this.gameObject);
        }

        /// <summary>Adds a collider (if the object has none) so shots can hit it.</summary>
        public static void EnsureCollider(GameObject go, float radius)
        {
            if (go.GetComponentInChildren<Collider>() != null) return;
            SphereCollider sphere = go.AddComponent<SphereCollider>();
            sphere.radius = radius;
            sphere.center = Vector3.up * radius;
        }
    }

    // SPEED: -------------------------------------------------------------------------------------

    /// <summary>Timed walk/run speed multipliers on an Emerald AI (NavMesh speed, not root motion).</summary>
    [AddComponentMenu("")]
    public class DemonSpeedBoost : MonoBehaviour
    {
        private class Boost
        {
            public float Multiplier;
            public float Until;
        }

        private readonly Dictionary<string, Boost> m_Boosts = new Dictionary<string, Boost>();
        private EmeraldSystem m_Emerald;
        private float m_BaseWalk;
        private float m_BaseRun;
        private bool m_Captured;

        public static void Apply(GameObject ai, float multiplier, float seconds, string source)
        {
            EmeraldSystem emerald = EmeraldBridge.GetAI(ai);
            if (emerald == null || emerald.MovementComponent == null || Mathf.Approximately(multiplier, 1f)) return;

            DemonSpeedBoost boost = emerald.GetComponent<DemonSpeedBoost>();
            if (boost == null) boost = emerald.gameObject.AddComponent<DemonSpeedBoost>();
            boost.Add(emerald, multiplier, seconds, source);
        }

        public static void Remove(GameObject ai, string source)
        {
            EmeraldSystem emerald = EmeraldBridge.GetAI(ai);
            DemonSpeedBoost boost = emerald != null ? emerald.GetComponent<DemonSpeedBoost>() : null;
            if (boost != null && boost.m_Boosts.Remove(source)) boost.Refresh();
        }

        private void Add(EmeraldSystem emerald, float multiplier, float seconds, string source)
        {
            this.m_Emerald = emerald;
            if (!this.m_Captured)
            {
                this.m_BaseWalk = emerald.MovementComponent.WalkSpeed;
                this.m_BaseRun = emerald.MovementComponent.RunSpeed;
                this.m_Captured = true;
            }

            this.m_Boosts[source ?? "speed"] = new Boost
            {
                Multiplier = Mathf.Max(0.05f, multiplier),
                Until = seconds > 0f ? Time.time + seconds : float.MaxValue
            };

            this.enabled = true;
            this.Refresh();
        }

        private void Update()
        {
            bool expired = false;
            foreach (KeyValuePair<string, Boost> pair in new List<KeyValuePair<string, Boost>>(this.m_Boosts))
            {
                if (Time.time < pair.Value.Until) continue;
                this.m_Boosts.Remove(pair.Key);
                expired = true;
            }

            if (expired) this.Refresh();
            if (this.m_Boosts.Count == 0) this.enabled = false;
        }

        private void Refresh()
        {
            if (this.m_Emerald == null || !this.m_Captured) return;

            float multiplier = 1f;
            foreach (Boost boost in this.m_Boosts.Values) multiplier *= boost.Multiplier;

            this.m_Emerald.MovementComponent.WalkSpeed = this.m_BaseWalk * multiplier;
            this.m_Emerald.MovementComponent.RunSpeed = this.m_BaseRun * multiplier;
        }

        private void OnDisable()
        {
            // only reset when the AI goes away (pooled / killed), not when no boosts are left
            if (this.m_Emerald != null && !this.m_Emerald.gameObject.activeInHierarchy)
            {
                this.m_Boosts.Clear();
                this.Refresh();
            }
        }
    }

    // MIRROR: ------------------------------------------------------------------------------------

    [AddComponentMenu("")]
    public class DemonMirror : MonoBehaviour
    {
        private float m_Until;
        private float m_Reflect;
        private float m_Absorb;
        private GameObject m_Visual;
        private GameObject m_ReflectEffect;

        public bool Active => Time.time < this.m_Until;

        public static DemonMirror Raise(GameObject owner, float seconds, float reflectPercent, float absorbPercent,
            GameObject visual, GameObject reflectEffect)
        {
            DemonMirror mirror = owner.GetComponent<DemonMirror>();
            if (mirror == null) mirror = owner.AddComponent<DemonMirror>();

            mirror.Drop();
            mirror.m_Until = Time.time + Mathf.Max(0.1f, seconds);
            mirror.m_Reflect = Mathf.Max(0f, reflectPercent) / 100f;
            mirror.m_Absorb = Mathf.Clamp01(absorbPercent / 100f);
            mirror.m_ReflectEffect = reflectEffect;
            if (visual != null) mirror.m_Visual = Instantiate(visual, owner.transform.position, owner.transform.rotation, owner.transform);
            mirror.enabled = true;
            return mirror;
        }

        /// <summary>Sends damage back to the attacker. Returns what the owner still takes.</summary>
        public int Reflect(int amount, Transform attacker)
        {
            if (!this.Active || amount <= 0) return amount;

            int back = Mathf.RoundToInt(amount * this.m_Reflect);
            if (back > 0 && attacker != null && attacker != this.transform)
            {
                IDamageable damageable = attacker.GetComponent<IDamageable>();
                if (damageable != null)
                {
                    // the AI itself as attacker, so the player's bridge knows who hit it
                    damageable.Damage(back, this.transform, 0, false);
                    DemonFx.Spawn(this.m_ReflectEffect, attacker.position + Vector3.up, Quaternion.identity, 1.5f);
                }
            }

            return Mathf.RoundToInt(amount * (1f - this.m_Absorb));
        }

        private void Update()
        {
            if (!this.Active)
            {
                this.Drop();
                this.enabled = false;
            }
        }

        private void Drop()
        {
            if (this.m_Visual != null) Destroy(this.m_Visual);
            this.m_Visual = null;
        }

        private void OnDisable() => this.Drop();
    }

    // OVERCHARGE: --------------------------------------------------------------------------------

    [AddComponentMenu("")]
    public class DemonOvercharge : MonoBehaviour
    {
        private float m_Multiplier = 1f;
        private int m_Hits;
        private float m_Until;
        private GameObject m_Glow;
        private string m_EffectName;

        public bool Active => this.m_Hits > 0 && Time.time < this.m_Until;

        public static void Charge(GameObject owner, float multiplier, int hits, float seconds, GameObject glow, string effectName)
        {
            DemonOvercharge charge = owner.GetComponent<DemonOvercharge>();
            if (charge == null) charge = owner.AddComponent<DemonOvercharge>();

            charge.End();
            charge.m_Multiplier = Mathf.Max(1f, multiplier);
            charge.m_Hits = Mathf.Max(1, hits);
            charge.m_Until = Time.time + Mathf.Max(0.1f, seconds);
            charge.m_EffectName = effectName;
            if (glow != null) charge.m_Glow = Instantiate(glow, owner.transform.position, owner.transform.rotation, owner.transform);
            if (!string.IsNullOrEmpty(effectName)) DemonEffects.Apply(owner, effectName, seconds, owner);
            charge.enabled = true;
        }

        /// <summary>The multiplier for this hit (1 when not charged). Uses up one charged hit.</summary>
        public float Consume()
        {
            if (!this.Active) return 1f;
            this.m_Hits--;
            float multiplier = this.m_Multiplier;
            if (this.m_Hits <= 0) this.End();
            return multiplier;
        }

        private void Update()
        {
            if (!this.Active)
            {
                this.End();
                this.enabled = false;
            }
        }

        private void End()
        {
            this.m_Hits = 0;
            if (this.m_Glow != null) Destroy(this.m_Glow);
            this.m_Glow = null;
            if (!string.IsNullOrEmpty(this.m_EffectName)) DemonEffects.Remove(this.gameObject, this.m_EffectName);
        }

        private void OnDisable() => this.End();
    }

    // ROOT: --------------------------------------------------------------------------------------

    /// <summary>Pins a character to a spot (Spectral Chains): it can still turn and shoot.</summary>
    [AddComponentMenu("")]
    public class DemonRoot : MonoBehaviour
    {
        private Vector3 m_Anchor;
        private float m_Until;
        private float m_Slack;
        private UnityEngine.AI.NavMeshAgent m_Agent;

        public static DemonRoot Pin(Transform root, float seconds, float slack)
        {
            DemonRoot pin = root.GetComponent<DemonRoot>();
            if (pin == null) pin = root.gameObject.AddComponent<DemonRoot>();

            pin.m_Anchor = root.position;
            pin.m_Until = Time.time + Mathf.Max(0.1f, seconds);
            pin.m_Slack = Mathf.Max(0.05f, slack);
            pin.m_Agent = root.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (pin.m_Agent != null && pin.m_Agent.isOnNavMesh) pin.m_Agent.isStopped = true;
            pin.enabled = true;
            return pin;
        }

        public bool Active => Time.time < this.m_Until;

        private void LateUpdate()
        {
            if (!this.Active)
            {
                if (this.m_Agent != null && this.m_Agent.isOnNavMesh) this.m_Agent.isStopped = false;
                this.enabled = false;
                return;
            }

            Vector3 offset = this.transform.position - this.m_Anchor;
            offset.y = 0f;
            if (offset.magnitude > this.m_Slack)
            {
                DemonHit.MoveCharacter(this.transform, -offset + offset.normalized * this.m_Slack);
            }
        }
    }
}
