using System;
using System.Threading.Tasks;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using GameCreator.Runtime.VisualScripting;
using UnityEngine;

namespace DemonIncursion.Raid
{
    [Title("Raid: Deploy")]
    [Description("Leaves the hub: remembers the player's inventory, pouch and stash, then loads the raid scene")]
    [Category("Raid/Deploy")]
    [Parameter("Raid Scene", "Scene to load (must be in the Build Profile's scene list)")]
    [Keywords("Raid", "Deploy", "Start", "Map", "Extraction")]
    [Image(typeof(IconCharacterRun), ColorTheme.Type.Green)]
    [Serializable]
    public class InstructionRaidDeploy : Instruction
    {
        [SerializeField] private PropertyGetString m_RaidScene = new PropertyGetString(string.Empty);

        public override string Title => $"Deploy to {this.m_RaidScene}";

        protected override Task Run(Args args)
        {
            RaidSession.Deploy(this.m_RaidScene.Get(args));
            return DefaultResult;
        }
    }

    [Title("Raid: Extract Now")]
    [Description("Ends the raid as a successful extraction (keeps everything) and returns to the hub")]
    [Category("Raid/Extract Now")]
    [Parameter("Exit Name", "Shown on the result screen")]
    [Keywords("Raid", "Extract", "Exit", "Escape", "Win")]
    [Image(typeof(IconCharacterRun), ColorTheme.Type.Green)]
    [Serializable]
    public class InstructionRaidExtract : Instruction
    {
        [SerializeField] private PropertyGetString m_ExitName = new PropertyGetString(string.Empty);

        public override string Title => $"Extract via {this.m_ExitName}";

        protected override Task Run(Args args)
        {
            if (RaidDirector.Active != null) RaidDirector.Active.Extract(this.m_ExitName.Get(args));
            return DefaultResult;
        }
    }

    [Title("Raid: Player Killed")]
    [Description("Ends the raid as a death: the inventory is lost, the secure pouch is kept")]
    [Category("Raid/Player Killed")]
    [Keywords("Raid", "Die", "Death", "Killed", "Lose")]
    [Image(typeof(IconSkull), ColorTheme.Type.Red)]
    [Serializable]
    public class InstructionRaidPlayerKilled : Instruction
    {
        public override string Title => "Raid: player killed";

        protected override Task Run(Args args)
        {
            if (RaidDirector.Active != null) RaidDirector.Active.PlayerKilled();
            return DefaultResult;
        }
    }

    [Title("Raid: Is In Raid")]
    [Description("True while a raid is running (between deploying and extracting or dying)")]
    [Category("Raid/Is In Raid")]
    [Keywords("Raid", "Hub", "Running")]
    [Image(typeof(IconCharacterRun), ColorTheme.Type.Yellow)]
    [Serializable]
    public class ConditionRaidIsInRaid : Condition
    {
        protected override string Summary => "is in a raid";
        protected override bool Run(Args args) => RaidSession.InRaid;
    }

    [Title("Raid: Time Left")]
    [Description("Seconds left before the raid ends (0 outside a raid or when the raid has no time limit)")]
    [Category("Raid/Time Left")]
    [Keywords("Raid", "Timer", "Clock", "Countdown")]
    [Image(typeof(IconBoltSolid), ColorTheme.Type.Yellow)]
    [Serializable]
    public class GetDecimalRaidTimeLeft : PropertyTypeGetDecimal
    {
        public override double Get(Args args) => RaidDirector.Active != null ? RaidDirector.Active.TimeLeft : 0;
        public override string String => "Raid Time Left";
    }
}
