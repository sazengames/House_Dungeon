// DEMON INCURSION: the R key for physical magazines (reload plan, phases 3-4).
// Tap = reload, second tap soon after = fast reload, hold = pack magazines.
// Its own file because Unity only lets you add a component whose file has the same name.
using System;
using GameCreator.Runtime.Characters;
using GameCreator.Runtime.Common;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DemonIncursion
{
    /// <summary>
    /// Reads the reload action: tap = reload, second tap soon after = fast reload, hold = pack
    /// magazines. Replaces the reload trigger on the player.
    /// </summary>
    [AddComponentMenu("Game Creator/Shooter/Magazine Reload Input")]
    [DisallowMultipleComponent]
    public class MagazineReloadInput : MonoBehaviour
    {
        [Tooltip("Player/Reload from InputSystem_Actions_ZZ")]
        [SerializeField] private InputActionReference m_Reload;

        [Tooltip("Held this long = pack magazines instead of reloading")]
        [SerializeField] private float m_HoldTime = 0.35f;

        [Tooltip("A second tap within this many seconds makes the reload fast")]
        [SerializeField] private PropertyGetDecimal m_DoubleTapWindow = GetDecimalDecimal.Create(0.3f);

        [Tooltip("Reload speed multiplier for a fast reload")]
        [SerializeField] private PropertyGetDecimal m_FastSpeed = GetDecimalDecimal.Create(1.6f);

        [SerializeField] private MagazinePackSettings m_Packing = new MagazinePackSettings();

        [Tooltip("Write \"[Magazines]\" lines to the Console for every tap, swap and pack (for testing)")]
        [SerializeField] private bool m_DebugLog = false;

        [NonSerialized] private Character m_Character;
        [NonSerialized] private float m_PressedAt = -1f;
        [NonSerialized] private bool m_HoldUsed;

        public MagazinePackSettings Packing => this.m_Packing;

        /// <summary>The reload key as the player sees it (e.g. "R").</summary>
        public string KeyLabel
        {
            get
            {
                string label = this.m_Reload != null && this.m_Reload.action != null
                    ? this.m_Reload.action.GetBindingDisplayString()
                    : null;
                return string.IsNullOrEmpty(label) ? "R" : label;
            }
        }

        private void Awake() => this.m_Character = this.GetComponentInParent<Character>();

        private void OnEnable()
        {
            MagazineInventory.Verbose = this.m_DebugLog;
            if (this.m_Reload != null && this.m_Reload.action != null) this.m_Reload.action.Enable();
        }

        private void Update()
        {
            if (this.m_Character == null || this.m_Reload == null || this.m_Reload.action == null) return;
            InputAction action = this.m_Reload.action;

            if (action.WasPressedThisFrame())
            {
                this.m_PressedAt = Time.time;
                this.m_HoldUsed = false;
            }

            bool usable = this.m_Character.Player.IsControllable && !this.m_Character.IsDead
                          && !MagazinePacking.IsPacking(this.m_Character);

            if (this.m_PressedAt >= 0f && !this.m_HoldUsed && action.IsPressed() &&
                Time.time - this.m_PressedAt >= this.m_HoldTime)
            {
                this.m_HoldUsed = true;
                if (usable) _ = MagazinePacking.Pack(this.m_Character, this.m_Packing, new Args(this.gameObject));
            }

            if (action.WasReleasedThisFrame())
            {
                bool tap = this.m_PressedAt >= 0f && !this.m_HoldUsed;
                this.m_PressedAt = -1f;

                if (tap && !usable)
                {
                    MagazineInventory.Log($"[Magazines] Tap ignored: controllable {this.m_Character.Player.IsControllable}, " +
                              $"dead {this.m_Character.IsDead}, packing {MagazinePacking.IsPacking(this.m_Character)}.");
                }

                if (tap && usable)
                {
                    Args args = new Args(this.gameObject);
                    MagazineReloadControl.Tap(this.m_Character,
                        (float) this.m_DoubleTapWindow.Get(args),
                        (float) this.m_FastSpeed.Get(args));
                }
            }
        }
    }
}
