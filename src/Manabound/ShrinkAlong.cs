using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>Something shrinks you for a while (shrink house, shrinking dust, a shrinking firework...) with her in your arms: she
    /// shrinks with you in proportion, stays in your arms (you can put her down and lift her again), and grows back when you do.
    /// Your permanent size (crucible upgrade) does not count.</summary>
    [HarmonyPatch]
    internal static class ShrinkAlong
    {
        private static ConfigEntry<bool> on;
        internal static void Bind(ConfigFile cfg) => on = cfg.Bind("Lift", "ShrinkAlong", true, "When something shrinks you for a while (shrink house, trap, dust) with her in your arms she shrinks with you, and grows back when you do. false = you put her down.");

        // her own size, and how small you were when you lifted her (1 = normal)
        private static readonly Dictionary<Giantess, (float size, float you)> real = new Dictionary<Giantess, (float, float)>();
        private static readonly HashSet<Giantess> inHouse = new HashSet<Giantess>();
        private static readonly Dictionary<object, float> buffs = new Dictionary<object, float>();   // the shrinking effects on you that end by themselves
        private static float nearClip = -1f, farClip;
        private static Camera clipCam;

        [HarmonyPatch(typeof(PlayerBuffTemplates.GenericShrinkBuff), nameof(PlayerBuffTemplates.GenericShrinkBuff.UpdateShrinkLerp)), HarmonyPostfix]
        private static void Lerp(PlayerBuffTemplates.GenericShrinkBuff __instance, float lerp) { if (__instance is PlayerBuffTemplates.TemporaryShrinkBuff) buffs[__instance] = Mathf.Lerp(1f, 1f - __instance.playerScale, lerp); }
        [HarmonyPatch(typeof(PlayerBuffTemplates.GenericShrinkBuff), nameof(PlayerBuffTemplates.GenericShrinkBuff.End)), HarmonyPostfix]
        private static void Ended(PlayerBuffTemplates.GenericShrinkBuff __instance) => buffs.Remove(__instance);

        /// <summary>The shrink house (it changes your base size).</summary>
        private static float House { get { var p = PlayerDriver.LocalPlayer; return p != null && p.playerScale != null ? p.playerScale._baseValue : 1f; } }
        /// <summary>How small you are for now (1 = your normal size).</summary>
        internal static float You { get { float f = House; foreach (var b in buffs.Values) f *= b; return Mathf.Clamp(f, 0.01f, 1f); } }

        internal static bool Tiny(Giantess g) => g != null && real.ContainsKey(g);
        /// <summary>Her size without the shrinking.</summary>
        internal static float Real(Giantess g) => real.TryGetValue(g, out var r) ? r.size : g.scale;
        internal static float Ratio(Giantess g) => g != null && real.TryGetValue(g, out var r) ? Mathf.Clamp(You / r.you, 0.01f, 1f) : 1f;
        /// <summary>How small you both are, you and the one in your arms (1 = normal): every hold distance is multiplied by it.</summary>
        internal static float Factor => Ratio(PlayerLift.Held);
        /// <summary>For a lift: how small you are when she has her own size in your arms.</summary>
        internal static float Base(Giantess g) => real.TryGetValue(g, out var r) ? r.you : You;

        internal static void ResetState() { real.Clear(); inHouse.Clear(); buffs.Clear(); Clip(1f); }

        /// <summary>You got smaller than when you lifted these: they come along.</summary>
        internal static void Join(float youAtLift, params Giantess[] held)
        {
            if (!on.Value || You >= youAtLift * 0.99f) return;
            foreach (var g in held) if (g != null && !real.ContainsKey(g)) { real[g] = (g.scale, youAtLift); Plugin.Log.LogInfo($"shrink: {g.name} ({g.scale * 30f:0.0} m) shrinks with you"); }
        }

        /// <summary>Every frame: her size follows yours; back to normal, she is herself again.</summary>
        internal static void Tick()
        {
            if (!PlayerLift.Active) Clip(1f);   // only while she is in your arms
            if (real.Count == 0) return;
            foreach (var kv in real.ToList())
            {
                var g = kv.Key;
                if (g == null) { real.Remove(g); inHouse.Remove(g); continue; }
                if (House < 0.99f) inHouse.Add(g);
                float f = Ratio(g);
                bool done = f > 0.99f;
                float want = done ? kv.Value.size : kv.Value.size * f;
                if (done) real.Remove(g);
                if (!Mathf.Approximately(g.scale, want)) { g.scale = want; g.UpdateScale(); }
                if (!done) continue;
                Plugin.Log.LogInfo($"shrink: {g.name} is {g.scale * 30f:0.0} m again");
                bool house = inHouse.Remove(g);
                if (PlayerLift.Holds(g)) continue;
                if (house)
                {
                    // left behind in the house: nobody could reach her any more, so she comes out with you
                    IndoorFloor.SetFloor(g, float.NaN);
                    Weak.PlaceNextToPlayer(g);
                    Plugin.Log.LogInfo("shrink: she was still in the house, now she is next to you");
                }
                CrawlAnim.Reground(g);
                GroundAlign.ResetHips(g);
            }
            if (real.Count == 0) Clip(1f);
        }

        /// <summary>You died small: her own size back before the game stores and shrinks it.</summary>
        internal static void RestoreNow()
        {
            foreach (var kv in real) if (kv.Key != null) { kv.Key.scale = kv.Value.size; kv.Key.UpdateScale(); }
            real.Clear(); inHouse.Clear(); Clip(1f);
        }

        /// <summary>No growth spurt meanwhile (her size is not her own): the full bar waits.</summary>
        [HarmonyPatch(typeof(GiantessGrowth), nameof(GiantessGrowth.WantsToGrowSpurt), MethodType.Getter), HarmonyPostfix]
        private static void Wait(GiantessGrowth __instance, ref bool __result) { if (__result && Tiny(__instance.giantess)) __result = false; }

        /// <summary>So close to your eyes the camera would cut her away: let it see nearer meanwhile. The far end comes nearer by the
        /// same rate: the game's 0.01 - 100000 is already at the edge of float precision, any wider and the sky turns to black and glare.</summary>
        internal static void Clip(float f)
        {
            if (f < 0.99f)
            {
                var c = Camera.main; if (c == null) return;
                if (clipCam != c) { Clip(1f); clipCam = c; nearClip = c.nearClipPlane; farClip = c.farClipPlane; Plugin.Log.LogInfo($"shrink: camera sees {nearClip} - {farClip} m, nearer while you hold her"); }
                float near = Mathf.Max(Mathf.Min(0.003f, nearClip), nearClip * f);
                c.nearClipPlane = near; c.farClipPlane = farClip * near / nearClip;
            }
            else if (nearClip > 0f) { if (clipCam != null) { clipCam.nearClipPlane = nearClip; clipCam.farClipPlane = farClip; } clipCam = null; nearClip = -1f; }
        }
    }
}
