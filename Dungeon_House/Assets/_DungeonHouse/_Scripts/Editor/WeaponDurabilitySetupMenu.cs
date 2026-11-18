using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using GameCreator.Runtime.Common;

namespace DemonIncursion.EditorTools
{
    /// <summary>
    /// Tools > Demon Incursion > Weapons
    ///  - Set Up Durability Effects: on every Shooter weapon, only Jam Chance and Spread Bias follow
    ///    condition. Jam Chance is wrapped in "Scaled by Weapon Condition"; Spread Bias becomes
    ///    "Blend by Weapon Condition" (0 = every shot dead centre when mint, 1 = full spread when
    ///    broken). Max Spread X / Y and Recoil X / Y are plain values (if they were scaled before,
    ///    that is undone). The gun's own values are kept.
    ///    Jam: Base = the WORST jam chance (broken gun). No jams from 100% to 90% condition, then
    ///    it rises in a straight line to Base at 0%. Jam curves still on the old default are updated.
    ///    Jam Chance also gets Apply Jam Relief (lower for a while after the Clear Jam instruction).
    ///    Running it again changes nothing. Tweak the curves on each weapon afterwards.
    ///  - Remove Durability Effects: puts the original values back.
    /// Lists weapons whose On Shoot doesn't wear durability, and gun items with no durability.
    /// </summary>
    public static class WeaponDurabilitySetupMenu
    {
        private const string MENU = "Tools/Demon Incursion/Weapons/";

        private static readonly string[] SPREAD = { "m_Accuracy.m_MaxSpreadX", "m_Accuracy.m_MaxSpreadY" };
        private const string JAM = "m_Jam.m_Chance";
        private static readonly string[] RECOIL = { "m_Recoil.m_RecoilX", "m_Recoil.m_RecoilY" };
        private const string BIAS = "m_Accuracy.m_SpreadBias";

        // Spread Bias at full and at zero durability (GC2: 0 = all shots dead centre, 1 = full spread).
        private const float BIAS_MINT = 0f;
        private const float BIAS_BROKEN = 1f;

        // Jams start below this condition (0.9 = 90% durability).
        private const float JAM_START = 0.9f;

        // 100% to 90% condition = never jams. Below 90% it climbs in a straight line to Base (x1) at 0%.
        private static AnimationCurve JamCurve()
        {
            float slope = -1f / JAM_START;
            AnimationCurve curve = new AnimationCurve(
                new Keyframe(0f, 1f, slope, slope), new Keyframe(JAM_START, 0f, slope, 0f), new Keyframe(1f, 0f, 0f, 0f));
            for (int i = 0; i < curve.length; ++i)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }

            return curve;
        }

        // Jam curves this menu wrote before (x1/x1.5/x4, then "0 until 50%"); custom curves don't match.
        private static bool IsOldJamCurve(AnimationCurve curve)
        {
            if (curve == null || curve.length != 3) return false;
            if (Mathf.Approximately(curve[1].time, JAM_START) && Mathf.Approximately(curve[1].value, 0f)) return false;

            bool first = Mathf.Approximately(curve[0].time, 0f) && Mathf.Approximately(curve[0].value, 4f) &&
                         Mathf.Approximately(curve[1].time, 0.5f) && Mathf.Approximately(curve[1].value, 1.5f) &&
                         Mathf.Approximately(curve[2].time, 1f) && Mathf.Approximately(curve[2].value, 1f);
            bool half = Mathf.Approximately(curve[0].time, 0f) && Mathf.Approximately(curve[0].value, 1f) &&
                        Mathf.Approximately(curve[1].time, 0.5f) && Mathf.Approximately(curve[1].value, 0f) &&
                        Mathf.Approximately(curve[2].time, 1f) && Mathf.Approximately(curve[2].value, 0f);
            return first || half;
        }

