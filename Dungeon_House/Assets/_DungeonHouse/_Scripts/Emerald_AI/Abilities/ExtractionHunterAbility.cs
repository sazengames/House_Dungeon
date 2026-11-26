// DEMON INCURSION: Extraction Hunter.
// Sends Emerald AIs to the nearest extraction point to camp it: they rush there and then
// patrol around it (Dynamic wander centred on the exit), fighting whoever comes.
//  - Ability "Extraction Hunter": the AI sends itself (and optionally nearby allies).
//  - GC2 instruction "Send Emerald AI To Extraction": call it from the Raid Director when the
//    timer gets low, for one AI or every AI in the scene.
// Extraction points are found by Tag (default "Extraction") or by name containing a word.
// Create: Assets > Create > Emerald AI > Ability > Demon > Extraction Hunter
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EmeraldAI;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace EmeraldGC2
{
    [CreateAssetMenu(fileName = "Extraction Hunter Ability", menuName = "Emerald AI/Ability/Demon/Extraction Hunter")]
    public class ExtractionHunterAbility : EmeraldAbilityObject
    {
        public AbilityData.ChargeSettingsData ChargeSettings;
        public ExtractionHunterData HunterSettings = new ExtractionHunterData();

        public override void ChargeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ChargeSettings.SpawnChargeEffect(Owner, AttackTransform);
        }

        public override void InvokeAbility(GameObject Owner, Transform AttackTransform = null)
        {
            ExtractionHunterData data = HunterSettings;
            EmeraldSystem caster = Owner.GetComponent<EmeraldSystem>();
            if (caster == null) return;

            Transform exit = ExtractionHunter.Nearest(Owner.transform.position, data.Tag, data.NameContains);
            if (exit == null) return;

            ExtractionHunter.Send(caster, exit.position);
            DemonFx.Sound(data.CallSounds, Owner.transform.position);

            if (data.AlliesRadius <= 0f) return;
            foreach (Transform root in DemonHit.InRadius(Owner, Owner.transform.position, data.AlliesRadius, false))
            {
                if (!DemonHit.IsFriendly(Owner, root)) continue;
                EmeraldSystem ai = root.GetComponent<EmeraldSystem>();
                if (ai != null && ai != caster && !EmeraldBridge.IsDead(ai)) ExtractionHunter.Send(ai, exit.position);
            }
        }
    }

    [Serializable]
    public class ExtractionHunterData
    {
        [Tooltip("Tag on the extraction point objects")]
        public string Tag = "Extraction";
        [Tooltip("If none are tagged: objects whose name contains this")]
        public string NameContains = "Extract";
        [Tooltip("Also send allies within this many metres. 0 = only itself")]
        public float AlliesRadius = 0f;
        public List<AudioClip> CallSounds = new List<AudioClip>();
    }

    public static class ExtractionHunter
    {
        public static Transform Nearest(Vector3 from, string tag, string nameContains)
        {
            List<GameObject> found = new List<GameObject>();

            if (!string.IsNullOrEmpty(tag))
            {
                try { found.AddRange(GameObject.FindGameObjectsWithTag(tag)); }
                catch (UnityException) { /* the tag doesn't exist in this project */ }
            }

            if (found.Count == 0 && !string.IsNullOrEmpty(nameContains))
            {
                foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    if (t.name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0) found.Add(t.gameObject);
                }
            }

            Transform best = null;
            float bestDistance = float.MaxValue;
            foreach (GameObject go in found)
            {
                if (go == null || !go.activeInHierarchy) continue;
                float distance = (go.transform.position - from).sqrMagnitude;
                if (distance < bestDistance) { best = go.transform; bestDistance = distance; }
            }

            return best;
        }

        /// <summary>Rush to the point now, then wander around it.</summary>
        public static void Send(EmeraldSystem ai, Vector3 point)
        {
            if (ai == null || EmeraldBridge.IsDead(ai)) return;

            EmeraldAPI.Movement.SetDynamicWanderPosition(ai, point);
            if (ai.m_NavMeshAgent != null && ai.m_NavMeshAgent.isOnNavMesh && !ai.CombatComponent.CombatState)
            {
                ai.m_NavMeshAgent.SetDestination(point);
            }
        }
    }

    [Title("Send Emerald AI To Extraction")]
    [Description("Makes Emerald AIs rush to the nearest extraction point and guard it (e.g. when " +
                 "the raid timer is low). Each AI picks the extraction point closest to it")]
    [Category("Emerald AI/Send Emerald AI To Extraction")]
    [Parameter("Who", "One AI, or every living Emerald AI in the scene")]
    [Parameter("AI", "Used when Who is One AI")]
    [Parameter("Tag", "Tag on the extraction points")]
    [Parameter("Name Contains", "Fallback when nothing has the tag")]
    [Parameter("Chance", "Percent of AIs that go (100 = all of them)")]
    [Keywords("Extraction", "Exit", "Camp", "Guard", "Raid", "Timer", "Emerald")]
    [Image(typeof(IconTarget), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionEmeraldSendToExtraction : Instruction
    {
        public enum Whos { OneAI, AllEmeraldAIs }

        [SerializeField] private Whos m_Who = Whos.AllEmeraldAIs;
        [SerializeField] private PropertyGetGameObject m_AI = GetGameObjectSelf.Create();
        [SerializeField] private string m_Tag = "Extraction";
        [SerializeField] private string m_NameContains = "Extract";
        [SerializeField] private PropertyGetDecimal m_Chance = GetDecimalDecimal.Create(50);

        public override string Title => this.m_Who == Whos.OneAI
            ? $"Send {this.m_AI} to extraction"
            : $"Send {this.m_Chance}% of Emerald AIs to extraction";

        protected override Task Run(Args args)
        {
            float chance = (float) this.m_Chance.Get(args);

            if (this.m_Who == Whos.OneAI)
            {
                this.SendOne(EmeraldBridge.GetAI(this.m_AI.Get(args)), 100f);
                return DefaultResult;
            }

            foreach (EmeraldSystem ai in UnityEngine.Object.FindObjectsByType<EmeraldSystem>(FindObjectsSortMode.None))
            {
                this.SendOne(ai, chance);
            }

            return DefaultResult;
        }

        private void SendOne(EmeraldSystem ai, float chance)
        {
            if (ai == null || EmeraldBridge.IsDead(ai) || !DemonHit.Roll(chance)) return;
            Transform exit = ExtractionHunter.Nearest(ai.transform.position, this.m_Tag, this.m_NameContains);
            if (exit != null) ExtractionHunter.Send(ai, exit.position);
        }
    }
}
