using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace Manabound
{
    /// <summary>While carrying (ForceWalk on), only calm movement/idle behaviours may be chosen.
    /// Every behaviour overrides CanBeSelected, so each override is patched.</summary>
    internal static class CarryPatches
    {
        private static readonly HashSet<Type> Allowed = new HashSet<Type>
        {
            typeof(GiantessBehaviourCasualWalking), typeof(GiantessBehaviourStompWalking),
            typeof(GiantessBehaviourStandIdle), typeof(GiantessBehaviourLargeModeStandIdle),
            typeof(GiantessBehaviourLargeModeStompWalking), typeof(GiantessBehaviourGrow),
        };

        internal static void Apply(Harmony h)
        {
            var postfix = new HarmonyMethod(typeof(CarryPatches), nameof(Postfix));
            int n = 0;
            foreach (var t in typeof(GiantessBehaviour).Assembly.GetTypes().Where(t => typeof(GiantessBehaviour).IsAssignableFrom(t) && !t.IsAbstract))
            {
                var m = AccessTools.DeclaredMethod(t, "CanBeSelected", new[] { typeof(GiantessAI) });
                if (m == null || m.IsAbstract) continue;
                try { h.Patch(m, postfix: postfix); n++; } catch (Exception e) { Plugin.Log.LogWarning($"patch {t.Name}: {e.Message}"); }
            }
            Plugin.Log.LogInfo($"carry filter on {n} behaviours");
        }

        private static void Postfix(GiantessBehaviour __instance, GiantessAI __0, ref bool __result)
        {
            if (Plugin.InLobby || !__result) return;   // the mod stays out of the lobby
            var g = __0 != null ? __0.giantess : null;
            // someone small was just revived with you: a big one starts with an idle / her revive talk, she does not take you into her hand
            if (g != null && __0.currentBehaviour == null && Giantess.isRespawning && Weak.AnyWeak && !(__instance is GiantessBehaviourStandIdle || __instance is GiantessBehaviourLargeModeStandIdle || __instance is GiantessBehaviourRespawnTease))
            { __result = false; return; }
            if (__result && GateWalk.CrawlMode && g == GiantessManager.GetFirstGiantess && !(__instance is GiantessBehaviourCasualWalking || __instance is GiantessBehaviourStandIdle || __instance is GiantessBehaviourLargeModeStandIdle))
            { __result = false; return; }
            if (__instance is GiantessBehaviourGrow && ShrinkAlong.Tiny(g)) { __result = false; return; }   // shrunk with you for a while: she grows after it
            // too weak to walk (only this one; a big twin goes on as usual) (small, after the start or a revive): idle, grow, or the revive talk only
            if (__result && Weak.IsWeak(g) && !(__instance is GiantessBehaviourStandIdle || __instance is GiantessBehaviourLargeModeStandIdle || __instance is GiantessBehaviourGrow || __instance is GiantessBehaviourRespawnTease))
            { __result = false; return; }
            if (__result && Indoors.OtherWaits(g) && !(__instance is GiantessBehaviourStandIdle || __instance is GiantessBehaviourLargeModeStandIdle || __instance is GiantessBehaviourGrow))
            { __result = false; return; }
            if (g != null && g != GiantessManager.GetFirstGiantess) return;   // the rest is about the one you ride / call / put down indoors
            // at a waypoint: a short idle first
            if (__result && Waypoint.Idling && !(__instance is GiantessBehaviourStandIdle || __instance is GiantessBehaviourLargeModeStandIdle))
            { __result = false; return; }
            // put down indoors: she waits there until called
            if (__result && Indoors.Waiting && !(__instance is GiantessBehaviourStandIdle || __instance is GiantessBehaviourLargeModeStandIdle || __instance is GiantessBehaviourGrow))
            { __result = false; return; }
            if (__result && ((Carry.Active && Plugin.ForceWalk.Value) || (GateWalk.Follow && GateWalk.PlayerElsewhere)) && !Allowed.Contains(__instance.GetType()))
                __result = false;
        }
    }
}