        [MenuItem(MENU + "Set Up Durability Effects (all Shooter weapons)", false, 10)]
        private static void SetUp()
        {
            List<string> report = new List<string>();

            foreach (ScriptableObject weapon in Weapons())
            {
                SerializedObject so = new SerializedObject(weapon);
                List<string> changed = new List<string>();

                if (Wrap(so, JAM, JamCurve())) changed.Add("Jam Chance");
                else if (UpdateOldJamCurve(so)) changed.Add("Jam Chance curve (now 0 until 90%, Base when broken)");
                if (EnableJamRelief(so)) changed.Add("Clear Jam relief on");
                foreach (string path in SPREAD)
                {
                    // only Spread Bias follows condition now: Max Spread goes back to its own value
                    if (Unwrap(so, path)) changed.Add((path.EndsWith("X") ? "Max Spread X" : "Max Spread Y") + " back to a plain value");
                }
                if (WrapBias(so)) changed.Add("Spread Bias (0 mint to 1 broken)");
                foreach (string path in RECOIL)
                {
                    // recoil doesn't follow condition (user decision): undo it if it was scaled before
                    if (Unwrap(so, path)) changed.Add((path.EndsWith("X") ? "Recoil X" : "Recoil Y") + " back to a plain value");
                }

                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(weapon);

                string wear = WearsDurability(weapon) ? "" : "   (On Shoot doesn't wear durability: add Change Durability > Wear)";
                report.Add($"{weapon.name}: {(changed.Count == 0 ? "already set up" : string.Join(", ", changed))}{wear}");
            }

            AssetDatabase.SaveAssets();
            Debug.Log(report.Count == 0
                ? "[Durability] No Shooter weapons found"
                : "[Durability] Weapons:\n" + string.Join("\n", report));
        }

        [MenuItem(MENU + "Remove Durability Effects (all Shooter weapons)", false, 11)]
        private static void Remove()
        {
            List<string> report = new List<string>();

            foreach (ScriptableObject weapon in Weapons())
            {
                SerializedObject so = new SerializedObject(weapon);
                int count = 0;

                if (Unwrap(so, JAM)) count += 1;
                foreach (string path in SPREAD)
                {
                    if (Unwrap(so, path)) count += 1;
                }
                if (UnwrapBias(so)) count += 1;
                foreach (string path in RECOIL)
                {
                    if (Unwrap(so, path)) count += 1;
                }

                if (count == 0) continue;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(weapon);
                report.Add(weapon.name);
            }

            AssetDatabase.SaveAssets();
            Debug.Log(report.Count == 0
                ? "[Durability] Nothing to remove"
                : "[Durability] Original values back on:\n" + string.Join("\n", report));
        }

        // HELPERS: -------------------------------------------------------------------------------

        // Shooter weapons: anything with a Jam Chance and Max Spread (found by field, so this
        // menu doesn't depend on the Shooter module's class name).
        private static List<ScriptableObject> Weapons()
        {
            List<ScriptableObject> weapons = new List<ScriptableObject>();
            HashSet<string> seen = new HashSet<string>();

            foreach (string filter in new[] { "t:ShooterWeapon", "t:ScriptableObject" })
            {
                string[] folders = filter == "t:ShooterWeapon" ? null : new[] { "Assets/_DungeonHouse" };
                string[] guids = folders == null ? AssetDatabase.FindAssets(filter) : AssetDatabase.FindAssets(filter, folders);

                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".asset") || path.Contains("/Backups/") || !seen.Add(path)) continue;

                    ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                    if (asset == null) continue;

