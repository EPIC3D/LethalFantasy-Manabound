using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Manabound
{
    /// <summary>The big twin's foot comes down on the tiny one: a shield bubble keeps her safe (nothing could hurt her in the game anyway;
    /// now you see why).</summary>
    internal class TwinGuard : MonoBehaviour
    {
        private class Guard { internal GameObject bubble; internal Material mat; internal float level, until; }
        private readonly Dictionary<Giantess, Guard> guards = new Dictionary<Giantess, Guard>();
        private const float Linger = 1f;

        private void LateUpdate()
        {
            var gm = GiantessManager.Instance;
            if (gm == null || Plugin.InLobby || gm.giantesses.Count < 2) { if (guards.Count > 0) Clear(); return; }
            foreach (var g in gm.giantesses)
            {
                if (g == null || g.animator == null) continue;
                bool danger = Plugin.SmallStart.Value && g.scale * 30f < Plugin.NoDestroyBelow.Value && !PlayerLift.Holds(g) && !MagicMove.Busy(g) && gm.giantesses.Any(b => b != null && b != g && b.scale >= g.scale * 3f && Over(b, g));
                guards.TryGetValue(g, out var x);
                if (danger)
                {
                    if (x == null)
                    {
                        var go = MagicMove.Bubble(PlayerDriver.LocalPlayer, out var mat);
                        if (go == null) continue;
                        guards[g] = x = new Guard { bubble = go, mat = mat };
                        MagicMove.ShieldSound();
                        Plugin.Log.LogInfo($"guard: a foot comes down on {g.name}, her bubble is up");
                    }
                    x.until = Time.time + Linger;
                }
                if (x == null) continue;
                if (PlayerLift.Holds(g) || MagicMove.Busy(g)) x.until = 0f;
                x.level = Mathf.MoveTowards(x.level, Time.time < x.until ? 1f : 0f, Time.deltaTime / 0.2f);
                if (x.level <= 0f && Time.time >= x.until) { Drop(x); guards.Remove(g); continue; }
                MagicMove.Around(x.bubble, x.mat, g, Mathf.Lerp(1.4f, 1f, x.level), MagicMove.Alpha * x.level);
            }
            if (guards.Count > 0) foreach (var kv in guards.ToList()) if (kv.Key == null) { Drop(kv.Value); guards.Remove(kv.Key); }   // gone with a revive
        }

        private readonly Dictionary<Transform, (float y, int frame, bool down)> feet = new Dictionary<Transform, (float, int, bool)>();

        /// <summary>One of the big one's feet is right over the small one, or coming down close to her.</summary>
        private bool Over(Giantess big, Giantess small)
        {
            var a = big.animator;
            if (a == null || !a.isHuman || big.dialogue == null || small.dialogue == null) return false;
            float size = big.scale * TrueSize.UnitsPerScale(big), her = small.scale * TrueSize.UnitsPerScale(small);
            Vector3 at = small.transform.position;
            bool l = Foot(a, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, size, her, at), r = Foot(a, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, size, her, at);
            return l || r;
        }

        private bool Foot(Animator a, HumanBodyBones ankle, HumanBodyBones toes, float size, float her, Vector3 at)
        {
            var f = a.GetBoneTransform(ankle); if (f == null) return false;
            float y = f.position.y;
            if (!feet.TryGetValue(f, out var was) || was.frame < Time.frameCount - 1) was = (y, Time.frameCount, false);
            else if (was.frame < Time.frameCount) was = (y, Time.frameCount, y < was.y - 0.0005f * size);
            feet[f] = was;
            float up = y - at.y;
            if (up < -size * 0.05f || up > size * 0.5f) return false;
            var t = a.GetBoneTransform(toes);
            Vector3 p = f.position, q = t != null ? t.position : p, flat = at;
            p.y = q.y = flat.y = 0f;
            Vector3 along = q - p;
            float k = along.sqrMagnitude > 1e-6f ? Mathf.Clamp(Vector3.Dot(flat - p, along) / along.sqrMagnitude, -0.3f, 1.4f) : 0f;   // heel and toe tips reach past the bones
            float side = Vector3.Distance(flat, p + along * k);
            return side < size * (was.down ? 0.12f : 0.035f) + her * 0.3f;
        }

        private static void Drop(Guard x) { if (x.bubble != null) Destroy(x.bubble); if (x.mat != null) Destroy(x.mat); }
        private void Clear() { foreach (var x in guards.Values) Drop(x); guards.Clear(); feet.Clear(); }
    }
}
