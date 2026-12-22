using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>A statue's firework waits by her head until she reacts (her angry pre-stage). While she is posed or in your
    /// arms her AI is skipped, so it would wait forever and its purple glow follow her. After a while it pops by itself.</summary>
    [HarmonyPatch(typeof(TurretBullet), "LateUpdate")]
    internal static class TurretPop
    {
        private const float Wait = 12f;
        private static readonly AccessTools.FieldRef<TurretBullet, Giantess> giantessTarget = AccessTools.FieldRefAccess<TurretBullet, Giantess>("giantessTarget");

        [HarmonyPrefix]
        private static void Prefix(TurretBullet __instance)
        {
            var b = __instance;
            if (b.state != TurretBullet.BulletState.SetupWaitGiantess && b.state != TurretBullet.BulletState.WaitingGiantess) return;
            if (b.stateTime < Wait) return;
            var g = giantessTarget(b);
            if (g != null && !PickupPatches.Posed(g) && !Errands.Excused(g)) return;   // her AI runs: the game's own reaction comes, however long it takes (a small twin beside a big one never reacts)
            if (b.confettiGiantessPrefab != null) Object.Instantiate(b.confettiGiantessPrefab, b.transform.position, Quaternion.identity);
            b.state = TurretBullet.BulletState.DestroyNextFrame;
            b.stateTime = 0f;
            Plugin.Log.LogInfo("firework: she did not react, it pops by itself");
        }
    }
}