                    SerializedObject so = new SerializedObject(asset);
                    if (so.FindProperty(JAM) == null || so.FindProperty(SPREAD[0]) == null) continue;
                    weapons.Add(asset);
                }

                if (weapons.Count > 0) break;
            }

            return weapons;
        }

        // path is a PropertyGetDecimal; its m_Property holds the actual getter.
        private static bool Wrap(SerializedObject so, string path, AnimationCurve curve)
        {
            SerializedProperty property = so.FindProperty(path + ".m_Property");
            if (property == null || property.propertyType != SerializedPropertyType.ManagedReference) return false;

            object current = property.managedReferenceValue;
            if (current is GetDecimalScaledByCondition) return false;

            property.managedReferenceValue = new GetDecimalScaledByCondition(current as PropertyTypeGetDecimal, curve);
            return true;
        }

        // Spread Bias: Blend by Weapon Condition, the gun's own bias kept for shooters with no durability.
        private static bool WrapBias(SerializedObject so)
        {
            SerializedProperty property = so.FindProperty(BIAS + ".m_Property");
            if (property == null || property.propertyType != SerializedPropertyType.ManagedReference) return false;

            object current = property.managedReferenceValue;
            if (current is GetDecimalBlendByCondition) return false;

            property.managedReferenceValue = new GetDecimalBlendByCondition(current as PropertyTypeGetDecimal, BIAS_MINT, BIAS_BROKEN);
            return true;
        }

        private static bool UnwrapBias(SerializedObject so)
        {
            SerializedProperty property = so.FindProperty(BIAS + ".m_Property");
            if (property == null || property.propertyType != SerializedPropertyType.ManagedReference) return false;
            if (!(property.managedReferenceValue is GetDecimalBlendByCondition)) return false;

            SerializedProperty inner = property.FindPropertyRelative("m_IfNoItem.m_Property");
            object original = inner != null ? inner.managedReferenceValue : null;
            property.managedReferenceValue = original ?? new GetDecimalConstantOne();
            return true;
        }

        // Already wrapped with the old default jam curve: switch it to the new one (custom curves are left alone).
        private static bool UpdateOldJamCurve(SerializedObject so)
        {
            SerializedProperty curve = so.FindProperty(JAM + ".m_Property.m_Multiplier");
            if (curve == null || curve.propertyType != SerializedPropertyType.AnimationCurve) return false;
            if (!IsOldJamCurve(curve.animationCurveValue)) return false;

            curve.animationCurveValue = JamCurve();
            return true;
        }

        // Jam Chance also uses the "just cleared" bonus from the Clear Jam instruction.
        private static bool EnableJamRelief(SerializedObject so)
        {
            SerializedProperty flag = so.FindProperty(JAM + ".m_Property.m_ApplyJamRelief");
            if (flag == null || flag.propertyType != SerializedPropertyType.Boolean || flag.boolValue) return false;

            flag.boolValue = true;
            return true;
        }

        private static bool Unwrap(SerializedObject so, string path)
        {
            SerializedProperty property = so.FindProperty(path + ".m_Property");
            if (property == null || property.propertyType != SerializedPropertyType.ManagedReference) return false;
            if (!(property.managedReferenceValue is GetDecimalScaledByCondition)) return false;

            SerializedProperty inner = property.FindPropertyRelative("m_Base.m_Property");
            object original = inner != null ? inner.managedReferenceValue : null;
            if (original == null) return false;

            property.managedReferenceValue = original;
            return true;
        }

        // Rough check: does any On Shoot instruction mention durability?
        private static bool WearsDurability(ScriptableObject weapon)
        {
            SerializedObject so = new SerializedObject(weapon);
            SerializedProperty list = so.FindProperty("m_OnShoot.m_Instructions.m_Instructions");
            if (list == null || !list.isArray) return false;

            for (int i = 0; i < list.arraySize; ++i)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                object instruction = element.managedReferenceValue;
                if (instruction is InstructionInventoryChangeDurability) return true;

                SerializedProperty end = element.GetEndProperty();
                SerializedProperty it = element.Copy();
                while (it.NextVisible(true) && !SerializedProperty.EqualContents(it, end))
                {
                    if (it.propertyType == SerializedPropertyType.String && it.stringValue == "durability") return true;
                }
            }

            return false;
        }
    }
}
