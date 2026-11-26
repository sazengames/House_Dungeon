// DEMON INCURSION: Night Stalker.
// The AI is invisible except when something hostile is close, it stands in a light, it was
// just hurt, or it's attacking. Use the ability to cloak for a while, or put the
// "Emerald Night Stalker" component on a prefab so it's always stalking.
// Create: Assets > Create > Emerald AI > Ability > Demon > Night Stalker
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Night Stalker Ability", menuName = "Emerald AI/Ability/Demon/Night Stalker")]
    public class NightStalkerAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public NightStalkerData StalkSettings = new NightStalkerData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            EmeraldNightStalker stalker = Owner.GetComponent<EmeraldNightStalker>();
            if (stalker == null) stalker = Owner.AddComponent<EmeraldNightStalker>();
            stalker.Cloak(StalkSettings, StalkSettings.Duration);

            DemonFx.Spawn(StalkSettings.CloakEffect, Owner.transform.position, Quaternion.identity, 1.5f);
            DemonFx.Sound(StalkSettings.CloakSounds, Owner.transform.position);
        }
    }

    [Serializable]
    public class NightStalkerData
    {
        [Tooltip("Seconds cloaked. 0 = forever")]
        public float Duration = 15f;
        [Tooltip("Seen when a hostile is this close")]
        public float RevealDistance = 4f;
        [Tooltip("Seen when standing inside a point/spot light's range")]
        public bool RevealedByLights = true;
        [Tooltip("Lights dimmer than this don't reveal it")]
        public float MinLightIntensity = 0.5f;
        [Tooltip("Seen for this many seconds after being hurt")]
        public float RevealWhenHurt = 1.5f;
        [Tooltip("Seen while attacking")]
        public bool RevealWhileAttacking = true;
        public GameObject CloakEffect;
        public List<AudioClip> CloakSounds = new List<AudioClip>();
    }

    [AddComponentMenu("Game Creator/Emerald AI/Emerald Night Stalker")]
    [DisallowMultipleComponent]
    public class EmeraldNightStalker : MonoBehaviour
    {
        [SerializeField] private NightStalkerData m_Settings = new NightStalkerData { Duration = 0f };
        [Tooltip("Cloaked from the start (for prefabs). Off = only when the ability is used")]
        [SerializeField] private bool m_CloakOnEnable = true;

        private EmeraldSystem m_Emerald;
        private float m_Until;
        private float m_HurtUntil;
        private bool m_Cloaked;
        private bool m_Visible = true;
        private float m_NextCheck;

        private void OnEnable()
        {
            this.m_Emerald = this.GetComponent<EmeraldSystem>();
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
            {
                this.m_Emerald.HealthComponent.OnTakeAnyDamage -= this.OnHurt;
                this.m_Emerald.HealthComponent.OnTakeAnyDamage += this.OnHurt;
            }

            this.m_Cloaked = this.m_CloakOnEnable;
            this.m_Until = float.MaxValue;
        }

        private void OnDisable()
        {
            if (this.m_Emerald != null && this.m_Emerald.HealthComponent != null)
                this.m_Emerald.HealthComponent.OnTakeAnyDamage -= this.OnHurt;
            this.Show(true);
        }

        public void Cloak(NightStalkerData settings, float seconds)
        {
            this.m_Settings = settings;
            this.m_Cloaked = true;
            this.m_Until = seconds > 0f ? Time.time + seconds : float.MaxValue;
        }

        private void OnHurt() => this.m_HurtUntil = Time.time + this.m_Settings.RevealWhenHurt;

        private void Update()
        {
            if (this.m_Cloaked && Time.time > this.m_Until) this.m_Cloaked = false;

            if (!this.m_Cloaked || EmeraldBridge.IsDead(this.m_Emerald))
            {
                this.Show(true);
                return;
            }

            if (Time.time < this.m_NextCheck) return;
            this.m_NextCheck = Time.time + 0.15f;

            this.Show(this.ShouldBeSeen());
        }

        private bool ShouldBeSeen()
        {
            NightStalkerData s = this.m_Settings;
            if (Time.time < this.m_HurtUntil) return true;
            if (s.RevealWhileAttacking && this.m_Emerald != null && this.m_Emerald.AnimationComponent.IsAttacking) return true;
            if (DemonHit.InRadius(this.gameObject, this.transform.position, s.RevealDistance, true).Count > 0) return true;

            if (s.RevealedByLights)
            {
                foreach (Light light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (light == null || !light.enabled || light.type == LightType.Directional) continue;
                    if (light.intensity < s.MinLightIntensity) continue;
                    if ((light.transform.position - this.transform.position).magnitude <= light.range * 0.6f) return true;
                }
            }

            return false;
        }

        private void Show(bool visible)
        {
            if (this.m_Visible == visible) return;
            this.m_Visible = visible;
            DemonVisibility.Set(this.gameObject, visible);
        }
    }
}
