// DEMON INCURSION: Portal Ambush (Emerald AI ability).
// Opens portals in a ring around the target (warning circles first) and demons step out of
// them, already attacking it.
// Create: Assets > Create > Emerald AI > Ability > Demon > Portal Ambush
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using EmeraldAI.Utility;
using UnityEngine;
using UnityEngine.AI;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Portal Ambush Ability", menuName = "Emerald AI/Ability/Demon/Portal Ambush")]
    public class PortalAmbushAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public PortalAmbushData PortalSettings = new PortalAmbushData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            PortalAmbushData data = PortalSettings;
            Transform target = GetTarget(Owner, AbilityData.TargetTypes.CurrentTarget);
            if (target == null || data.DemonPrefabs.Count == 0) return;

            GameObject host = new GameObject("Portal Ambush");
            host.AddComponent<DemonCoroutineHost>().StartCoroutine(this.Open(host, target));
            DemonFx.Sound(data.CastSounds, Owner.transform.position);
        }

        private IEnumerator Open(GameObject host, Transform target)
        {
            PortalAmbushData data = PortalSettings;
            List<Vector3> points = new List<Vector3>();
            int count = Mathf.Max(1, data.Portals);
            float start = UnityEngine.Random.value * Mathf.PI * 2f;

            for (int i = 0; i < count; i++)
            {
                float a = start + i * Mathf.PI * 2f / count;
                Vector3 point = target.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * data.Radius;
                if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;

                points.Add(hit.position);
                DemonGroundMarker.Show(hit.position, 1f, data.OpenTime, data.Marker);
                DemonFx.Spawn(data.PortalEffect, hit.position, Quaternion.identity, data.OpenTime + data.PortalLinger);
            }

            yield return new WaitForSeconds(data.OpenTime);

            foreach (Vector3 point in points)
            {
                GameObject prefab = data.DemonPrefabs[UnityEngine.Random.Range(0, data.DemonPrefabs.Count)];
                if (prefab == null) continue;

                Quaternion facing = target != null ? Quaternion.LookRotation(Flat(target.position - point)) : Quaternion.identity;
                GameObject spawned = EmeraldObjectPool.Spawn(prefab, point, facing);
                EmeraldSystem ai = spawned != null ? spawned.GetComponent<EmeraldSystem>() : null;
                if (ai != null && target != null) EmeraldAPI.Combat.OverrideCombatTarget(ai, target);

                DemonFx.Sound(data.ArriveSounds, point);
            }

            UnityEngine.Object.Destroy(host);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.001f ? v : Vector3.forward;
        }
    }

    [Serializable]
    public class PortalAmbushData
    {
        public int Portals = 3;
        [Tooltip("Portals open this far from the target")]
        public float Radius = 6f;
        [Tooltip("Seconds of warning before the demons come out")]
        public float OpenTime = 1.5f;
        public float PortalLinger = 1.5f;
        [Tooltip("Emerald AI prefabs that come out (one picked at random per portal)")]
        public List<GameObject> DemonPrefabs = new List<GameObject>();
        public DemonMarkerData Marker = new DemonMarkerData { Color = new Color(0.7f, 0.1f, 1f, 0.9f) };
        public GameObject PortalEffect;
        public List<AudioClip> CastSounds = new List<AudioClip>();
        public List<AudioClip> ArriveSounds = new List<AudioClip>();
    }
}
