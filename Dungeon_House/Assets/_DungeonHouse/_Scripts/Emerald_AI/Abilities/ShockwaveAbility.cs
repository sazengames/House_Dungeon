// DEMON INCURSION: Ground Slam Shockwave (Emerald AI ability).
// Slams the ground: a ring spreads out from the AI. Anything hostile the ring passes is hit,
// unless it's in the air (jumping) or dodging/dashing at that moment.
// Create: Assets > Create > Emerald AI > Ability > Demon > Shockwave
using System;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Shockwave Ability", menuName = "Emerald AI/Ability/Demon/Shockwave")]
    public class ShockwaveAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public ShockwaveData WaveSettings = new ShockwaveData();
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
            ShockwaveData data = WaveSettings;
            Vector3 center = DemonGroundMarker.GroundPoint(Owner.transform.position);

            DemonFx.Spawn(data.SlamEffect, center, Quaternion.identity, 2f);
            DemonFx.Sound(data.SlamSounds, center);

            DemonShockwave wave = DemonShockwave.Spawn(center);
            wave.Ability = this;
            wave.Owner = Owner;
            wave.Modules = new DemonHitModules(KnockbackSettings, StunnedSettings, SlowedSettings, DamageSettings);
            wave.Effect = EffectSettings;
            wave.Data = data;
            wave.Begin();
        }
    }

    [Serializable]
    public class ShockwaveData
    {
        [Tooltip("How fast the ring spreads, metres per second")]
        public float Speed = 9f;
        public float MaxRadius = 10f;
        [Tooltip("How thick the ring is: targets this close to the ring's edge are hit")]
        public float Thickness = 0.8f;
        [Tooltip("Targets this high above the ground (jumping) are missed")]
        public float JumpClearance = 0.5f;
        [Tooltip("Dodging / dashing targets are missed")]
        public bool DodgeAvoids = true;
        [Tooltip("Damage at the outer edge (1 = full)")]
        [Range(0f, 1f)] public float EdgeDamage = 0.6f;
        public DemonMarkerData Ring = new DemonMarkerData { Color = new Color(1f, 0.6f, 0.2f, 0.9f), LineWidth = 0.25f };
        public GameObject SlamEffect;
        public List<AudioClip> SlamSounds = new List<AudioClip>();
    }

    [AddComponentMenu("")]
    [RequireComponent(typeof(LineRenderer))]
    public class DemonShockwave : MonoBehaviour
    {
        private const int SEGMENTS = 64;

        public EmeraldAbilityObject Ability;
        public GameObject Owner;
        public DemonHitModules Modules;
        public DemonEffectData Effect;
        public ShockwaveData Data;

        private readonly HashSet<Transform> m_Done = new HashSet<Transform>();
        private LineRenderer m_Line;
        private float m_Radius;
        private bool m_Running;

        public static DemonShockwave Spawn(Vector3 center)
        {
            GameObject go = new GameObject("Demon Shockwave");
            go.transform.position = center + Vector3.up * 0.05f;
            return go.AddComponent<DemonShockwave>();
        }

        public void Begin()
        {
            this.m_Line = this.GetComponent<LineRenderer>();
            this.m_Line.useWorldSpace = false;
            this.m_Line.loop = true;
            this.m_Line.positionCount = SEGMENTS;
            this.m_Line.sharedMaterial = DemonLine.DefaultMaterial();
            this.m_Line.startWidth = this.Data.Ring.LineWidth;
            this.m_Line.endWidth = this.Data.Ring.LineWidth;
            this.m_Line.startColor = this.Data.Ring.Color;
            this.m_Line.endColor = this.Data.Ring.Color;
            this.m_Line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            this.m_Running = true;
        }

        private void Update()
        {
            if (!this.m_Running) return;

            this.m_Radius += this.Data.Speed * Time.deltaTime;
            float t = Mathf.Clamp01(this.m_Radius / this.Data.MaxRadius);

            Color c = this.Data.Ring.Color;
            c.a *= 1f - t * 0.8f;
            this.m_Line.startColor = c;
            this.m_Line.endColor = c;
            for (int i = 0; i < SEGMENTS; i++)
            {
                float a = i * Mathf.PI * 2f / SEGMENTS;
                this.m_Line.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * this.m_Radius);
            }

            GameObject owner = this.Owner != null ? this.Owner : null;
            Vector3 center = this.transform.position;

            foreach (Transform root in DemonHit.InRadius(owner, center, this.m_Radius + this.Data.Thickness, true))
            {
                if (this.m_Done.Contains(root)) continue;

                Vector3 flat = root.position - center;
                flat.y = 0f;
                if (Mathf.Abs(flat.magnitude - this.m_Radius) > this.Data.Thickness) continue;

                this.m_Done.Add(root); // the ring passes each target once, hit or not

                Vector3 ground = DemonGroundMarker.GroundPoint(root.position + Vector3.up * 0.5f);
                if (root.position.y - ground.y > this.Data.JumpClearance) continue;

                ICombat combat = root.GetComponentInParent<ICombat>();
                if (this.Data.DodgeAvoids && combat != null && combat.IsDodging()) continue;

                float scale = Mathf.Lerp(1f, this.Data.EdgeDamage, t);
                if (DemonHit.Apply(this.Ability, owner, root.gameObject, flat, this.Modules, null, scale, this, false))
                {
                    this.Effect?.ApplyTo(root.gameObject, owner);
                }
            }

            if (this.m_Radius >= this.Data.MaxRadius)
            {
                this.m_Running = false;
                this.m_Line.enabled = false;
                Destroy(this.gameObject, DemonZoneUtil.Linger(this.Modules));
            }
        }
    }
}
