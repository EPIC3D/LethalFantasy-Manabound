using BepInEx.Configuration;
using HarmonyLib;

namespace Manabound
{
    /// <summary>The game's foot grab (look at a spot on her and jump to it) only uses her shoes and her skin below a
    /// cut height (FootGrabReference.yFilter, plus foot-only replacement meshes). Without the cut her whole skin mesh can
    /// be grabbed: jump from spot to spot all the way up to her head.</summary>
    [HarmonyPatch(typeof(GiantessFootGrabManager), nameof(GiantessFootGrabManager.Setup))]
    internal static class BodyGrab
    {
        private static ConfigEntry<bool> wholeBody;

        internal static void Bind(ConfigFile cfg) =>
            wholeBody = cfg.Bind("Climb", "WholeBodyGrab", true, "The game's foot grab works on her whole body (look at a spot, jump to it), not only her feet. Applies from the next mission.");

        [HarmonyPrefix]
        private static void Prefix(GiantessFootGrabManager.FootGrabReferenceData[] references)
        {
            if (wholeBody == null || !wholeBody.Value || references == null) return;
            foreach (var r in references)
            {
                var f = r.reference;
                if (f == null) continue;
                Plugin.Log.LogInfo($"body grab: {f.name} (cut at {f.yFilter}, replacement {(f.replacementMesh != null ? f.replacementMesh.name : "-")}) -> whole mesh");
                f.yFilter = 0f;
                f.replacementMesh = null;
                f.cachedCutMesh = null;
            }
        }
    }
}
