using HarmonyLib;

namespace Manabound
{
    /// <summary>Missions start at the lobby size instead of the mission minimum (90 m).
    /// Only her current size changes; the level's min/max sizes (and the score that depends on them) stay.
    /// Applied just before her foot IK is set up in Awake, so her feet start in a stance for the small size.</summary>
    [HarmonyPatch]
    internal static class StartSize
    {
        private static Giantess waking;

        [HarmonyPatch(typeof(Giantess), "Awake"), HarmonyPrefix]
        private static void AwakePre(Giantess __instance) => waking = __instance;

        [HarmonyPatch(typeof(Giantess), "Awake"), HarmonyPostfix]
        private static void AwakePost() => waking = null;

        [HarmonyPatch(typeof(GiantessIK), nameof(GiantessIK.AwakeIK)), HarmonyPrefix]
        private static void BeforeIk(GiantessIK __instance)
        {
            var g = __instance.GetComponentInParent<Giantess>() ?? GiantessManager.GetFirstGiantess;
            var setup = SetupManager.Instance;
            if (g == null || g != waking || !Plugin.SmallStart.Value || !Plugin.MissionStartSmall.Value || setup == null || setup.isLobby || Giantess.isRespawning) return;
            float from = g.scale;
            g.scale = TrueSize.StartFor(g);
            g.growth.reachedScaleCap = false;
            Barefoot.Check(g, true);
            g.UpdateScale();
            g.ImmeidateUpdateYPosition();
            Plugin.Log.LogInfo($"start size {from:0.00} -> {g.scale:0.00} ({g.scale * 30f:0.0} m)");
        }
    }

    /// <summary>The game never expects her below 90 m in a mission: her walking speed stops shrinking at scale 3,
    /// so at 24 m she would move as fast as at 90 m and her feet slide. Below 3 the speed shrinks with her size.</summary>
    [HarmonyPatch(typeof(Giantess), nameof(Giantess.UpdateGiantessValues))]
    internal static class SmallSpeed
    {
        [HarmonyPostfix]
        private static void Postfix(Giantess __instance)
        {
            if (!Plugin.SmallStart.Value || __instance.scale >= 3f || SetupManager.Instance == null || SetupManager.Instance.isLobby) return;
            __instance.movementSpeed *= UnityEngine.Mathf.Pow(__instance.scale / 3f, Plugin.SmallSpeedPower.Value);   // 1 = in proportion to her size; less = a small her walks relatively faster
            // The game's growth curve pow(-0.6 + 0.25 * scale, 0.36) is NaN below scale 2.4: the growth bar max and the
            // spurt size become NaN, so the bar never fills and she cannot grow. Below 2.6 use fixed small-size values.
            if (__instance.scale < 2.6f)
            {
                __instance.scaleExponentialScale = SpurtFactor(ShrinkAlong.Real(__instance));
                if (__instance.growth != null) { __instance.growth.growthMaxCharge = Plugin.SmallGrowthBar.Value * BarFactor(ShrinkAlong.Real(__instance)); if (float.IsNaN(__instance.growth.growthCharge)) __instance.growth.growthCharge = 0f; }
            }
        }

        /// <summary>Each size step reached needs a little more food (+10% per step).</summary>
        private static float BarFactor(float scale)
        {
            int n = 0;
            foreach (var t in Plugin.GrowthSteps.Value.Split(','))
                if (float.TryParse(t.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s) && scale >= s - 0.01f) n++;
            return 1f + 0.1f * n;
        }

        /// <summary>A spurt adds about 2.5 * factor + 0.05 * scale; pick the factor that lands on the next step.</summary>
        private static float SpurtFactor(float scale)
        {
            foreach (var t in Plugin.GrowthSteps.Value.Split(','))
                if (float.TryParse(t.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float target) && target > scale + 0.05f)
                    return UnityEngine.Mathf.Max(0.01f, (target - scale * 1.05f) / 2.5f);
            return Plugin.SmallSpurt.Value;
        }
    }
}

