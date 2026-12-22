using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Her real size. The game's size number (scale x 30) is ~1.6x too big next to its own world (doors 2.08 m,
    /// player 1.70 m): her model is ~18.7 m per scale unit (twins ~18.3). Measured here from her own meshes (no other mod
    /// needed), so the small start is each one's natural height.</summary>
    internal static class TrueSize
    {
        private static ConfigEntry<bool> natural;
        private static ConfigEntry<float> akipo, red, blue;
        private static readonly Dictionary<CharacterType, float> units = new Dictionary<CharacterType, float>();
        private static readonly List<Vector3> verts = new List<Vector3>();

        internal static void Bind(ConfigFile cfg)
        {
            natural = cfg.Bind("Size", "StartAtNaturalHeight", true, "The small start is each one's natural height below (real metres, measured on her model). Off: StartScale for all.");
            akipo = cfg.Bind("Size", "AkipoHeight", 1.62f, "Akipo's natural height (real m).");
            red = cfg.Bind("Size", "RedHeight", 1.72f, "Red's (Solana's) natural height (real m).");
            blue = cfg.Bind("Size", "BlueHeight", 1.70f, "Blue's (Selena's) natural height (real m).");
        }

        /// <summary>The small start size (game scale) for her.</summary>
        internal static float StartFor(Giantess g)
        {
            if (natural == null || !natural.Value || g == null || g.dialogue == null) return Plugin.StartScale.Value;
            var who = g.dialogue.character;
            float h = who == CharacterType.RedTwin ? red.Value : who == CharacterType.BlueTwin ? blue.Value : akipo.Value;
            return Mathf.Clamp(h / UnitsPerScale(g), 0.03f, 3f);
        }

        /// <summary>Real metres per scale unit: her standing (bind pose) mesh height without shoes and hats, once per character.</summary>
        internal static float UnitsPerScale(Giantess g)
        {
            var who = g.dialogue.character;
            if (units.TryGetValue(who, out var u)) return u;
            u = 0f;
            if (g.scale > 1e-4f)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r.sharedMesh == null || Skip(r.name) || Skip(r.transform.parent != null ? r.transform.parent.name : "")) continue;
                    var m = Matrix4x4.TRS(r.transform.position, r.transform.rotation, r.transform.lossyScale);
                    r.sharedMesh.GetVertices(verts);
                    foreach (var v in verts) { float y = m.MultiplyPoint3x4(v).y; if (y < lo) lo = y; if (y > hi) hi = y; }
                }
                verts.Clear();
                if (hi > lo) u = (hi - lo) / g.scale;
            }
            if (u < 5f || u > 40f) { u = who == CharacterType.Akipo ? 18.7f : 18.3f; Plugin.Log.LogInfo($"true size: {who} not measurable, {u} m per scale"); }
            else Plugin.Log.LogInfo($"true size: {who} {u:0.00} m per scale (the game says 30)");
            units[who] = u;
            return u;
        }

        private static bool Skip(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("shoe") || n.Contains("heel") || n.Contains("sock") || n.Contains("boot") || n.Contains("sandal")
                || n.Contains("slipper") || n.Contains("hat") || n.Contains("cap") || n.Contains("helmet") || n.Contains("hood") || n.Contains("crown");
        }
    }
}
