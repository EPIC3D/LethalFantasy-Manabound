using BepInEx.Configuration;
using HarmonyLib;

namespace Manabound
{
    /// <summary>Her footsteps use the game's 90 m pipeline (stomp, camera shake, wind). While small they are light steps:
    /// below SoftStepsBelow no stomp, no shake, no wind.</summary>
    [HarmonyPatch]
    internal static class SoftSteps
    {
        private static ConfigEntry<float> below;
        internal static void Bind(ConfigFile cfg) =>
            below = cfg.Bind("Size", "SoftStepsBelow", 4f, "Below this height (m) her steps are light: no stomp power, camera shake or wind.");

        private static bool Small(Giantess g) => g != null && !Plugin.InLobby && g.scale * 30f < below.Value;

        [HarmonyPatch(typeof(Armature), "PostLateUpdate"), HarmonyPrefix]
        private static void Step(Armature __instance)
        {
            if (__instance.stepFootEvent > Armature.StepEvent.None && Small(__instance.giantess)) __instance.stepFootEvent = Armature.StepEvent.Light;
        }

        [HarmonyPatch(typeof(Armature), nameof(Armature.PlayFootstepScreenShake)), HarmonyPrefix]
        private static bool Shake(Armature __instance) => !Small(__instance.giantess);

        [HarmonyPatch(typeof(FootType), nameof(FootType.ProcessWindImpact)), HarmonyPrefix]
        private static bool Wind(FootType __instance) => !Small(__instance.GetComponentInParent<Giantess>());
    }
}
