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
        private static ConfigEntry<float> burstFrom;
        internal static void Bind(ConfigFile cfg)
        {
            burstFrom = cfg.Bind("Lift", "HouseBurst", 8f, "Left behind in the shrink house when you walk out and nobody is there to stomp it: she shoots up to this size (game metres; at least her own) for a moment, the house breaks apart, and she goes back to her own size. With her twin about to stomp it she comes to you by magic in a shield bubble. 0 = always by magic.");
            on = cfg.Bind("Lift", "ShrinkAlong", true, "When something shrinks you for a while (shrink house, trap, dust) with her in your arms she shrinks with you, and grows back when you do. false = you put her down.");
        }

        // her own size, and how small you were when you lifted her (1 = normal)
        private static readonly Dictionary<Giantess, (float size, float you)> real = new Dictionary<Giantess, (float, float)>();
        // the same size once more, kept as long as she exists: if the entry above is ever lost she still gets it back
        private static readonly Dictionary<Giantess, float> known = new Dictionary<Giantess, float>();
        private static readonly HashSet<Giantess> inHouse = new HashSet<Giantess>();
        // left behind in the shrink house: when she started to shoot up, from which size, and whether the house has gone yet
        private class Surge { internal float at, from; internal bool broke; }
        private static readonly Dictionary<Giantess, Surge> surges = new Dictionary<Giantess, Surge>();
        private static readonly HashSet<Giantess> warned = new HashSet<Giantess>();   // has said that it is coming
        private const float Up = 1.2f, Stay = 0.5f, Down = 1.2f;
        /// <summary>Her size for "too weak to walk": shooting up for a moment does not make her strong.</summary>
        internal static float Strength(Giantess g) => surges.ContainsKey(g) && real.TryGetValue(g, out var r) ? Mathf.Min(g.scale, r.size) : g.scale;

        /// <summary>One frame of it; true when it is over.</summary>
        private static bool Shoot(Giantess g, Surge s, float own)
        {
            QuietFeet.For(g, 1.5f);
            float peak = Mathf.Max(burstFrom.Value / 30f, own), t = Time.time - s.at;
            if (t < Up) g.scale = Mathf.Lerp(s.from, peak, Mathf.SmoothStep(0f, 1f, t / Up));
            else g.scale = Mathf.Lerp(peak, own, Mathf.SmoothStep(0f, 1f, (t - Up - Stay) / Down));
            g.UpdateScale();
            if (!s.broke && g.scale >= peak * 0.5f)
            {
                s.broke = HouseLetsGo.Burst(g);
                if (s.broke) ToGround(g);
            }
            return t >= Up + Stay + (peak > own ? Down : 0f);
        }

        /// <summary>The house is gone: she stands on the ground where it was.</summary>
        private static void ToGround(Giantess g)
        {
            IndoorFloor.SetFloor(g, float.NaN);
            g.transform.position = AttachToGroundBase.GetGroundOrMapPosition(g.transform.position);
            CrawlAnim.Reground(g);
        }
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

        internal static void ResetState() { real.Clear(); inHouse.Clear(); surges.Clear(); warned.Clear(); buffs.Clear(); Clip(1f); }

        /// <summary>You got smaller than when you lifted these: they come along.</summary>
        internal static void Join(float youAtLift, params Giantess[] held)
        {
            if (!on.Value || You >= youAtLift * 0.99f) return;
            foreach (var g in held) if (g != null && !real.ContainsKey(g)) { real[g] = (g.scale, youAtLift); known[g] = g.scale; Plugin.Log.LogInfo($"shrink: {g.name} ({g.scale * 30f:0.0} m) shrinks with you"); }
        }

        /// <summary>Every frame: her size follows yours; back to normal, she is herself again.</summary>
        internal static void Tick()
        {
            if (!PlayerLift.Active) Clip(1f);   // only while she is in your arms
            if (known.Count > 0) Lost();
            if (real.Count == 0) return;
            foreach (var kv in real.ToList())
            {
                var g = kv.Key;
                if (g == null) { real.Remove(g); inHouse.Remove(g); surges.Remove(g); continue; }
                var you = PlayerDriver.LocalPlayer;
                bool held = PlayerLift.Holds(g), youOut = you != null && !you.shrunk;
                if (held && youOut) inHouse.Remove(g);   // she came out in your arms
                else if (House < 0.99f && !youOut)
                {
                    if (held || HouseLetsGo.IsIn(g)) inHouse.Add(g); else inHouse.Remove(g);   // put down in front of it does not count
                }
                float f = Ratio(g);
                bool done = f > 0.99f;
                if (held) surges.Remove(g);
                else if (burstFrom.Value > 0f && youOut && inHouse.Contains(g))
                {
                    // you are out, she is still in there: she waits until you have grown, then up she goes, house and all
                    if (!surges.TryGetValue(g, out var s) && HouseLetsGo.CanBurst(g))
                    {
                        if (warned.Add(g)) Talk.HouseBurst(g, 0);
                        if (!done) continue;
                        surges[g] = s = new Surge { at = Time.time, from = g.scale };
                    }
                    if (s != null && !Shoot(g, s, kv.Value.size)) continue;
                }
                if (!held && youOut && inHouse.Contains(g) && !surges.ContainsKey(g))
                {
                    // she stays tiny in there until you have grown, then she comes to you by magic
                    if (done && !MagicMove.Busy(g)) MagicMove.NextToPlayer(g);
                    continue;
                }
                float want = done ? kv.Value.size : kv.Value.size * f;
                if (done) real.Remove(g);
                if (!Mathf.Approximately(g.scale, want)) { g.scale = want; g.UpdateScale(); }
                if (!done) continue;
                Plugin.Log.LogInfo($"shrink: {g.name} is {g.scale * 30f:0.0} m again");
                warned.Remove(g);
                bool house = inHouse.Remove(g), broke = surges.TryGetValue(g, out var sg) && sg.broke; surges.Remove(g);
                if (PlayerLift.Holds(g)) continue;
                if (broke)
                {
                    ToGround(g);
                    Talk.HouseBurst(g, 1);
                }
                else if (house)
                {
                    // left behind in the house: nobody could reach her any more, so she comes out with you
                    MagicMove.NextToPlayer(g);
                    continue;
                }
                CrawlAnim.Reground(g);
                GroundAlign.ResetHips(g);
            }
            if (real.Count == 0) Clip(1f);
        }

        /// <summary>Her own size back at once.</summary>
        internal static void Finish(Giantess g)
        {
            if (g == null || !real.TryGetValue(g, out var r)) return;
            real.Remove(g); inHouse.Remove(g); surges.Remove(g); warned.Remove(g);
            g.scale = r.size; g.UpdateScale();
            Plugin.Log.LogInfo($"shrink: {g.name} is {g.scale * 30f:0.0} m again");
        }

        /// <summary>You are your normal size, she is not tracked as shrunk, but still far below any size of her own: reported from
        /// 0.2.0 (tiny for good after a shrink house), cause not found. Give her her size back.</summary>
        private static void Lost()
        {
            if (You < 0.99f || GiantessAI.endGameActive) return;
            foreach (var kv in known.ToList())
            {
                var g = kv.Key;
                if (g == null) { known.Remove(g); continue; }
                if (real.ContainsKey(g) || g.scale >= kv.Value * 0.5f || g.scale >= TrueSize.StartFor(g) * 0.9f) continue;
                Plugin.Log.LogWarning($"shrink: {g.name} was still {g.scale * 30f:0.00} m with nobody shrunk, back to {kv.Value * 30f:0.0} m");
                g.scale = kv.Value; g.UpdateScale();
                if (!PlayerLift.Holds(g)) { CrawlAnim.Reground(g); GroundAlign.ResetHips(g); }
            }
        }

        /// <summary>You died small: her own size back before the game stores and shrinks it.</summary>
        internal static void RestoreNow()
        {
            foreach (var kv in real) if (kv.Key != null) { kv.Key.scale = kv.Value.size; kv.Key.UpdateScale(); }
            real.Clear(); inHouse.Clear(); surges.Clear(); warned.Clear(); Clip(1f);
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
