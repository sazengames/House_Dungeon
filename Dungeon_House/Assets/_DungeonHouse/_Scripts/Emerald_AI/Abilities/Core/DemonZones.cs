// DEMON INCURSION: things a Demon ability leaves in the world that keep going on their own,
// even if the AI that made them dies: a lingering damage zone and a delayed blast.
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    /// <summary>A damage zone on the ground (Corruption Pool). Ticks damage on what's inside.</summary>
    [AddComponentMenu("")]
    public class DemonHazardZone : MonoBehaviour
    {
        public EmeraldAbilityObject Ability;
        public GameObject Owner;
        public DemonHitModules Modules;
        public DemonEffectData Effect;
        public float Radius = 3f;
        public float Duration = 6f;
        public float TickRate = 0.5f;
        public bool HostileOnly = true;
        public Action<DemonHazardZone> OnEnd;

        private float m_Started;

        public static DemonHazardZone Spawn(Vector3 position, float radius, float duration, float tickRate)
        {
            GameObject go = new GameObject("Demon Hazard Zone");
            go.transform.position = position;

            DemonHazardZone zone = go.AddComponent<DemonHazardZone>();
            zone.Radius = radius;
            zone.Duration = duration;
            zone.TickRate = Mathf.Max(0.05f, tickRate);
            return zone;
        }

        public void Begin()
        {
            this.m_Started = Time.time;
            this.StartCoroutine(this.Run());
        }

        private IEnumerator Run()
        {
            WaitForSeconds wait = new WaitForSeconds(this.TickRate);
            while (Time.time - this.m_Started < this.Duration)
            {
                GameObject owner = this.Owner != null ? this.Owner : null;
                foreach (Transform root in DemonHit.InRadius(owner, this.transform.position, this.Radius, this.HostileOnly))
                {
                    // ignore things high above the zone
                    if (root.position.y > this.transform.position.y + 2.5f) continue;

                    DemonHit.Apply(this.Ability, owner, root.gameObject, root.position - this.transform.position,
                        this.Modules, null, 1f, this, false);
                    this.Effect?.ApplyTo(root.gameObject, owner);
                }

                yield return wait;
            }

            this.OnEnd?.Invoke(this);

            // knockback and slow coroutines run on this object: let them finish first
            yield return new WaitForSeconds(DemonZoneUtil.Linger(this.Modules));
            Destroy(this.gameObject);
        }
    }

    /// <summary>A warning circle, then a blast (Mortar, delayed explosions).</summary>
    [AddComponentMenu("")]
    public class DemonDelayedBlast : MonoBehaviour
    {
        public EmeraldAbilityObject Ability;
        public GameObject Owner;
        public DemonHitModules Modules;
        public DemonEffectData Effect;
        public float Radius = 4f;
        public float EdgeDamage = 0.35f;
        public bool HostileOnly = true;

        public GameObject ShellPrefab;
        public Vector3 ShellFrom;
        public float ShellArcHeight = 8f;

        public GameObject ExplosionEffect;
        public float ExplosionEffectSeconds = 3f;
        public List<AudioClip> ExplosionSounds = new List<AudioClip>();
        public Action<Vector3> OnExplode;

        public static DemonDelayedBlast Spawn(Vector3 position)
        {
            GameObject go = new GameObject("Demon Delayed Blast");
            go.transform.position = position;
            return go.AddComponent<DemonDelayedBlast>();
        }

        public void Begin(float delay, DemonMarkerData marker)
        {
            DemonGroundMarker.Show(this.transform.position, this.Radius, delay, marker);
            this.StartCoroutine(this.Run(delay));
        }

        private IEnumerator Run(float delay)
        {
            GameObject shell = null;
            if (this.ShellPrefab != null)
            {
                shell = Instantiate(this.ShellPrefab, this.ShellFrom, Quaternion.identity);
            }

            float started = Time.time;
            Vector3 target = this.transform.position;
            Vector3 previous = this.ShellFrom;

            while (Time.time - started < delay)
            {
                if (shell != null)
                {
                    float t = (Time.time - started) / delay;
                    Vector3 position = Vector3.Lerp(this.ShellFrom, target, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * this.ShellArcHeight);
                    shell.transform.position = position;
                    if ((position - previous).sqrMagnitude > 0.0001f) shell.transform.rotation = Quaternion.LookRotation(position - previous);
                    previous = position;
                }

                yield return null;
            }

            if (shell != null) Destroy(shell);

            DemonFx.Spawn(this.ExplosionEffect, target, Quaternion.identity, this.ExplosionEffectSeconds);
            DemonFx.Sound(this.ExplosionSounds, target);

            GameObject owner = this.Owner != null ? this.Owner : null;
            List<Transform> hit = DemonHit.Explode(this.Ability, owner, target, this.Radius, this.Modules,
                this.HostileOnly, this.EdgeDamage, this);

            if (this.Effect != null)
            {
                foreach (Transform root in hit) this.Effect.ApplyTo(root.gameObject, owner);
            }

            this.OnExplode?.Invoke(target);

            // knockback and slow coroutines run on this object: let them finish first
            yield return new WaitForSeconds(DemonZoneUtil.Linger(this.Modules));
            Destroy(this.gameObject);
        }
    }

    internal static class DemonZoneUtil
    {
        public static float Linger(DemonHitModules modules)
        {
            float seconds = 1.5f;
            if (modules.Slowed != null && modules.Slowed.Enabled) seconds = Mathf.Max(seconds, modules.Slowed.SlowDuration + 0.5f);
            return seconds;
        }
    }
}
