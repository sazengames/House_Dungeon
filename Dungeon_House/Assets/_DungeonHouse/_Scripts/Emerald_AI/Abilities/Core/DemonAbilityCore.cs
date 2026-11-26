// DEMON INCURSION: shared code for the Demon abilities (Emerald AI). Damage, knockback, stun
// and slow work exactly like Emerald's own abilities (Location Based Damage, crits, damage
// over time), plus each AI's Emerald Combat Modifiers.
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    /// <summary>The usual Emerald hit modules of an ability, passed around together.</summary>
    public struct DemonHitModules
    {
        public AbilityData.KnockbackData Knockback;
        public AbilityData.StunnedData Stunned;
        public AbilityData.SlowedData Slowed;
        public AbilityData.DamageData Damage;

        public DemonHitModules(AbilityData.KnockbackData knockback, AbilityData.StunnedData stunned,
            AbilityData.SlowedData slowed, AbilityData.DamageData damage)
        {
            this.Knockback = knockback;
            this.Stunned = stunned;
            this.Slowed = slowed;
            this.Damage = damage;
        }
    }

    /// <summary>A named effect (see DemonEffects) an ability can put on what it hits.</summary>
    [Serializable]
    public class DemonEffectData
    {
        [Tooltip("Effect name for GC2 (\"On Demon Ability Effect\" / \"Has Demon Ability Effect\"). Empty = none")]
        public string EffectName = "";
        [Tooltip("How long the effect lasts, in seconds")]
        public float Duration = 3f;

        public void ApplyTo(GameObject target, GameObject source)
        {
            if (!string.IsNullOrEmpty(this.EffectName)) DemonEffects.Apply(target, this.EffectName, this.Duration, source);
        }
    }

    /// <summary>An empty object to run coroutines on when the AI itself may die or be despawned.</summary>
    [AddComponentMenu("")]
    public class DemonCoroutineHost : MonoBehaviour { }

    public static class DemonHit
    {
        private static readonly Collider[] OVERLAP = new Collider[128];

        // ACTORS: --------------------------------------------------------------------------------

        public static MonoBehaviour Runner(GameObject owner)
        {
            if (owner == null) return null;
            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            return emerald != null ? emerald : owner.GetComponent<MonoBehaviour>();
        }

        /// <summary>False while the AI is dead, dodging, stunned or getting hit.</summary>
        public static bool CanAct(EmeraldSystem emerald)
        {
            if (emerald == null) return true;
            EmeraldAnimation anim = emerald.AnimationComponent;
            return anim != null && !anim.IsDead && !anim.IsDodging && !anim.IsStunned && !anim.IsGettingHit;
        }

        public static bool IsDead(EmeraldSystem emerald) => emerald == null || EmeraldBridge.IsDead(emerald);

        /// <summary>Muzzle position: the attack transform, else the chest of the AI.</summary>
        public static Vector3 Muzzle(GameObject owner, Transform attackTransform)
        {
            if (attackTransform != null) return attackTransform.position;
            return owner.transform.position + Vector3.up * 1.5f;
        }

        public static Vector3 AimPoint(Transform target)
        {
            if (target == null) return Vector3.zero;
            ICombat combat = target.GetComponentInParent<ICombat>();
            return combat != null ? combat.DamagePosition() : target.position + Vector3.up;
        }

        /// <summary>Holds the AI in place (NavMeshAgent stopped) or lets it move again.</summary>
        public static void Hold(EmeraldSystem emerald, bool hold)
        {
            if (emerald == null || emerald.m_NavMeshAgent == null || !emerald.m_NavMeshAgent.isOnNavMesh) return;
            emerald.m_NavMeshAgent.isStopped = hold;
        }

        public static void FaceTowards(GameObject owner, Vector3 point, float degreesPerSecond)
        {
            Vector3 flat = point - owner.transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.0001f) return;

            Quaternion goal = Quaternion.LookRotation(flat);
            owner.transform.rotation = Quaternion.RotateTowards(owner.transform.rotation, goal, degreesPerSecond * Time.deltaTime);
        }

        // RELATIONS: -----------------------------------------------------------------------------

        public static bool IsHostile(GameObject owner, Transform root)
        {
            if (root == null) return false;
            if (owner == null) return true;
            if (root == owner.transform) return false;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            if (emerald == null || emerald.DetectionComponent == null) return true;
            return emerald.DetectionComponent.GetTargetFactionRelation(root) == "Enemy";
        }

        public static bool IsFriendly(GameObject owner, Transform root)
        {
            if (owner == null || root == null) return false;
            if (root == owner.transform) return true;

            EmeraldSystem emerald = owner.GetComponent<EmeraldSystem>();
            if (emerald == null || emerald.DetectionComponent == null) return false;

            EmeraldSystem other = root.GetComponent<EmeraldSystem>();
            if (other != null && other.DetectionComponent != null &&
                other.DetectionComponent.CurrentFaction == emerald.DetectionComponent.CurrentFaction) return true;

            return emerald.DetectionComponent.GetTargetFactionRelation(root) == "Friendly";
        }

        // FINDING TARGETS: -----------------------------------------------------------------------

        /// <summary>
        /// Every damageable character root (AI or player) inside a sphere. Hostile Only uses the
        /// owner's factions. One entry per character, however many colliders it has.
        /// </summary>
        public static List<Transform> InRadius(GameObject owner, Vector3 center, float radius, bool hostileOnly,
            bool includeOwner = false)
        {
            List<Transform> result = new List<Transform>();
            HashSet<Transform> seen = new HashSet<Transform>();

            int count = Physics.OverlapSphereNonAlloc(center, radius, OVERLAP, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider collider = OVERLAP[i];
                if (collider == null) continue;

                Transform root = EmeraldBridge.TargetRoot(collider.gameObject);
                if (root == null || !seen.Add(root)) continue;
                if (root.GetComponent<IDamageable>() == null) continue;
                if (owner != null && root == owner.transform && !includeOwner) continue;
                if (hostileOnly && !IsHostile(owner, root)) continue;

                result.Add(root);
            }

            return result;
        }

        public static bool HasLineOfSight(Vector3 from, Transform target, LayerMask blockers, GameObject owner = null)
        {
            if (target == null) return false;

            Vector3 to = AimPoint(target);
            Vector3 direction = to - from;
            float distance = direction.magnitude;
            if (distance < 0.01f) return true;

            RaycastHit[] hits = Physics.RaycastAll(from, direction / distance, distance, blockers, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hits)
            {
                Transform hitTransform = hit.collider.transform;
                if (owner != null && hitTransform.IsChildOf(owner.transform)) continue;
                if (hitTransform.IsChildOf(target) || EmeraldBridge.TargetRoot(hit.collider.gameObject) == target) continue;
                return false;
            }

            return true;
        }

        // DAMAGE: --------------------------------------------------------------------------------

        /// <summary>
        /// Hits one object (a collider, a Location Based Damage part or a character root) with the
        /// ability's Knockback, Slowed, Stunned and Damage modules, like Emerald's Bullet Projectile.
        /// Returns true if it was a valid target. Damage Scale multiplies the damage (e.g. falloff).
        /// </summary>
        public static bool Apply(EmeraldAbilityObject ability, GameObject owner, GameObject hitObject, Vector3 direction,
            DemonHitModules modules, HashSet<Transform> alreadyHit = null, float damageScale = 1f,
            MonoBehaviour runner = null, bool checkDetectionLayers = true)
        {
            if (hitObject == null) return false;
            if (runner == null) runner = Runner(owner);

            EmeraldSystem emerald = owner != null ? owner.GetComponent<EmeraldSystem>() : null;
            LocationBasedDamageArea area = hitObject.GetComponent<LocationBasedDamageArea>();

            // Only damage layers in the AI's Detection Layer Mask, or Location Based Damage colliders
            if (checkDetectionLayers && emerald != null && area == null &&
                ((1 << hitObject.layer) & emerald.DetectionComponent.DetectionLayerMask) == 0)
            {
                Transform root = EmeraldBridge.TargetRoot(hitObject);
                if (root == null || ((1 << root.gameObject.layer) & emerald.DetectionComponent.DetectionLayerMask) == 0) return false;
            }

            // Teleporting targets are skipped
            if (area != null && area.EmeraldComponent != null && area.EmeraldComponent.transform.localScale == Vector3.one * 0.003f) return false;
            if (hitObject.transform.localScale == Vector3.one * 0.003f) return false;

            ICombat combat = hitObject.GetComponentInParent<ICombat>();
            Transform targetRoot = combat != null ? combat.TargetTransform() : EmeraldBridge.TargetRoot(hitObject);
            if (owner != null && targetRoot == owner.transform) return false;
            if (alreadyHit != null && targetRoot != null && !alreadyHit.Add(targetRoot)) return false;

            CombatModifierValues mods = EmeraldCombatModifiers.ValuesOf(owner);

            if (modules.Knockback != null && modules.Knockback.Enabled && combat != null && runner != null &&
                Roll(modules.Knockback.OddsToKnockback * mods.KnockbackChanceMultiplier))
            {
                Vector3 flat = direction;
                flat.y = 0f;
                if (flat.sqrMagnitude < 0.0001f && owner != null) flat = targetRoot.position - owner.transform.position;
                flat.y = 0f;
                runner.StartCoroutine(modules.Knockback.KnockbackSequence(flat.normalized, combat.TargetTransform(), combat));
            }

            if (modules.Slowed != null && modules.Slowed.Enabled && combat != null && runner != null &&
                Roll(modules.Slowed.OddsToSlow * mods.SlowChanceMultiplier))
            {
                EmeraldSystem targetEmerald = area != null ? area.EmeraldComponent : combat.TargetTransform().GetComponent<EmeraldSystem>();
                if (targetEmerald != null &&
                    (!targetEmerald.AnimationComponent.IsSlowed ||
                     targetEmerald.AIAnimator.speed >= modules.Slowed.SlowPercentage * 0.01f))
                {
                    if (targetEmerald.CombatComponent.SlowedCoroutine != null) runner.StopCoroutine(targetEmerald.CombatComponent.SlowedCoroutine);
                    targetEmerald.CombatComponent.SlowedCoroutine = runner.StartCoroutine(modules.Slowed.SlowEffectSequence(combat.TargetTransform(), combat));
                }
            }

            if (modules.Stunned != null && modules.Stunned.Enabled && combat != null &&
                Roll(modules.Stunned.OddsToStun * mods.StunChanceMultiplier))
            {
                combat.TriggerStun(modules.Stunned.StunLength);
            }

            if (modules.Damage == null || !modules.Damage.Enabled || damageScale <= 0f) return true;

            bool crit = modules.Damage.UseCriticalHits &&
                        (modules.Damage.GenerateCritHit() || (mods.CritChanceBonus > 0f && Roll(mods.CritChanceBonus)));
            int amount = Mathf.Max(1, Mathf.RoundToInt(modules.Damage.GenerateDamage(crit) * damageScale));
            int ragdoll = modules.Damage.BaseDamageSettings != null ? modules.Damage.BaseDamageSettings.RagdollForce : 50;
            Transform attacker = owner != null ? owner.transform : null;

            if (area != null)
            {
                area.DamageArea(amount, attacker, ragdoll, crit);
                if (owner != null && targetRoot != null) modules.Damage.DamageTargetOverTime(ability, modules.Damage, owner, targetRoot.gameObject);
                return true;
            }

            IDamageable damageable = hitObject.GetComponentInParent<IDamageable>();
            if (damageable == null) return true; // walls, props: effects only

            damageable.Damage(amount, attacker, ragdoll, crit);

            Component damagedComponent = damageable as Component;
            if (owner != null && damagedComponent != null)
            {
                modules.Damage.DamageTargetOverTime(ability, modules.Damage, owner, damagedComponent.gameObject);
            }

            return true;
        }

        /// <summary>
        /// Damages everything in a sphere. Falloff: damage drops to Edge Damage at the edge.
        /// Returns the characters that were hit.
        /// </summary>
        public static List<Transform> Explode(EmeraldAbilityObject ability, GameObject owner, Vector3 center, float radius,
            DemonHitModules modules, bool hostileOnly, float edgeDamage = 1f, MonoBehaviour runner = null,
            LayerMask? blockers = null)
        {
            List<Transform> hit = new List<Transform>();
            foreach (Transform root in InRadius(owner, center, radius, hostileOnly))
            {
                if (blockers.HasValue && !HasLineOfSight(center + Vector3.up * 0.3f, root, blockers.Value)) continue;

                float distance = Vector3.Distance(center, root.position);
                float scale = Mathf.Lerp(1f, Mathf.Clamp01(edgeDamage), Mathf.Clamp01(distance / Mathf.Max(0.01f, radius)));
                Vector3 direction = root.position - center;

                if (Apply(ability, owner, root.gameObject, direction, modules, null, scale, runner, false)) hit.Add(root);
            }

            return hit;
        }

        public static bool Roll(float percent) => UnityEngine.Random.value * 100f < percent;

        // HITSCAN: -------------------------------------------------------------------------------

        private static readonly RaycastHit[] HITS = new RaycastHit[64];

        private class HitComparer : IComparer<RaycastHit>
        {
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        private static readonly HitComparer COMPARER = new HitComparer();

        /// <summary>
        /// Fires one instant ray. For every hit (up to Pierces + 1) it plays the impact and calls
        /// onHit(hit). Returns where the ray ended (for the tracer line).
        /// </summary>
        public static Vector3 Ray(GameObject owner, Vector3 origin, Vector3 direction, float maxDistance, LayerMask mask,
            int pierces, bool hitTriggers, Action<RaycastHit> onHit)
        {
            maxDistance = Mathf.Max(0.01f, maxDistance);
            int count = Physics.RaycastNonAlloc(origin, direction, HITS, maxDistance, mask,
                hitTriggers ? QueryTriggerInteraction.Collide : QueryTriggerInteraction.Ignore);

            Array.Sort(HITS, 0, count, COMPARER);

            int allowed = Mathf.Max(0, pierces) + 1;
            int used = 0;
            Vector3 end = origin + direction * maxDistance;

            for (int i = 0; i < count && used < allowed; i++)
            {
                RaycastHit hit = HITS[i];
                if (hit.collider == null) continue;
                if (owner != null && hit.collider.transform.IsChildOf(owner.transform)) continue;

                used++;
                end = hit.point;
                onHit?.Invoke(hit);
            }

            return end;
        }

        /// <summary>On a miss, a direction aimed beside the target (mostly left/right).</summary>
        public static Vector3 MissDirection(Vector3 origin, Vector3 aim, float targetDistance, Vector2 missDistance, float multiplier)
        {
            Vector3 point = origin + aim * Mathf.Max(1f, targetDistance);

            Vector3 right = Vector3.Cross(Vector3.up, aim);
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(aim, right).normalized;

            float angle = UnityEngine.Random.value * Mathf.PI * 2f;
            float min = Mathf.Min(missDistance.x, missDistance.y);
            float max = Mathf.Max(missDistance.x, missDistance.y);
            float miss = UnityEngine.Random.Range(min, max) * Mathf.Max(0f, multiplier);

            Vector3 offset = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle) * 0.5f) * miss;
            return (point + offset - origin).normalized;
        }

        /// <summary>A random direction inside a cone. Bias 0 = centre, 1 = anywhere (like GC2).</summary>
        public static Vector3 Spread(Vector3 direction, float degrees, float bias = 1f)
        {
            if (degrees <= 0f) return direction;

            float radius = 1f - Mathf.Pow(UnityEngine.Random.value, Mathf.Clamp01(bias));
            float angle = UnityEngine.Random.value * Mathf.PI * 2f;
            Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (radius * degrees);
            return Quaternion.LookRotation(direction) * Quaternion.Euler(offset.y, offset.x, 0f) * Vector3.forward;
        }

        /// <summary>Closest distance between a point and a line segment.</summary>
        public static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(point, a + ab * t);
        }

        // MOVEMENT: ------------------------------------------------------------------------------

        /// <summary>Moves a character root by an offset: NavMeshAgent, CharacterController, or transform.</summary>
        public static void MoveCharacter(Transform root, Vector3 delta)
        {
            if (root == null) return;

            NavMeshAgent agent = root.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.Warp(root.position + delta);
                return;
            }

            CharacterController controller = root.GetComponent<CharacterController>();
            if (controller != null && controller.enabled)
            {
                controller.Move(delta);
                return;
            }

            root.position += delta;
        }
    }

    /// <summary>Effects and sounds.</summary>
    public static class DemonFx
    {
        public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, float seconds, Transform parent = null)
        {
            if (prefab == null) return null;
            GameObject spawned = EmeraldObjectPool.SpawnEffect(prefab, position, rotation, Mathf.Max(0.05f, seconds));
            if (spawned != null && parent != null) spawned.transform.SetParent(parent, true);
            return spawned;
        }

        public static void Sound(AudioClip clip, Vector3 position, float volume = 1f)
        {
            if (clip != null) AudioSource.PlayClipAtPoint(clip, position, volume);
        }

        public static void Sound(List<AudioClip> clips, Vector3 position, float volume = 1f)
        {
            if (clips == null || clips.Count == 0) return;
            Sound(clips[UnityEngine.Random.Range(0, clips.Count)], position, volume);
        }

        /// <summary>Plays GC2 Material Sounds at a hit (sound depends on the surface).</summary>
        public static void Impact(GameObject owner, RaycastHit hit, MaterialSoundsAsset sounds, GameObject effect, float effectSeconds)
        {
            if (sounds != null)
            {
                MaterialSounds.Play(
                    new Args(owner, hit.collider.gameObject), hit.point, hit.normal,
                    hit.collider.gameObject, sounds, UnityEngine.Random.Range(-180f, 180f)
                );
            }

            if (effect != null)
            {
                Quaternion rotation = hit.normal.sqrMagnitude > 0f ? Quaternion.LookRotation(hit.normal) : Quaternion.identity;
                Spawn(effect, hit.point, rotation, effectSeconds);
            }
        }
    }
}
