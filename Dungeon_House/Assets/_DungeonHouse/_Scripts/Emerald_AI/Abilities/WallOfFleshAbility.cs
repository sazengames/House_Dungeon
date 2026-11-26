// DEMON INCURSION: Wall of Flesh (Emerald AI ability).
// Raises a temporary wall across the target's path (or in front of the caster) that blocks
// movement (NavMesh Obstacle, carving) and shots. It can be shot down if it has health.
// Create: Assets > Create > Emerald AI > Ability > Demon > Wall of Flesh
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Wall of Flesh Ability", menuName = "Emerald AI/Ability/Demon/Wall of Flesh")]
    public class WallOfFleshAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public WallData WallSettings = new WallData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            WallData data = WallSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);

            Vector3 from = Owner.transform.position;
            Vector3 forward = Owner.transform.forward;
            Vector3 center;

            if (target != null && data.Place == WallData.Places.InFrontOfTarget)
            {
                Vector3 toCaster = from - target.position;
                toCaster.y = 0f;
                forward = toCaster.sqrMagnitude > 0.01f ? -toCaster.normalized : forward;

                // across the target's path, on the far side from the caster (cuts off the retreat)
                center = target.position + forward * data.Distance;
            }
            else
            {
                center = from + forward * data.Distance;
            }

            center = DemonGroundMarker.GroundPoint(center);
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);

            GameObject wall = data.WallPrefab != null
                ? Instantiate(data.WallPrefab, center, rotation)
                : MakeDefaultWall(center, rotation, data);

            NavMeshObstacle obstacle = wall.GetComponent<NavMeshObstacle>();
            if (obstacle == null)
            {
                obstacle = wall.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.size = new Vector3(data.Width, data.Height, data.Thickness);
                obstacle.center = Vector3.up * data.Height * 0.5f;
            }

            obstacle.carving = true;

            if (data.Health > 0)
            {
                DemonDestructible destructible = wall.GetComponent<DemonDestructible>();
                if (destructible == null) destructible = wall.AddComponent<DemonDestructible>();
                destructible.Setup(data.Health);
                destructible.DestroyEffect = data.BreakEffect;
                destructible.DestroySounds = data.BreakSounds;
            }

            DemonFx.Spawn(data.RiseEffect, center, rotation, 2f);
            DemonFx.Sound(data.RiseSounds, center);

            wall.AddComponent<DemonCoroutineHost>().StartCoroutine(Life(wall, data));
        }

        private static IEnumerator Life(GameObject wall, WallData data)
        {
            Vector3 full = wall.transform.localScale;
            Vector3 position = wall.transform.position;

            float t = 0f;
            while (t < data.RiseTime && wall != null)
            {
                float k = t / data.RiseTime;
                wall.transform.position = position + Vector3.down * (1f - k) * data.Height;
                t += Time.deltaTime;
                yield return null;
            }

            if (wall == null) yield break;
            wall.transform.position = position;
            wall.transform.localScale = full;

            yield return new WaitForSeconds(data.Duration);
            if (wall == null) yield break;

            DemonFx.Spawn(data.BreakEffect, wall.transform.position, wall.transform.rotation, 2f);
            UnityEngine.Object.Destroy(wall);
        }

        private static GameObject MakeDefaultWall(Vector3 center, Quaternion rotation, WallData data)
        {
            GameObject wall = new GameObject("Wall of Flesh");
            wall.transform.SetPositionAndRotation(center, rotation);

            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = "Flesh";
            block.transform.SetParent(wall.transform, false);
            block.transform.localPosition = Vector3.up * data.Height * 0.5f;
            block.transform.localScale = new Vector3(data.Width, data.Height, data.Thickness);

            Renderer renderer = block.GetComponent<Renderer>();
            if (renderer != null && renderer.material != null) renderer.material.color = new Color(0.45f, 0.08f, 0.1f);
            return wall;
        }
    }

    [Serializable]
    public class WallData
    {
        public enum Places { InFrontOfTarget, InFrontOfCaster }

        [Tooltip("In Front Of Target: behind the target, cutting off its retreat. In Front Of Caster: cover for the AI")]
        public Places Place = Places.InFrontOfTarget;
        public float Distance = 3f;
        [Tooltip("Size used for the default wall and the NavMesh Obstacle")]
        public float Width = 6f;
        public float Height = 2.5f;
        public float Thickness = 0.8f;
        [Tooltip("Seconds the wall stands")]
        public float Duration = 8f;
        [Tooltip("Seconds it takes to rise from the ground")]
        public float RiseTime = 0.5f;
        [Tooltip("Health so it can be shot down. 0 = indestructible")]
        public int Health = 80;
        [Tooltip("Wall model. Empty = a plain red block")]
        public GameObject WallPrefab;
        public GameObject RiseEffect;
        public GameObject BreakEffect;
        public List<AudioClip> RiseSounds = new List<AudioClip>();
        public List<AudioClip> BreakSounds = new List<AudioClip>();
    }
}
