using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace UnifiedEvents
{
    /// <summary>
    /// One Else If branch: its own conditions (And / Or) and instructions.
    /// </summary>
    [Serializable]
    public class UnifiedElseIf
    {
        [SerializeField] private string m_Label = string.Empty;
        [SerializeField] private CheckMode m_Mode = CheckMode.And;
        [SerializeField] private ConditionList m_Conditions = new ConditionList();
        [SerializeField] private InstructionList m_Instructions = new InstructionList();

        public string Label => this.m_Label;
        public CheckMode Mode => this.m_Mode;
        public ConditionList Conditions => this.m_Conditions;
        public InstructionList Instructions => this.m_Instructions;
    }

    /// <summary>
    /// What a Unified Event did the last time it fired. Read by the Live Debug panel.
    /// </summary>
    public class UnifiedEventDebug
    {
        public int FireCount;
        public float LastFireTime = -1f;
        public GameObject LastSelf;
        public GameObject LastTarget;
        public string IfResult = "—";
        public string Branch = "—";
        public string LastInstruction = "—";
        public string LastError;
        public bool IsRunning;
    }

    /// <summary>
    /// When, If, Else If, Then and Else on one component. It is a Game Creator Trigger, so every
    /// GC2 event works as its When, and every condition and instruction works inside it.
    /// </summary>
    [AddComponentMenu("Game Creator/Visual Scripting/Unified Event")]
    [Icon("Assets/Plugins/GameCreator/Packages/Core/Editor/Gizmos/GizmoTrigger.png")]
    public class UnifiedEvent : Trigger
    {
        // EXPOSED MEMBERS: -----------------------------------------------------------------------

        [SerializeField] private string m_EventName = "New Event";

        [SerializeField] private CheckMode m_IfMode = CheckMode.And;
        [SerializeField] private ConditionList m_If = new ConditionList();
        [SerializeField] private InstructionList m_Then = new InstructionList();

        [SerializeField] private List<UnifiedElseIf> m_ElseIf = new List<UnifiedElseIf>();
        [SerializeField] private InstructionList m_Else = new InstructionList();

        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] private readonly UnifiedEventDebug m_Debug = new UnifiedEventDebug();
        [NonSerialized] private bool m_DebugHooked;

        // PROPERTIES: ----------------------------------------------------------------------------

        public string EventName => string.IsNullOrWhiteSpace(this.m_EventName) ? "Unnamed Event" : this.m_EventName;

        /// <summary>The GC2 event this Unified Event listens to.</summary>
        public GameCreator.Runtime.VisualScripting.Event When => this.m_TriggerEvent;

        public UnifiedEventDebug DebugInfo => this.m_Debug;

        // INITIALIZERS: --------------------------------------------------------------------------

        protected new void Awake()
        {
            // The Trigger runs its own instruction list when its event fires. Replace that list
            // with a single runner before the event can fire (some events fire in OnAwake).
            this.m_Instructions = new InstructionList(new Instruction[]
            {
                new InstructionUnifiedRunner(this)
            });

            this.HookDebug();
            base.Awake();
        }

        // LOGIC: ---------------------------------------------------------------------------------

        internal async Task RunLogic(Args args, ICancellable cancellable)
        {
            UnifiedEventDebug debug = this.m_Debug;
            debug.FireCount += 1;
            debug.LastFireTime = UnityEngine.Time.time;
            debug.LastSelf = args.Self;
            debug.LastTarget = args.Target;
            debug.LastInstruction = "—";
            debug.LastError = null;
            debug.IsRunning = true;

            try
            {
                bool passed = this.m_If.Length == 0 || this.m_If.Check(args, this.m_IfMode);
                debug.IfResult = this.m_If.Length == 0 ? "Passed (no conditions)" : passed ? "Passed" : "Failed";

                if (passed)
                {
                    debug.Branch = "Then";
                    await RunList(this.m_Then, args, cancellable);
                    return;
                }

                for (int i = 0; i < this.m_ElseIf.Count; ++i)
                {
                    UnifiedElseIf branch = this.m_ElseIf[i];
                    if (branch == null) continue;

                    bool branchPassed = branch.Conditions.Length == 0 || branch.Conditions.Check(args, branch.Mode);
                    if (!branchPassed) continue;

                    debug.Branch = string.IsNullOrWhiteSpace(branch.Label)
                        ? $"Else If {i + 1}"
                        : $"Else If {i + 1}: {branch.Label}";

                    await RunList(branch.Instructions, args, cancellable);
                    return;
                }

                debug.Branch = this.m_Else.Length > 0 ? "Else" : "None (Else is empty)";
                await RunList(this.m_Else, args, cancellable);
            }
            catch (Exception exception)
            {
                debug.LastError = exception.Message;
                throw;
            }
            finally
            {
                debug.IsRunning = false;
            }
        }

        private static Task RunList(InstructionList list, Args args, ICancellable cancellable)
        {
            return list.Length > 0 ? list.Run(args, cancellable, 0) : Task.CompletedTask;
        }

        // DEBUG: ---------------------------------------------------------------------------------

        private void HookDebug()
        {
            if (this.m_DebugHooked) return;
            this.m_DebugHooked = true;

            Hook(this.m_Then, "Then");
            Hook(this.m_Else, "Else");

            for (int i = 0; i < this.m_ElseIf.Count; ++i)
            {
                if (this.m_ElseIf[i] == null) continue;
                Hook(this.m_ElseIf[i].Instructions, $"Else If {i + 1}");
            }
        }

        private void Hook(InstructionList list, string name)
        {
            list.EventRunInstruction += index =>
            {
                Instruction instruction = list.Get(index);
                string title = instruction != null ? instruction.Title : "?";
                this.m_Debug.LastInstruction = $"{name} › #{index + 1} {title}";
            };
        }
    }

    /// <summary>
    /// Runs a Unified Event's If / Else If / Then / Else. Created at runtime, never shown in menus.
    /// </summary>
    [HideInSelector]
    [Serializable]
    internal class InstructionUnifiedRunner : Instruction
    {
        [NonSerialized] private readonly UnifiedEvent m_Owner;

        public InstructionUnifiedRunner() { }

        public InstructionUnifiedRunner(UnifiedEvent owner)
        {
            this.m_Owner = owner;
        }

        public override string Title => "Unified Event";

        protected override Task Run(Args args)
        {
            return this.m_Owner != null ? this.m_Owner.RunLogic(args, this.Parent) : DefaultResult;
        }
    }
}
