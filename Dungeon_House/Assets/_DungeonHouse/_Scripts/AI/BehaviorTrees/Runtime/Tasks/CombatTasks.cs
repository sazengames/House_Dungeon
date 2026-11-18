// Demon Incursion Behavior Trees: combat tasks. Guns are GC2 Shooter weapons used like a player
// would: the AI Navigator pulls the trigger / reloads through the GC2 Shooter stance and aims
// through GC2 Facing, so the weapon's own GC2 rules (fire rate, Can Shoot, jams...) apply.
using System;
using DemonIncursion.AI;
using GameCreator.Runtime.Characters;
using UnityEngine;

namespace DemonIncursion.BehaviorTrees
{
    /// <summary>Base for tasks that use the character's weapons.</summary>
    [Serializable]
    public abstract class CombatTask : ActionTask
    {
        [NonSerialized] protected AINavigator Source;
        [NonSerialized] protected AIWeapons Weapons;
        [NonSerialized] protected AIPerception Perception;

        public override void OnAwake()
        {
            Source = Owner != null ? Owner.GetComponentInParent<AINavigator>() : null;
            Perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;
            Weapons = Character != null ? AIWeapons.Of(Character) : null;
            if (Weapons == null && Owner != null)
                Weapons = AIWeapons.Of(Owner);
        }

        protected AIWeapon CurrentWeapon => Weapons != null ? Weapons.CurrentWeapon : null;
    }

    /// <summary>Helpers shared by the combat tasks.</summary>
    public static class AICombatUtility
    {
        /// <summary>Clear shot from the weapon's muzzle (or the AI's eyes) to the target's body.</summary>
        public static bool HasLineOfFire(Task task, AIPerception perception, AIWeapons weapons, Character target, float targetHeight = 1.1f)
        {
            if (target == null || task.Owner == null)
                return false;

            Vector3 to = target.transform.position + Vector3.up * targetHeight;
            Vector3 from;
            AIWeapon weapon = weapons != null ? weapons.CurrentWeapon : null;
            if (weapon != null)
                from = weapon.MuzzlePosition;
            else if (perception != null)
                from = perception.EyePosition;
            else
                from = task.Owner.transform.position + Vector3.up * 1.4f;

            if (perception != null)
                return perception.HasLineOfSight(from, to, target.transform);

            // No perception: a plain raycast that ignores our own colliders
            Vector3 direction = to - from;
            float distance = direction.magnitude;
            if (distance < 0.01f)
                return true;

            RaycastHit[] hits = Physics.RaycastAll(from, direction / distance, distance, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Transform blocker = null;
            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.IsChildOf(task.Owner.transform))
                    continue;
                if (hit.distance < nearest)
                {
                    nearest = hit.distance;
                    blocker = hit.transform;
                }
            }