namespace Manabound
{
    /// <summary>The game's spurt size is random (x0.75..1.5, more when several bars are full): below the last
    /// GrowthSteps size each spurt ends exactly at the next step.</summary>
    [HarmonyPatch(typeof(GiantessBehaviourGrow), nameof(GiantessBehaviourGrow.BehaviourStart))]
    internal static class GrowthSteps
    {
        private static readonly AccessTools.FieldRef<GiantessBehaviourGrow, float> start = AccessTools.FieldRefAccess<GiantessBehaviourGrow, float>("startScale");
        private static readonly AccessTools.FieldRef<GiantessBehaviourGrow, float> end = AccessTools.FieldRefAccess<GiantessBehaviourGrow, float>("endScale");

        [HarmonyPostfix]
        private static void Postfix(GiantessBehaviourGrow __instance)
        {
            if (!Plugin.SmallStart.Value || SetupManager.Instance == null || SetupManager.Instance.isLobby) return;
            float s = start(__instance);
            foreach (var t in Plugin.GrowthSteps.Value.Split(','))
                if (float.TryParse(t.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float target) && target > s + 0.02f)
                {
                    Plugin.Log.LogInfo($"growth step: {s * 30f:0.0} m -> {target * 30f:0.0} m (game wanted {end(__instance) * 30f:0.0} m)");
                    end(__instance) = target;
                    var gg = __instance.GetComponentInParent<Giantess>();
                    if (gg != null && gg.growth != null && target < SetupManager.Instance.gts_MaxScale) gg.growth.reachedScaleCap = false;
                    return;
                }
        }
    }
}

namespace Manabound
{
    /// <summary>A small her walks relatively faster (SmallSpeedPower): her animations play faster by the same factor,
    /// so she takes quicker steps instead of longer ones (feet would slide).</summary>
    [HarmonyPatch(typeof(Giantess), "UpdateAnimationSizeSpeed")]
    internal static class SmallAnimSpeed
    {
        [HarmonyPrefix]
        private static void Prefix(Giantess __instance, ref float s)
        {
            if (!Plugin.SmallStart.Value || __instance.scale >= 3f || SetupManager.Instance == null || SetupManager.Instance.isLobby) return;
            float boost = UnityEngine.Mathf.Pow(__instance.scale / 3f, Plugin.SmallSpeedPower.Value - 1f) * Plugin.SmallAnimFactor.Value;
            s *= UnityEngine.Mathf.Clamp(boost, 1f, 6f);
        }
    }
}

namespace Manabound
{
    /// <summary>Small (below 90 m) her steps do not dig up crafting crystals.</summary>
    [HarmonyPatch(typeof(FootType), nameof(FootType.AttemptToSpawnCraftingItem))]
    internal static class NoSmallCrystals
    {
        private static bool Prefix(FootType __instance)
        {
            var g = Killer.OwnerOf(__instance) ?? GiantessManager.GetFirstGiantess;
            return !(Plugin.SmallStart.Value && g != null && g.scale * 30f < 90f);
        }
    }
}

namespace Manabound
{
    /// <summary>The stain the game paints on her where you were stepped on is sized 3 / her scale: tiny, it covers her
    /// whole legs (black feet / stockings). Keep it at its 90 m size.</summary>
    [HarmonyPatch(typeof(GiantessDecalPainter), nameof(GiantessDecalPainter.SetScaleUV))]
    internal static class SmallDecal
    {
        private static void Prefix(ref float size) { if (size < 3f) size = 3f; }
    }
}

namespace Manabound
{
    /// <summary>Her step shockwave reaches as far as a curve over her scale says; below the game's 90 m (scale 3) the
    /// curve stays at its 90 m value, so a 48 m Akipo knocked you over from far away. Scale it down with her.</summary>
    [HarmonyPatch(typeof(CheckPlayerInMeshCollider), nameof(CheckPlayerInMeshCollider.GetPlayerDistanceForPushback))]
    internal static class SmallShockwave
    {
        private static void Postfix(Giantess giantess, ref float __result) { if (giantess != null && giantess.scale < 3f) __result *= giantess.scale / 3f; }
    }
}
