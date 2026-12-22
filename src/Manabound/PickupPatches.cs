using UnityEngine;
using HarmonyLib;

namespace Manabound
{
    /// <summary>During the pickup the mod drives her: her behaviour logic pauses (her idle foot IK keeps running),
    /// and the grab animation's "grab" event reaches the mod instead of her behaviour.</summary>
    [HarmonyPatch]
    internal static class PickupPatches
    {
        private static bool Mine(GiantessAI ai) => ai != null && (Posed(ai.giantess) || (Feeding.Standing && ai.giantess == Weak.Turn) || !Plugin.InLobby && (false || (Carry.Takeover && ai.giantess == GiantessManager.GetFirstGiantess)));

        /// <summary>This one is in one of our poses or in your arms (with several of them only that one, the others go on).</summary>
        internal static bool Posed(Giantess g) => Weak.OtherSits(g) || (CrawlTest.Active && CrawlTest.Instance != null && CrawlTest.Instance.Target == g) || PlayerLift.Holds(g);

        [HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.TransitionUpdate)), HarmonyPrefix]
        private static bool Transition(GiantessAI __instance) => !Mine(__instance);

        [HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.StateUpdate)), HarmonyPrefix]
        private static bool StateUpd(GiantessAI __instance) => !Mine(__instance);

        /// <summary>While crawling her behaviour's IK would plant her feet in a standing pose: skip it.</summary>
        [HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.OnCustomAnimatorIK)), HarmonyPrefix]
        private static bool Ik(GiantessAI __instance)
        {
            if (!Posed(__instance.giantess) && (Plugin.InLobby || !GateWalk.IsCrawling(__instance.giantess))) return true;
            // clear the Unity IK goals, or the last standing goals keep pulling her feet/hands (tangled legs)
            var a = __instance.animator;
            if (a != null)
                foreach (AvatarIKGoal goal in System.Enum.GetValues(typeof(AvatarIKGoal)))
                { a.SetIKPositionWeight(goal, 0f); a.SetIKRotationWeight(goal, 0f); }
            if (a != null)
                foreach (AvatarIKHint hint in System.Enum.GetValues(typeof(AvatarIKHint))) a.SetIKHintPositionWeight(hint, 0f);
            return false;
        }

        [HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.SendBehaviourMessage)), HarmonyPrefix]
        private static bool Message(GiantessAI __instance, string message)
        {
            if (!Mine(__instance)) return true;
            Plugin.Log.LogInfo($"anim event '{message}'");
            if (message == "grab") Carry.Instance?.OnGrab();
            return false;
        }
    }
}
