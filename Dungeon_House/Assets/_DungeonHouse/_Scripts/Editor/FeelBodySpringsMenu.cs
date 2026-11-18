// DEMON INCURSION: adds a Feel MMSpringScale to every humanoid body part (bone) of a character
// prefab, by default "Example Combat AI (Sword)".
// Menu: Tools/Demon Incursion/Feel/Add Spring Scale To Sword AI Body Parts
//       Tools/Demon Incursion/Feel/Add Spring Scale To Selected Prefab Body Parts
//       Tools/Demon Incursion/Feel/Remove Spring Scale From Sword AI Body Parts
// Each spring sits on its bone and drives that bone's own localScale (Target left empty).
// They listen on their own channel (SPRING_CHANNEL) so global Spring Vector3 feedbacks on
// channel 0 don't bump every bone by accident.
using System.Collections.Generic;
using System.Linq;
using MoreMountains.Feedbacks;
using UnityEditor;
using UnityEngine;

namespace DemonIncursion.EditorTools
{
    public static class FeelBodySpringsMenu
    {
        private const string SWORD_AI = "Example Combat AI (Sword)";
        private const int SPRING_CHANNEL = 40;

        [MenuItem("Tools/Demon Incursion/Feel/Add Spring Scale To Sword AI Body Parts")]
        private static void AddToSwordAI()
        {
            string path = FindPrefab(SWORD_AI);
            if (path == null) return;
            Process(path, true);
        }

        [MenuItem("Tools/Demon Incursion/Feel/Remove Spring Scale From Sword AI Body Parts")]
        private static void RemoveFromSwordAI()
        {
            string path = FindPrefab(SWORD_AI);
            if (path == null) return;
            Process(path, false);
        }

        [MenuItem("Tools/Demon Incursion/Feel/Add Spring Scale To Selected Prefab Body Parts")]
        private static void AddToSelected()
        {
            GameObject selected = Selection.activeObject as GameObject;
            string path = selected != null ? AssetDatabase.GetAssetPath(selected) : null;
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab"))
            {
                Debug.LogWarning("[Body Springs] Select a prefab asset in the Project window first.");
                return;
            }

            Process(path, true);
        }

        private static string FindPrefab(string name)
        {
            foreach (string guid in AssetDatabase.FindAssets($"\"{name}\" t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == name) return path;
            }

            Debug.LogWarning($"[Body Springs] Couldn't find the prefab '{name}'.");
            return null;
        }

        private static void Process(string path, bool add)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                List<Transform> bones = BodyParts(root);
                if (bones.Count == 0)
                {
                    Debug.LogWarning($"[Body Springs] '{root.name}' has no humanoid Animator or skinned mesh bones.");
                    return;
                }

                int changed = 0;
                foreach (Transform bone in bones)
                {
                    MMSpringScale existing = bone.GetComponent<MMSpringScale>();
                    if (add)
                    {
                        if (existing != null) continue;
                        MMSpringScale spring = bone.gameObject.AddComponent<MMSpringScale>();
                        SerializedObject so = new SerializedObject(spring);
                        SerializedProperty channel = so.FindProperty("Channel");
                        if (channel != null) channel.intValue = SPRING_CHANNEL;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        changed++;
                    }
                    else if (existing != null)
                    {
                        Object.DestroyImmediate(existing, true);
                        changed++;
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
                string verb = add ? "Added MMSpringScale to" : "Removed MMSpringScale from";
                Debug.Log($"[Body Springs] {verb} {changed} of {bones.Count} body parts on '{path}'" +
                          (add ? $" (channel {SPRING_CHANNEL}). Parts: {string.Join(", ", bones.Select(b => b.name))}" : "."));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Humanoid bones when the Animator has a humanoid avatar, otherwise every skinned mesh bone.
        private static List<Transform> BodyParts(GameObject root)
        {
            HashSet<Transform> bones = new HashSet<Transform>();

            foreach (Animator animator in root.GetComponentsInChildren<Animator>(true))
            {
                if (animator.avatar == null || !animator.avatar.isHuman) continue;
                for (HumanBodyBones b = 0; b < HumanBodyBones.LastBone; b++)
                {
                    Transform t = animator.GetBoneTransform(b);
                    if (t != null) bones.Add(t);
                }
            }

            if (bones.Count == 0)
                foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (Transform t in smr.bones)
                    if (t != null) bones.Add(t);

            return bones.ToList();
        }
    }
}
