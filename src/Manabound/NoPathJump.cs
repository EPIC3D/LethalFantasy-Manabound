using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>The game's path walking puts her straight onto the path (one frame) when she starts off it, e.g. after
    /// being put down or breaking out of a house: a jump of many metres. While small she catches up by walking instead
    /// (at most twice her walking speed), so the jump becomes a short straight walk onto the path.</summary>
    [HarmonyPatch(typeof(Giantess), nameof(Giantess.SetPosition))]
    internal static class NoPathJump
    {
        [HarmonyPrefix]
        private static void Prefix(Giantess __instance, ref Vector3 position)
        {
            var g = __instance;
            if (Plugin.InLobby || !Plugin.SmallStart.Value || g.scale * 30f >= 90f || PlayerLift.Active || Time.deltaTime <= 0f) return;
            var b = g.aiLogic != null ? g.aiLogic.currentBehaviour : null;
            if (!(b is GiantessBehaviourCasualWalking) && !(b is GiantessBehaviourStompWalking)) return;
            Vector3 from = g.GetPosition();
            Vector3 d = position - from; d.y = 0f;
            float max = Mathf.Max(0.05f, g.GetMovementSpeed * Time.deltaTime * 2f);
            if (d.magnitude <= Mathf.Max(max, 0.5f)) return;
            Vector3 to = from + d.normalized * max;
            position = new Vector3(to.x, position.y, to.z);
            if (Time.frameCount % 30 == 0) Plugin.Log.LogInfo($"walk: catching up {d.magnitude:0.0} m to her path instead of jumping");
        }
    }
}
