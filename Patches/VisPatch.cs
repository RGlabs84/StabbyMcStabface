using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace StabbyMcStabface.Patches
{
    /// <summary>
    /// The game has one back joint per kind of weapon, so two stowed weapons would sit inside each other. The left one gets
    /// its own joints, mirrored a little to the other side. Looks only; runs for every player seen.
    /// </summary>
    internal static class BackJoints
    {
        private const float Offset = 0.2f;      // metres towards the left shoulder
        private const float Cross = 25f;        // degrees, so the two cross rather than run side by side

        internal sealed class Set
        {
            internal Transform Melee;
            internal Transform TwoHanded;
            internal Transform Atgeir;
            internal Transform Tool;   // knives and bombs sit on this one
            // the body's midplane as the tool joint's bone sees it, taken in the rest pose
            internal Vector3 MidPoint;
            internal Vector3 MidNormal;
        }

        internal static readonly ConditionalWeakTable<VisEquipment, Set> Left = new ConditionalWeakTable<VisEquipment, Set>();

        internal static Transform Mirror(Transform original, Transform body)
        {
            if (!original) return original;
            Transform joint = new GameObject(original.name + "_stabbyLeft").transform;
            joint.SetParent(original.parent, false);
            joint.localPosition = original.localPosition;
            joint.localRotation = original.localRotation;
            joint.localScale = original.localScale;
            joint.position -= body.right * Offset;
            joint.Rotate(body.forward, Cross, Space.World);
            return joint;
        }
    }

    /// <summary>
    /// Knives and bombs hang from a joint on one hip, and their models sit well off that joint's origin, so moving or
    /// turning the joint ends up inside the body. The left one is attached to a copy of the joint in the same place and
    /// the finished model is then carried across the body's midplane, going by where its mesh actually is.
    /// </summary>
    internal static class Hip
    {
        internal static void CarryAcross(GameObject item, Vector3 planePoint, Vector3 normal)
        {
            Vector3 centre = Centre(item);
            Vector3 target = centre - 2f * Vector3.Dot(centre - planePoint, normal) * normal;
            Transform t = item.transform;
            t.rotation = Quaternion.LookRotation(Vector3.Reflect(t.forward, normal), Vector3.Reflect(t.up, normal));
            t.position += target - Centre(item);
        }

        private static Vector3 Centre(GameObject item)
        {
            MeshRenderer[] meshes = item.GetComponentsInChildren<MeshRenderer>();
            if (meshes.Length == 0) return item.transform.position;
            Bounds bounds = meshes[0].bounds;
            foreach (MeshRenderer mesh in meshes) bounds.Encapsulate(mesh.bounds);
            return bounds.center;
        }
    }

    /// <summary>
    /// The game switches the swing trail on for the right-hand model only (its own dual weapons are one model in that hand),
    /// so an off-hand weapon cut no trail. Every client runs the swing's animation events, so every client sees it.
    /// </summary>
    [HarmonyPatch(typeof(VisEquipment), nameof(VisEquipment.SetWeaponTrails))]
    internal static class VisEquipment_SetWeaponTrails_Patch
    {
        private static void Postfix(VisEquipment __instance, bool enabled, GameObject ___m_leftItemInstance)
        {
            if (!__instance.m_isPlayer || __instance.m_useAllTrails || !___m_leftItemInstance) return;
            foreach (MeleeWeaponTrail trail in ___m_leftItemInstance.GetComponentsInChildren<MeleeWeaponTrail>()) trail.Emit = enabled;
        }
    }

    [HarmonyPatch(typeof(VisEquipment), "Awake")]
    internal static class VisEquipment_Awake_Patch
    {
        private static Transform SamePlace(Transform original)
        {
            if (!original) return original;
            Transform joint = new GameObject(original.name + "_stabbyLeft").transform;
            joint.SetParent(original.parent, false);
            joint.localPosition = original.localPosition;
            joint.localRotation = original.localRotation;
            joint.localScale = original.localScale;
            return joint;
        }

        private static void Postfix(VisEquipment __instance)
        {
            if (!__instance.m_isPlayer || BackJoints.Left.TryGetValue(__instance, out _)) return;
            Transform body = __instance.transform;
            var set = new BackJoints.Set
            {
                Melee = BackJoints.Mirror(__instance.m_backMelee, body),
                TwoHanded = BackJoints.Mirror(__instance.m_backTwohandedMelee, body),
                Atgeir = BackJoints.Mirror(__instance.m_backAtgeir, body),
                Tool = SamePlace(__instance.m_backTool),
            };
            if (set.Tool)
            {
                set.MidPoint = set.Tool.parent.InverseTransformPoint(body.position);
                set.MidNormal = set.Tool.parent.InverseTransformDirection(body.right);
            }
            BackJoints.Left.Add(__instance, set);
        }
    }

    [HarmonyPatch(typeof(VisEquipment), "AttachBackItem")]
    internal static class VisEquipment_AttachBackItem_Patch
    {
        private static void Prefix(VisEquipment __instance, int hash, bool rightHand, ref BackJoints.Set __state)
        {
            if (rightHand || !BackJoints.Left.TryGetValue(__instance, out BackJoints.Set left)) return;
            GameObject prefab = ObjectDB.instance.GetItemPrefab(hash);
            ItemDrop drop = prefab ? prefab.GetComponent<ItemDrop>() : null;
            if (!drop) return;
            var type = drop.m_itemData.m_shared.m_itemType;
            if (type != ItemDrop.ItemData.ItemType.OneHandedWeapon && type != ItemDrop.ItemData.ItemType.TwoHandedWeapon) return;

            __state = new BackJoints.Set
            {
                Melee = __instance.m_backMelee, TwoHanded = __instance.m_backTwohandedMelee,
                Atgeir = __instance.m_backAtgeir, Tool = __instance.m_backTool,
            };
            __instance.m_backMelee = left.Melee;
            __instance.m_backTwohandedMelee = left.TwoHanded;
            __instance.m_backAtgeir = left.Atgeir;
            __instance.m_backTool = left.Tool;
        }

        private static void Postfix(VisEquipment __instance, GameObject __result, BackJoints.Set __state)
        {
            if (__state == null || !__result || !BackJoints.Left.TryGetValue(__instance, out BackJoints.Set left)) return;
            if (!left.Tool || __result.transform.parent != left.Tool) return;
            Transform bone = left.Tool.parent;
            Hip.CarryAcross(__result, bone.TransformPoint(left.MidPoint), bone.TransformDirection(left.MidNormal).normalized);
        }

        private static void Finalizer(VisEquipment __instance, BackJoints.Set __state)
        {
            if (__state == null) return;
            __instance.m_backMelee = __state.Melee;
            __instance.m_backTwohandedMelee = __state.TwoHanded;
            __instance.m_backAtgeir = __state.Atgeir;
            __instance.m_backTool = __state.Tool;
        }
    }
}
