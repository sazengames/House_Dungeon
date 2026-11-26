// DEMON INCURSION: Mimic Loot.
// Two parts:
//  - Mimic Disguise (component on the AI): it sits still looking like a loot container (your
//    chest model), Passive, until something hostile comes close, it is hurt, or the GC2
//    instruction "Reveal Emerald Mimic" runs (e.g. from the container's interact). Then it
//    shows its real body and attacks.
//  - Mimic Ambush (ability): the lunge-and-bite it opens with: a short jump forward, a stun and
//    a heavy hit on everything hostile in front.
// Create: Assets > Create > Emerald AI > Ability > Demon > Mimic Ambush
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using EmeraldAI;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Mimic Ambush Ability", menuName = "Emerald AI/Ability/Demon/Mimic Ambush")]
    public class MimicAmbushAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public MimicAmbushData AmbushSettings = new MimicAmbushData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Ambushed", Duration = 1.5f };
        public AbilityData.KnockbackData KnockbackSettings;
        public AbilityData.StunnedData StunnedSettings;
        public AbilityData.DamageData DamageSettings;

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            MonoBehaviour runner = DemonHit.Runner(Owner);
            if (runner != null) runner.StartCoroutine(this.Lunge(Owner));
        }

        private IEnumerator Lunge(GameObject owner)
        {
            MimicAmbushData data = AmbushSettings;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            Transform target = GetTarget(owner, AbilityData.TargetTypes.CurrentTarget);

            Vector3 direction = owner.transform.forward;
            if (target != null)
            {
                direction = target.position - owner.transform.position;
                direction.y = 0f;
                direction = direction.sqrMagnitude > 0.01f ? direction.normalized : owner.transform.forward;
                owner.transform.rotation = Quaternion.LookRotation(direction);
            }

            DemonFx.Sound(data.LungeSound, owner.transform.position);

            NavMeshAgent agent = emerald != null ? emerald.m_NavMeshAgent : null;
            float moved = 0f;
            float time = Mathf.Max(0.05f, data.LungeTime);
            float speed = data.LungeDistance / time;

            while (moved < data.LungeDistance && owner != null)
            {
                float step = speed * Time.deltaTime;
                if (target != null && (target.position - owner.transform.position).magnitude < 1.2f) break;

                Vector3 next = owner.transform.position + direction * step;
                if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Move(direction * step);
                else owner.transform.position = next;

                moved += step;
                yield return null;
            }

            if (owner == null || !DemonHit.CanAct(emerald)) yield break;

            DemonFx.Spawn(data.BiteEffect, owner.transform.position + direction + Vector3.up, Quaternion.LookRotation(direction), 1.5f);
            DemonFx.Sound(data.BiteSound, owner.transform.position);

            DemonHitModules modules = new DemonHitModules(KnockbackSettings, StunnedSettings, null, DamageSettings);
            foreach (Transform root in DemonMelee.InFront(owner, data.BiteRange, data.BiteAngle))
            {
                if (DemonHit.Apply(this, owner, root.gameObject, direction, modules, null, 1f, null, false))
                {
                    EffectSettings.ApplyTo(root.gameObject, owner);
                }
            }
        }
    }

    [Serializable]
    public class MimicAmbushData
    {
        public float LungeDistance = 2.5f;
        public float LungeTime = 0.2f;
        public float BiteRange = 2f;
        public float BiteAngle = 110f;
        public AudioClip LungeSound;
        public AudioClip BiteSound;
        public GameObject BiteEffect;
    }

    /// <summary>Makes an Emerald AI pose as a loot container until revealed.</summary>
    [AddComponentMenu("Game Creator/Emerald AI/Emerald Mimic Disguise")]
    [DisallowMultipleComponent]
    public class MimicDisguise : MonoBehaviour
    {
        [Tooltip("Shown while disguised (a child object with the chest/crate model)")]
        [SerializeField] private GameObject m_Disguise;
        [Tooltip("Hidden while disguised (the AI's real body). Empty = every renderer except the disguise")]
        [SerializeField] private GameObject m_Body;

        [Header("Reveal When")]
        [Tooltip("Something hostile comes this close. 0 = never")]
        [SerializeField] private float m_RevealDistance = 2f;
        [SerializeField] private bool m_RevealWhenHurt = true;
        [Tooltip("Reveal again after resetting (pooled/respawned AIs)")]
        [SerializeField] private bool m_DisguiseOnEnable = true;

        [Header("Reveal")]
        [SerializeField] private GameObject m_RevealEffect;
        [SerializeField] private List<AudioClip> m_RevealSounds = new List<AudioClip>();

        private EmeraldSystem m_Emerald;
        private EmeraldBehaviors.BehaviorTypes m_Behavior = EmeraldBehaviors.BehaviorTypes.Aggressive;
        private bool m_Captured;

        public bool Disguised { get; private set; }

        private void OnEnable()
        {
            this.m_Emerald = this.GetComponent<EmeraldSystem>();
            if (this.m_DisguiseOnEnable) this.StartCoroutine(this.DisguiseNextFrame());
        }

        private void OnDisable()
        {
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
                this.m_Emerald.HealthComponent.OnTakeAnyDamage -= this.OnHurt;
        }

        private IEnumerator DisguiseNextFrame()
        {
            yield return null; // let Emerald finish its own setup first
            this.Disguise();
        }

        public void Disguise()
        {
            if (this.m_Emerald == null) return;

            if (!this.m_Captured)
            {
                this.m_Behavior = this.m_Emerald.BehaviorsComponent.CurrentBehaviorType;
                this.m_Captured = true;
            }

            this.m_Emerald.BehaviorsComponent.CurrentBehaviorType = EmeraldBehaviors.BehaviorTypes.Passive;
            DemonHit.Hold(this.m_Emerald, true);
            this.ShowBody(false);
            this.Disguised = true;

            if (this.m_Emerald.HealthComponent != null)
            {
                this.m_Emerald.HealthComponent.OnTakeAnyDamage -= this.OnHurt;
                this.m_Emerald.HealthComponent.OnTakeAnyDamage += this.OnHurt;
            }
        }

        public void Reveal(Transform attackTarget = null)
        {
            if (!this.Disguised || this.m_Emerald == null) return;
            this.Disguised = false;

            this.ShowBody(true);
            DemonHit.Hold(this.m_Emerald, false);
            this.m_Emerald.BehaviorsComponent.CurrentBehaviorType = this.m_Behavior;

            DemonFx.Spawn(this.m_RevealEffect, this.transform.position, this.transform.rotation, 2f);
            DemonFx.Sound(this.m_RevealSounds, this.transform.position);

            if (attackTarget == null) attackTarget = this.ClosestHostile(15f);
            if (attackTarget != null) EmeraldAPI.Combat.OverrideCombatTarget(this.m_Emerald, attackTarget);
        }

        private void OnHurt()
        {
            if (this.m_RevealWhenHurt) this.Reveal(this.m_Emerald.CombatComponent.LastAttacker);
        }

        private void Update()
        {
            if (!this.Disguised || this.m_RevealDistance <= 0f) return;
            Transform hostile = this.ClosestHostile(this.m_RevealDistance);
            if (hostile != null) this.Reveal(hostile);
        }

        private Transform ClosestHostile(float radius)
        {
            Transform best = null;
            float bestDistance = float.MaxValue;
            foreach (Transform root in DemonHit.InRadius(this.gameObject, this.transform.position, radius, true))
            {
                float distance = (root.position - this.transform.position).sqrMagnitude;
                if (distance < bestDistance) { best = root; bestDistance = distance; }
            }

            return best;
        }

        private void ShowBody(bool body)
        {
            if (this.m_Disguise != null) this.m_Disguise.SetActive(!body);

            if (this.m_Body != null)
            {
                this.m_Body.SetActive(body);
                return;
            }

            foreach (Renderer renderer in this.GetComponentsInChildren<Renderer>(true))
            {
                if (this.m_Disguise != null && renderer.transform.IsChildOf(this.m_Disguise.transform)) continue;
                if (renderer is LineRenderer || renderer is ParticleSystemRenderer) continue;
                renderer.enabled = body;
            }
        }
    }

    [Title("Reveal Emerald Mimic")]
    [Description("Makes a disguised Mimic show itself and attack (e.g. from the fake container's interact)")]
    [Category("Emerald AI/Reveal Emerald Mimic")]
    [Parameter("Mimic", "The AI with the Emerald Mimic Disguise")]
    [Parameter("Attack", "Who it attacks first, usually the Player")]
    [Keywords("Mimic", "Chest", "Loot", "Ambush", "Trap", "Emerald")]
    [Image(typeof(IconSkull), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionEmeraldRevealMimic : Instruction
    {
        [SerializeField] private PropertyGetGameObject m_Mimic = GetGameObjectSelf.Create();
        [SerializeField] private PropertyGetGameObject m_Attack = GetGameObjectTarget.Create();

        public override string Title => $"Reveal Mimic {this.m_Mimic}";

        protected override Task Run(Args args)
        {
            GameObject mimic = this.m_Mimic.Get(args);
            MimicDisguise disguise = mimic != null ? mimic.GetComponentInParent<MimicDisguise>() : null;
            if (disguise == null) return DefaultResult;

            GameObject attack = this.m_Attack.Get(args);
            disguise.Reveal(attack != null ? EmeraldBridge.TargetRoot(attack) : null);
            return DefaultResult;
        }
    }
}