            return blocker == null || blocker.IsChildOf(target.transform);
        }
    }

    // ======================================================================
    // Actions
    // ======================================================================

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Aims at a character and shoots for a while (or a number of shots), then succeeds. Handles automatic and semi-auto weapons. Fails if there's no weapon or no target.")]
    public class Shoot : CombatTask
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Seconds to keep shooting. 0 = until Shots is reached.")]
        public SharedFloat duration = 1.5f;
        [Tooltip("Stop after this many shots. 0 = no limit (use Duration).")]
        public SharedInt shots = 0;
        [Tooltip("Random aim error, in metres at the target. 0 = perfect aim.")]
        public SharedFloat aimSpread = 0.4f;
        [Tooltip("Only pull the trigger when nothing is in the way.")]
        public bool requireLineOfFire = true;
        [Tooltip("Reload by itself when the magazine runs dry (keeps the task running).")]
        public bool autoReload = true;
        [Tooltip("Keep aiming at the target after the task ends.")]
        public bool keepAiming = false;

        [NonSerialized] private float _endTime;
        [NonSerialized] private int _fired;
        [NonSerialized] private bool _holding;
        [NonSerialized] private Vector3 _spreadOffset;
        [NonSerialized] private float _nextSpread;

        public override string GetSummary()
        {
            string who = AITaskUtility.Describe(target, targetVariable);
            if (shots.IsShared || shots.Value > 0)
                return $"{shots} shots at {who}";
            return $"{duration} s at {who}";
        }

        public override void OnStart()
        {
            _fired = 0;
            _holding = false;
            _endTime = TreeTime + Mathf.Max(0f, duration.Value);
            _nextSpread = 0f;
            if (Weapons != null)
                Weapons.WeaponFired += OnFired;
        }

        public override TaskStatus OnUpdate()
        {
            AIWeapon weapon = CurrentWeapon;
            if (Source == null || weapon == null)
                return TaskStatus.Failure;

            Character other = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
            if (other == null || !AITaskUtility.IsAlive(other))
                return TaskStatus.Failure;

            bool timeUp = duration.Value > 0f && TreeTime >= _endTime;
            bool shotsDone = shots.Value > 0 && _fired >= shots.Value;
            if (timeUp || shotsDone)
                return TaskStatus.Success;

            // Aim, with a little error that changes a few times a second
            if (TreeTime >= _nextSpread)
            {
                _nextSpread = TreeTime + 0.25f;
                Vector2 random = UnityEngine.Random.insideUnitCircle * Mathf.Max(0f, aimSpread.Value);
                _spreadOffset = new Vector3(random.x, UnityEngine.Random.Range(-0.2f, 0.2f) * aimSpread.Value, random.y);
            }

            Source.SetAimPoint(other.transform.position + Vector3.up * 1.1f + _spreadOffset);
            Source.SetAiming(true);

            // Out of ammo
            if (!weapon.HasAmmoForShot)
            {
                Release();
                if (weapon.IsReloading)
                    return TaskStatus.Running;
                if (autoReload && weapon.CanReload)
                {
                    Source.TapButton(IntentButton.Reload);
                    return TaskStatus.Running;
                }

                return TaskStatus.Failure;
            }

            if (requireLineOfFire && !AICombatUtility.HasLineOfFire(this, Perception, Weapons, other))
            {
                Release();
                return TaskStatus.Running;
            }

            // Pull the trigger: hold for automatic weapons, tap for the others
            if (weapon.Mode == TriggerMode.Automatic)
            {
                if (!_holding)
                {
                    Source.PressButton(IntentButton.Fire1);
                    _holding = true;
                }
            }
            else
            {
                Source.TapButton(IntentButton.Fire1);
            }

            return TaskStatus.Running;
        }

        private void Release()
        {
            if (_holding && Source != null)
                Source.ReleaseButton(IntentButton.Fire1);
            _holding = false;
        }

        private void OnFired(AIWeapon weapon) => _fired++;

        public override void OnEnd()
        {
            Release();
            if (Source != null)
            {
                Source.ReleaseButton(IntentButton.Fire1);
                if (!keepAiming)
                {
                    Source.SetAiming(false);
                    Source.ClearAim();
                }
            }

            if (Weapons != null)
                Weapons.WeaponFired -= OnFired;
        }

        public override void OnPause(bool paused)
        {
            if (paused)
                Release();
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Keeps aiming at a character (weapon raised). Runs until aborted, or succeeds right away if set.")]
    public class AimAt : CombatTask
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Succeed immediately and leave the aim on (until Clear Aim).")]
        public bool succeedImmediately = false;

        public override string GetSummary() => AITaskUtility.Describe(target, targetVariable);

        public override TaskStatus OnUpdate()
        {
            if (Source == null)
                return TaskStatus.Failure;

            Character other = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
            if (other == null)
                return TaskStatus.Failure;

            Source.SetAimTarget(other.transform);
            Source.SetAiming(true);
            return succeedImmediately ? TaskStatus.Success : TaskStatus.Running;
        }

        public override void OnEnd()
        {
            if (!succeedImmediately && Source != null)
            {
                Source.SetAiming(false);
                Source.ClearAim();
            }
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Reloads the held weapon and succeeds when done. Fails if it can't reload (full, or no spare ammo).")]
    public class Reload : CombatTask
    {
        [NonSerialized] private bool _started;
        [NonSerialized] private float _giveUp;

        public override void OnStart()
        {
            _started = false;
            _giveUp = TreeTime + 0.5f;
        }

        public override TaskStatus OnUpdate()
        {
            AIWeapon weapon = CurrentWeapon;
            if (weapon == null || Source == null)
                return TaskStatus.Failure;

            if (weapon.IsReloading)
            {
                _started = true;
                return TaskStatus.Running;
            }

            if (_started)
                return TaskStatus.Success;

            if (!weapon.CanReload)
                return TaskStatus.Failure;

            // GC2 starts the reload on the stance's next update
            if (TreeTime > _giveUp)
                return TaskStatus.Failure;

            Source.TapButton(IntentButton.Reload);
            return TaskStatus.Running;
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Dashes (GC2 Dash) away from, to the side of, or toward a character. Fails if the GC2 dash isn't ready.")]
    public class Dodge : CombatTask
    {
        public enum Direction { Sideways, Away, Toward, Random }

        public Direction direction = Direction.Sideways;
        public TargetSource from = TargetSource.PerceptionTarget;
        public SharedCharacter fromVariable = new SharedCharacter();
        [Tooltip("Dash speed (metres per second).")]
        public SharedFloat speed = 10f;
        [Tooltip("Dash length in seconds.")]
        public SharedFloat duration = 0.25f;

        public override string GetSummary() => $"{direction}";

        public override TaskStatus OnUpdate()
        {
            if (Character == null || !Character.Dash.CanDash())
                return TaskStatus.Failure;

            Vector3 self = Owner.transform.position;
            Character threat = AITaskUtility.ResolveTarget(from, fromVariable, Perception, Character);
            Vector3 away = threat != null ? self - threat.transform.position : -Owner.transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
                away = -Owner.transform.forward;
            away.Normalize();

            Vector3 side = Vector3.Cross(Vector3.up, away) * (UnityEngine.Random.value < 0.5f ? 1f : -1f);
            Vector3 dir;
            switch (direction)
            {
                case Direction.Away: dir = away; break;
                case Direction.Toward: dir = -away; break;
                case Direction.Random:
                    Vector2 r = UnityEngine.Random.insideUnitCircle.normalized;
                    dir = new Vector3(r.x, 0f, r.y);
                    break;
                default: dir = side; break;
            }

            if (Source != null)
                Source.Stop();
            _ = Character.Dash.Execute(dir, speed.Value, 1f, Mathf.Max(0.05f, duration.Value), 0.1f);
            return TaskStatus.Success;
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Presses a character button like a player would: tap, hold for a time, press, or release (Jump, Crouch, Interact, Sprint...). Succeeds.")]
    public class PressButton : ActionTask
    {
        public enum ButtonAction { Tap, HoldFor, Press, Release }

        public IntentButton button = IntentButton.Jump;
        public ButtonAction action = ButtonAction.Tap;
        [Tooltip("Seconds, for Hold For.")]
        public SharedFloat seconds = 0.5f;

        [NonSerialized] private AINavigator _source;

        public override string GetSummary() => action == ButtonAction.HoldFor ? $"hold {button} {seconds} s" : $"{action} {button}";

        public override void OnAwake() => _source = Owner != null ? Owner.GetComponentInParent<AINavigator>() : null;

        public override TaskStatus OnUpdate()
        {
            if (_source == null)
                return TaskStatus.Failure;

            switch (action)
            {
                case ButtonAction.HoldFor: _source.HoldButton(button, seconds.Value); break;
                case ButtonAction.Press: _source.PressButton(button); break;
                case ButtonAction.Release: _source.ReleaseButton(button); break;
                default: _source.TapButton(button); break;
            }

            return TaskStatus.Success;
        }
    }

    // ======================================================================
    // Conditionals
    // ======================================================================

    /// <summary>Base for weapon checks.</summary>
    [Serializable]
    public abstract class WeaponConditional : ConditionalTask
    {
        [NonSerialized] protected AIWeapons Weapons;
        [NonSerialized] protected AIPerception Perception;

        public override void OnAwake()
        {
            Weapons = Character != null ? AIWeapons.Of(Character) : null;
            if (Weapons == null && Owner != null)
                Weapons = AIWeapons.Of(Owner);
            Perception = Owner != null ? Owner.GetComponentInParent<AIPerception>() : null;
        }

        protected AIWeapon CurrentWeapon => Weapons != null ? Weapons.CurrentWeapon : null;
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Succeeds if the AI holds a weapon (optionally one with ammo ready).")]
    public class HasWeapon : WeaponConditional
    {
        public bool needsAmmo = false;

        public override TaskStatus OnUpdate()
        {
            AIWeapon weapon = CurrentWeapon;
            if (weapon == null)
                return TaskStatus.Failure;
            return !needsAmmo || weapon.HasAmmoForShot || weapon.CanReload ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Succeeds if the held weapon's magazine (or reserve) is below an amount. Weapons without a magazine never count as low.")]
    public class AmmoBelow : WeaponConditional
    {
        public enum Pool { Magazine, Reserve }

        public Pool pool = Pool.Magazine;
        public SharedInt amount = 1;
        [Tooltip("Only succeed if a reload is possible (there's spare ammo).")]
        public bool onlyIfCanReload = true;

        public override string GetSummary() => $"{pool} < {amount}";

        public override TaskStatus OnUpdate()
        {
            AIWeapon weapon = CurrentWeapon;
            if (weapon == null || !weapon.UsesMagazine)
                return TaskStatus.Failure;

            if (weapon.IsReloading)
                return TaskStatus.Failure;

            int value = pool == Pool.Magazine ? weapon.AmmoInMagazine : weapon.InfiniteReserve ? int.MaxValue : weapon.ReserveAmmo;
            if (value >= amount.Value)
                return TaskStatus.Failure;

            return !onlyIfCanReload || weapon.CanReload ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Succeeds while the held weapon is reloading.")]
    public class IsReloading : WeaponConditional
    {
        public override TaskStatus OnUpdate()
        {
            AIWeapon weapon = CurrentWeapon;
            return weapon != null && weapon.IsReloading ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Succeeds if a shot from the weapon would reach the target without hitting a wall first.")]
    public class HasLineOfFire : WeaponConditional
    {
        public TargetSource target = TargetSource.PerceptionTarget;
        public SharedCharacter targetVariable = new SharedCharacter();
        [Tooltip("Fail if the target is further than this (0 = no limit).")]
        public SharedFloat maxDistance = 0f;

        public override string GetSummary() => AITaskUtility.Describe(target, targetVariable);

        public override TaskStatus OnUpdate()
        {
            Character other = AITaskUtility.ResolveTarget(target, targetVariable, Perception, Character);
            if (other == null)
                return TaskStatus.Failure;

            if (maxDistance.Value > 0f && AITaskUtility.FlatDistance(Owner.transform.position, other.transform.position) > maxDistance.Value)
                return TaskStatus.Failure;

            return AICombatUtility.HasLineOfFire(this, Perception, Weapons, other) ? TaskStatus.Success : TaskStatus.Failure;
        }
    }

    [Serializable]
    [TaskCategory("AI/Combat")]
    [TaskDescription("Succeeds if the GC2 Dash is ready (not on cooldown, legs not busy).")]
    public class CanDash : ConditionalTask
    {
        public override TaskStatus OnUpdate() => Character != null && Character.Dash.CanDash() ? TaskStatus.Success : TaskStatus.Failure;
    }
}
