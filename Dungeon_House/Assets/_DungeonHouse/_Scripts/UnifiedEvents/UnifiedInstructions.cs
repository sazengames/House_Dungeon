using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.Variables;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace UnifiedEvents
{
    // IF ELSE: -----------------------------------------------------------------------------------

    [Title("If Else")]
    [Description("Checks conditions and runs Then if they pass, otherwise Else. Put another " +
                 "If Else inside either list to nest decisions as deep as you need")]
    [Category("Logic/If Else")]
    [Parameter("Mode", "And: every condition must pass. Or: any one is enough")]
    [Parameter("Conditions", "Leave empty to always run Then")]
    [Parameter("Then", "Runs when the conditions pass")]
    [Parameter("Else", "Runs when they don't")]
    [Keywords("If", "Else", "Branch", "Condition", "Check", "Decision", "Switch")]
    [Image(typeof(IconConditions), ColorTheme.Type.Green)]
    [Serializable]
    public class InstructionUnifiedIfElse : Instruction
    {
        [SerializeField] private CheckMode m_Mode = CheckMode.And;
        [SerializeField] private ConditionList m_Conditions = new ConditionList();
        [SerializeField] private InstructionList m_Then = new InstructionList();
        [SerializeField] private InstructionList m_Else = new InstructionList();

        public override string Title => this.m_Conditions.Length == 0
            ? "If (always) then…"
            : $"If {this.m_Conditions.ToString(this.m_Mode == CheckMode.And ? " and " : " or ")}";

        protected override async Task Run(Args args)
        {
            bool passed = this.m_Conditions.Length == 0 || this.m_Conditions.Check(args, this.m_Mode);
            InstructionList list = passed ? this.m_Then : this.m_Else;
            if (list.Length > 0) await list.Run(args, this.Parent, 0);
        }
    }

    // FOR EACH: ----------------------------------------------------------------------------------

    [Title("For Each")]
    [Description("Runs the instructions once for every item in a List Variable, in order. " +
                 "Each item can become the Target and be stored in a variable while its pass runs")]
    [Category("Logic/For Each")]
    [Parameter("List", "The Local or Global List Variable to go through")]
    [Parameter("Item As Target", "Make each item the Target of its pass (when it is a game object)")]
    [Parameter("Store Item", "Optional. Variable that receives the current item")]
    [Parameter("Store Index", "Optional. Variable that receives the current index (0, 1, 2…)")]
    [Parameter("Instructions", "Run once per item")]
    [Keywords("Loop", "For", "Each", "Foreach", "Iterate", "List", "Every", "All")]
    [Image(typeof(IconLoop), ColorTheme.Type.Blue)]
    [Serializable]
    public class InstructionUnifiedForEach : Instruction
    {
        [SerializeField] private CollectorListVariable m_List = new CollectorListVariable();
        [SerializeField] private bool m_ItemAsTarget = true;
        [SerializeField] private PropertySetGameObject m_StoreItem = new PropertySetGameObject();
        [SerializeField] private PropertySetNumber m_StoreIndex = new PropertySetNumber();
        [SerializeField] private InstructionList m_Instructions = new InstructionList();

        public override string Title => $"For each in {this.m_List}";

        protected override async Task Run(Args args)
        {
            List<object> items = this.m_List.Get(args);
            if (items == null || this.m_Instructions.Length == 0) return;

            for (int i = 0; i < items.Count; ++i)
            {
                if (this.IsCanceled) return;

                GameObject item = items[i] switch
                {
                    GameObject gameObject => gameObject,
                    Component component => component != null ? component.gameObject : null,
                    _ => null
                };

                Args pass = this.m_ItemAsTarget && item != null ? new Args(args.Self, item) : args;

                this.m_StoreItem.Set(item, args);
                this.m_StoreIndex.Set(i, args);

                await this.m_Instructions.Run(pass, this.Parent, 0);
            }
        }
    }

    // WHILE: -------------------------------------------------------------------------------------

    [Title("While")]
    [Description("Repeats the instructions while the conditions pass, at most one pass per frame " +
                 "and never more than Max Iterations, so it can't freeze the game")]
    [Category("Logic/While")]
    [Parameter("Mode", "And: every condition must pass. Or: any one is enough")]
    [Parameter("Conditions", "Checked before every pass. Empty = keep going until Max Iterations")]
    [Parameter("Instructions", "Run on every pass")]
    [Parameter("Max Iterations", "Safety limit. The loop stops (with a warning) when it is reached")]
    [Keywords("Loop", "While", "Repeat", "Until", "Again", "Wait")]
    [Image(typeof(IconLoop), ColorTheme.Type.Yellow)]
    [Serializable]
    public class InstructionUnifiedWhile : Instruction
    {
        [SerializeField] private CheckMode m_Mode = CheckMode.And;
        [SerializeField] private ConditionList m_Conditions = new ConditionList();
        [SerializeField] private InstructionList m_Instructions = new InstructionList();
        [SerializeField] private int m_MaxIterations = 1000;

        public override string Title => this.m_Conditions.Length == 0
            ? $"Repeat {this.m_MaxIterations} times"
            : $"While {this.m_Conditions.ToString(this.m_Mode == CheckMode.And ? " and " : " or ")}";

        protected override async Task Run(Args args)
        {
            int limit = Mathf.Max(1, this.m_MaxIterations);

            for (int i = 0; i < limit; ++i)
            {
                if (this.IsCanceled) return;
                if (this.m_Conditions.Length > 0 && !this.m_Conditions.Check(args, this.m_Mode)) return;

                int frame = UnityEngine.Time.frameCount;
                if (this.m_Instructions.Length > 0) await this.m_Instructions.Run(args, this.Parent, 0);

                // At most one pass per frame: wait if this pass finished in the same frame.
                if (UnityEngine.Time.frameCount == frame) await this.NextFrame();
            }

            if (this.m_Conditions.Length > 0)
            {
                Debug.LogWarning($"[While] Stopped after {limit} passes (Max Iterations). " +
                                 "Raise it if the loop needs to run longer.");
            }
        }
    }
}
