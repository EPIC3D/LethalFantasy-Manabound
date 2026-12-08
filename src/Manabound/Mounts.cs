using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Where on her the player rides, tunable in game and saved per mount in the config.
    /// Offset x = forward, y = up, z = right, as a fraction of her hips-to-head size; Lift = extra metres up.
    /// Two calibrations: small (lobby size, 24 m) and large (90 m); in between they are blended by her scale.</summary>
    internal static class Mounts
    {
        private const float SmallScale = 0.8f, LargeScale = 3f;
        private static readonly Dictionary<(Mount, bool), ConfigEntry<string>> offsets = new Dictionary<(Mount, bool), ConfigEntry<string>>();
        private static readonly Dictionary<(Mount, bool), ConfigEntry<float>> lifts = new Dictionary<(Mount, bool), ConfigEntry<float>>();
        private static readonly Dictionary<(Mount, bool), Vector3> cache = new Dictionary<(Mount, bool), Vector3>();
        private static float repeat;

        private static readonly Dictionary<Mount, string> defaults = new Dictionary<Mount, string>
        {
            { Mount.Hand, "0,0.05,0" }, { Mount.Shoulder, "0,0.12,0" }, { Mount.Neck, "-0.10,0.06,0" },
            { Mount.Back, "-0.22,0.05,0" }, { Mount.Head, "0,0.30,0" }, { Mount.Chest, "0.22,0.05,0" }, { Mount.Foot, "0.12,0.08,0" }, { Mount.Thigh, "0.08,0.06,0" },
        };

        internal static void Bind(ConfigFile cfg)
        {
            foreach (Mount m in Enum.GetValues(typeof(Mount)))
            {
                // the original keys hold the small (24 m) calibration; the large one starts as a copy of it
                offsets[(m, false)] = cfg.Bind("Mounts", m + "Offset", defaults[m], "Small size (24 m): forward,up,right as a fraction of her size (tune in game: hold RightCtrl + arrows / RightShift + arrows).");
                lifts[(m, false)] = cfg.Bind("Mounts", m + "Lift", 0f, "Small size: extra height in metres. RightCtrl + PageUp/PageDown in game.");
                offsets[(m, true)] = cfg.Bind("Mounts", m + "OffsetLarge", offsets[(m, false)].Value, "Large size (90 m) calibration, tuned in game while she is large.");
                lifts[(m, true)] = cfg.Bind("Mounts", m + "LiftLarge", lifts[(m, false)].Value, "Large size: extra height in metres.");
                offsets[(m, false)].SettingChanged += (_, __) => cache.Clear();
                offsets[(m, true)].SettingChanged += (_, __) => cache.Clear();
            }
        }

        private static float Blend(float scale) => Mathf.InverseLerp(SmallScale, LargeScale, scale);
        private static bool Band(float scale) => Blend(scale) >= 0.5f;

        private static Vector3 Parse((Mount, bool) k)
        {
            if (cache.TryGetValue(k, out var v)) return v;
            var p = offsets[k].Value.Split(',');
            v = Vector3.zero;
            for (int i = 0; i < 3 && i < p.Length; i++)
                if (float.TryParse(p[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) v[i] = f;
            cache[k] = v;
            return v;
        }

        // a calibration never tuned (still the default) takes the other one: tuning once at any size holds for all sizes
        private static bool Untuned((Mount m, bool large) k) => offsets[k].Value.Replace(" ", "") == defaults[k.m].Replace(" ", "") && lifts[k].Value == 0f;
        private static (Mount, bool) Pick(Mount m, bool large) => Untuned((m, large)) && !Untuned((m, !large)) ? (m, !large) : (m, large);
        internal static Vector3 Get(Mount m, float scale) => Vector3.Lerp(Parse(Pick(m, false)), Parse(Pick(m, true)), Blend(scale));
        // lift is in metres at the size it was tuned: it grows with her
        internal static float Lift(Mount m, float scale) => Mathf.Lerp(lifts[Pick(m, false)].Value * scale / SmallScale, lifts[Pick(m, true)].Value * scale / LargeScale, Blend(scale));

        /// <summary>RightCtrl + Up/Down: higher/lower, + Left/Right: back/forward;
        /// RightShift + Left/Right: left/right; RightCtrl + PageUp/PageDown: lift in metres. Held keys repeat.
        /// Edits the calibration nearest to her current size.</summary>
        internal static void Tune(Mount m, float scale)
        {
            bool ctrl = Input.GetKey(KeyCode.RightControl), shift = Input.GetKey(KeyCode.RightShift);
            if (!ctrl && !shift) return;
            Vector3 d = Vector3.zero; float lift = 0f;
            if (ctrl)
            {
                if (Input.GetKey(KeyCode.UpArrow)) d.y += 1; if (Input.GetKey(KeyCode.DownArrow)) d.y -= 1;
                if (Input.GetKey(KeyCode.RightArrow)) d.x += 1; if (Input.GetKey(KeyCode.LeftArrow)) d.x -= 1;
                if (Input.GetKey(KeyCode.PageUp)) lift += 1; if (Input.GetKey(KeyCode.PageDown)) lift -= 1;
            }
            else
            {
                if (Input.GetKey(KeyCode.RightArrow)) d.z += 1; if (Input.GetKey(KeyCode.LeftArrow)) d.z -= 1;
            }
            if (d == Vector3.zero && lift == 0f) { repeat = 0f; return; }
            if ((repeat -= Time.deltaTime) > 0f) return;
            repeat = 0.08f;
            var k = (m, Band(scale));
            var v = Parse(k) + d * 0.005f;
            offsets[k].Value = string.Format(CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###}", v.x, v.y, v.z);
            if (lift != 0f) lifts[k].Value = Mathf.Round((lifts[k].Value + lift * 0.05f) * 100f) / 100f;
            cache.Remove(k);
            Plugin.Log.LogInfo($"mount {m} ({(k.Item2 ? "large" : "small")}): offset {offsets[k].Value} lift {lifts[k].Value:0.00} m");
        }
    }
}
