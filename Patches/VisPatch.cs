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

    /// <summary>
    /// A spear and an atgeir sit in the hand the opposite way round. A spear in two hands borrows the atgeir's pose and
    /// swings, and an atgeir in one hand borrows the bronze spear's stab, so either one led with its butt. While a spear is
    /// drawn in the atgeir pose, or an atgeir in a one-hand pose (alone, with a bomb, beside a shield or torch), its model
    /// is turned end for end about its grip. The pose is read from the synced animator value on the player's ZDO, so every
    /// client that sees the player turns it the same way.
    /// </summary>
    [HarmonyPatch(typeof(VisEquipment), nameof(VisEquipment.CustomUpdate))]
    internal static class VisEquipment_PolearmEndForEnd_Patch
    {
        // ZSyncAnimation keeps each animator int on the ZDO under this offset plus the parameter's hash (vanilla's constant)
        private const int AnimIntKey = 438569;
        private static readonly int StateKey = AnimIntKey + ZSyncAnimation.GetHash("statei");

        private sealed class Turned
        {
            internal GameObject Instance;
            internal Quaternion Rest;          // where the game put the model in the hand
            internal Vector3 RestPosition;
            internal Quaternion EndForEnd;     // turned end for end (a spear: also laid on the atgeir's line)
            internal Vector3 EndForEndPosition;
            internal bool IsTurned;
        }

        private static readonly ConditionalWeakTable<VisEquipment, Turned> State = new ConditionalWeakTable<VisEquipment, Turned>();

        private static void Postfix(VisEquipment __instance, GameObject ___m_rightItemInstance, int ___m_currentRightItemHash, ZNetView ___m_nview)
        {
            if (!__instance.m_isPlayer || !___m_rightItemInstance) return;
            State.TryGetValue(__instance, out Turned turned);
            if (turned != null && turned.Instance != ___m_rightItemInstance) turned = null;   // a new model starts unturned

            bool want = ___m_nview && ___m_nview.IsValid() && Borrowed(FamilyOf(___m_currentRightItemHash), ___m_nview.GetZDO().GetInt(StateKey));
            if (turned == null)
            {
                if (!want) return;
                turned = Measure(___m_rightItemInstance, FamilyOf(___m_currentRightItemHash));
                State.Remove(__instance);
                State.Add(__instance, turned);
            }
            if (want == turned.IsTurned) return;
            Transform model = ___m_rightItemInstance.transform;
            model.localRotation = want ? turned.EndForEnd : turned.Rest;
            model.localPosition = want ? turned.EndForEndPosition : turned.RestPosition;
            turned.IsTurned = want;
        }

        // whether this weapon is in a pose made for the other one
        private static bool Borrowed(Family family, int pose)
        {
            switch ((ItemDrop.ItemData.AnimationState)pose)
            {
                case ItemDrop.ItemData.AnimationState.Atgeir:
                    return family == Family.Spear;
                case ItemDrop.ItemData.AnimationState.OneHanded:
                case ItemDrop.ItemData.AnimationState.Shield:
                case ItemDrop.ItemData.AnimationState.Torch:
                case ItemDrop.ItemData.AnimationState.LeftTorch:
                    return family == Family.Atgeir;
                default:
                    return false;
            }
        }

        private static Family FamilyOf(int hash)
        {
            if (hash == 0 || ObjectDB.instance == null) return Family.None;
            GameObject prefab = ObjectDB.instance.GetItemPrefab(hash);
            ItemDrop drop = prefab ? prefab.GetComponent<ItemDrop>() : null;
            return drop ? Grip.FamilyOf(drop.m_itemData.m_shared, prefab.name) : Family.None;
        }

        /// <summary>The box around a model's meshes, in the space of <paramref name="space"/>.</summary>
        private static bool LocalBounds(GameObject model, Transform space, out Bounds bounds)
        {
            bool any = false;
            bounds = default;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh) continue;
                Bounds b = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = space.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            return any;
        }

        private static Vector3 Longest(Vector3 size) =>
            size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;

        private static Vector3 Thinnest(Vector3 size) =>
            size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;

        private static bool s_donorMeasured;
        private static bool s_hasDonor;
        private static Vector3 s_donorCentre, s_donorAxis;
        private static float s_donorLength;

        /// <summary>
        /// The shaft of the atgeir a two-handed spear borrows its moves from, in the hand joint's space, placed as the game
        /// places it (AttachItem: the "attach" child at the joint, moved and turned by "equipoffset"). Its two-hand moves
        /// close the off hand on that line.
        /// </summary>
        private static bool DonorShaft(out Vector3 centre, out Vector3 axis, out float length)
        {
            if (!s_donorMeasured && ObjectDB.instance != null)
            {
                s_donorMeasured = true;
                GameObject prefab = ObjectDB.instance.GetItemPrefab(Donors.TwoHandedPrimary(Family.Spear) ?? "");
                Transform attach = prefab ? prefab.transform.Find("attach") : null;
                if (attach && Shaft.Of(attach.gameObject, attach, out Vector3 c, out Vector3 a, out float l, out string how))
                {
                    Transform offset = prefab.transform.Find("equipoffset");
                    Vector3 position = offset ? offset.position : Vector3.zero;
                    Quaternion rotation = offset ? offset.rotation : Quaternion.identity;
                    s_donorCentre = position + rotation * c;
                    s_donorAxis = (rotation * a).normalized;
                    s_donorLength = l;
                    s_hasDonor = l > 0.01f;
                    Plugin.Log.LogInfo($"[looks] the atgeir's shaft for two-handed spears: {l:0.00} m, measured {how}");
                }
                if (!s_hasDonor) Plugin.Log.LogWarning("[looks] the atgeir's shaft could not be measured: a two-handed spear is only turned");
            }
            centre = s_donorCentre;
            axis = s_donorAxis;
            length = s_donorLength;
            return s_hasDonor;
        }

        /// <summary>
        /// Half a turn about the model's thinnest side reverses the shaft (its longest side) and leaves a flat blade in its
        /// own plane; the model's origin is the grip, so the hand stays where it holds. That is all an atgeir in one hand
        /// needs. A spear in two hands is then also laid along the atgeir's shaft line, so the off hand closes on it, and
        /// slid so the hand holds it as far along its length as it holds the atgeir: the head reaches out as the atgeir's does.
        /// </summary>
        private static Turned Measure(GameObject instance, Family family)
        {
            Transform root = instance.transform;
            var t = new Turned
            {
                Instance = instance,
                Rest = root.localRotation, RestPosition = root.localPosition,
                EndForEnd = root.localRotation, EndForEndPosition = root.localPosition,
            };
            if (!LocalBounds(instance, root, out Bounds local)) return t;
            if (family != Family.Spear)
            {
                t.EndForEnd = t.Rest * Quaternion.AngleAxis(180f, Thinnest(local.size));
                return t;
            }
            if (!Shaft.Of(instance, root, out Vector3 shaftCentre, out Vector3 shaftAxis, out float length, out _)
                || !DonorShaft(out Vector3 donorCentre, out Vector3 donorAxis, out float donorLength))
            {
                t.EndForEnd = t.Rest * Quaternion.AngleAxis(180f, Thinnest(local.size));
                return t;
            }

            // half a turn about a side across the shaft (the thinnest side, squared off against the shaft: a flat head stays
            // in its own plane), then the small lean that lays the shaft on the atgeir's line
            Vector3 thin = Thinnest(local.size);
            Vector3 across = thin - Vector3.Dot(thin, shaftAxis) * shaftAxis;
            if (across.sqrMagnitude < 1e-4f) across = Vector3.Cross(shaftAxis, Mathf.Abs(shaftAxis.y) < 0.9f ? Vector3.up : Vector3.right);
            Quaternion turned = t.Rest * Quaternion.AngleAxis(180f, across.normalized);
            Vector3 axis = turned * shaftAxis;
            if (Vector3.Dot(axis, donorAxis) < 0f) axis = -axis;
            t.EndForEnd = Quaternion.FromToRotation(axis, donorAxis) * turned;

            float donorStart = Vector3.Dot(donorCentre, donorAxis) - donorLength / 2f;   // the hand is at 0 along the line
            float grip = Mathf.Clamp(-donorStart / donorLength, 0.1f, 0.9f);
            Vector3 line = donorCentre - Vector3.Dot(donorCentre, donorAxis) * donorAxis;
            Vector3 centre = line + (length / 2f - grip * length) * donorAxis;
            t.EndForEndPosition = centre - t.EndForEnd * shaftCentre;
            return t;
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
