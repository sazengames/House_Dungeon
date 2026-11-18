// DEMON INCURSION AI: the "buttons" an AI can press through its AI Navigator.
namespace DemonIncursion.AI
{
    public enum IntentButton
    {
        /// <summary>Pull the trigger of the equipped GC2 Shooter weapon.</summary>
        Fire1,
        /// <summary>Runs the navigator's "On Fire 2" instructions (melee, throw...).</summary>
        Fire2,
        /// <summary>Reload the equipped GC2 Shooter weapon.</summary>
        Reload,
        /// <summary>GC2 jump.</summary>
        Jump,
        /// <summary>Move faster (Linear Speed x Sprint Multiplier) while held.</summary>
        Sprint,
        /// <summary>GC2 dash in the current move direction.</summary>
        Dash,
        /// <summary>Runs the navigator's "On Interact" instructions.</summary>
        Interact,
        /// <summary>Runs the navigator's "On Crouch" instructions.</summary>
        Crouch
    }

    /// <summary>How the trigger is used: hold it down, or tap it once per shot.</summary>
    public enum TriggerMode
    {
        SemiAuto,
        Automatic
    }
}
