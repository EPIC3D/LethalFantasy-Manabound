using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>Which giantess killed you: the one whose stomp it was, else the one in her end-game chase.
    /// Read (and cleared) by the duo's revive shrink: she is the one who shrinks.</summary>
    [HarmonyPatch]
    internal static class Killer
    {
        internal static CharacterType? Last;
        private static Giantess stomping;

        // the stomp check sits on a collider outside her hierarchy: catch it at her foot, which knows her
        private static readonly AccessTools.FieldRef<FootType, Giantess> footOf = AccessTools.FieldRefAccess<FootType, Giantess>("giantess");
        internal static Giantess OwnerOf(FootType f) => f != null ? footOf(f) : null;
        [HarmonyPatch(typeof(FootType), nameof(FootType.ProcessPlayerDetectionCollider)), HarmonyPrefix]
        private static void StompPre(FootType __instance) => stomping = footOf(__instance);
        [HarmonyPatch(typeof(FootType), nameof(FootType.ProcessPlayerDetectionCollider)), HarmonyFinalizer]
        private static void StompPost() => stomping = null;

        [HarmonyPatch(typeof(PlayerDriver), nameof(PlayerDriver.KillBypass)), HarmonyPrefix]
        private static void Death()
        {
            var g = stomping ?? Chasing() ?? NearestFoot();
            Last = g != null && g.dialogue != null ? g.dialogue.character : (CharacterType?)null;
            Plugin.Log.LogInfo($"death: {(g != null ? g.name : "no giantess")} killed you");
        }

        /// <summary>Last resort: the one whose foot is nearest to you for her size (a 90 m foot 3 m away, not a 2.6 m girl 1 m away).</summary>
        private static Giantess NearestFoot()
        {
            var gm = GiantessManager.Instance; if (gm == null) return null;
            var me = PlayerDriver.GetPlayerPosition();
            Giantess best = null; float bestD = 1.5f;
            foreach (var g in gm.giantesses)
            {
                if (g == null || g.animator == null || g.scale <= 0f) continue;
                foreach (var b in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                {
                    var t = g.animator.GetBoneTransform(b); if (t == null) continue;
                    float d = UnityEngine.Vector3.Distance(t.position, me) / g.scale;
                    if (d < bestD) { bestD = d; best = g; }
                }
            }
            return best;
        }

        private static Giantess Chasing()
        {
            var gm = GiantessManager.Instance; if (gm == null) return null;
            foreach (var g in gm.giantesses)
            {
                var b = g != null && g.aiLogic != null ? g.aiLogic.currentBehaviour : null;
                for (var t = b?.GetType(); t != null; t = t.BaseType)
                    if (t.Name.StartsWith("GiantessBehaviourEndGame")) return g;
            }
            return null;
        }
    }
}
