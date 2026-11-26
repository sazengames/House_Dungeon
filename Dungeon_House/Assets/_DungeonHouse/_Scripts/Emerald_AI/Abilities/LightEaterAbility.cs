// DEMON INCURSION: Light Eater (Emerald AI ability).
// Snuffs out the lights around it for a while (they fade back in afterwards, even if it dies)
// and puts "Darkness" on hostiles nearby: use that in GC2 to shrink fog-of-war vision.
// Create: Assets > Create > Emerald AI > Ability > Demon > Light Eater
using System;
using System.Collections;
using System.Collections.Generic;
using EmeraldAI;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Light Eater Ability", menuName = "Emerald AI/Ability/Demon/Light Eater")]
    public class LightEaterAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public LightEaterData DarkSettings = new LightEaterData();
        public DemonEffectData EffectSettings = new DemonEffectData { EffectName = "Darkness", Duration = 8f };

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            LightEaterData data = DarkSettings;
            Vector3 center = Owner.transform.position;

            List<Light> lights = new List<Light>();
            foreach (Light light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light == null || !light.enabled || light.type == LightType.Directional) continue;
                if (light.GetComponentInParent<LightEaterGuard>() != null) continue; // e.g. the player's flashlight, if you mark it
                if ((light.transform.position - center).magnitude > data.Radius) continue;
                lights.Add(light);
            }

            DemonFx.Spawn(data.CastEffect, center, Quaternion.identity, 2f);
            DemonFx.Sound(data.CastSounds, center);

            foreach (Transform root in DemonHit.InRadius(Owner, center, data.Radius, true))
            {
                EffectSettings.ApplyTo(root.gameObject, Owner);
            }

            if (lights.Count == 0) return;

            GameObject host = new GameObject("Light Eater");
            host.AddComponent<DemonCoroutineHost>().StartCoroutine(Darken(host, lights, data));
        }

        private static IEnumerator Darken(GameObject host, List<Light> lights, LightEaterData data)
        {
            float[] original = new float[lights.Count];
            for (int i = 0; i < lights.Count; i++) original[i] = lights[i] != null ? lights[i].intensity : 0f;

            yield return Fade(lights, original, 1f, data.DimTo, data.FadeTime);
            yield return new WaitForSeconds(data.Duration);
            yield return Fade(lights, original, data.DimTo, 1f, data.FadeTime);

            for (int i = 0; i < lights.Count; i++) if (lights[i] != null) lights[i].intensity = original[i];
            UnityEngine.Object.Destroy(host);
        }

        private static IEnumerator Fade(List<Light> lights, float[] original, float from, float to, float time)
        {
            float t = 0f;
            while (t < time)
            {
                float k = Mathf.Lerp(from, to, t / time);
                // a little flicker on the way down
                if (to < from) k *= 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 15f, 0f);

                for (int i = 0; i < lights.Count; i++) if (lights[i] != null) lights[i].intensity = original[i] * k;
                t += Time.deltaTime;
                yield return null;
            }

            for (int i = 0; i < lights.Count; i++) if (lights[i] != null) lights[i].intensity = original[i] * to;
        }
    }

    [Serializable]
    public class LightEaterData
    {
        [Tooltip("Lights within this many metres go dark")]
        public float Radius = 15f;
        [Tooltip("Seconds the lights stay dark")]
        public float Duration = 8f;
        [Tooltip("Light left (0 = off, 0.1 = 10%)")]
        [Range(0f, 1f)] public float DimTo = 0.05f;
        public float FadeTime = 0.6f;
        public GameObject CastEffect;
        public List<AudioClip> CastSounds = new List<AudioClip>();
    }

    /// <summary>Add to a light (or its parent, e.g. the player) so Light Eater leaves it alone.</summary>
    [AddComponentMenu("Game Creator/Emerald AI/Light Eater Guard")]
    public class LightEaterGuard : MonoBehaviour { }
}
