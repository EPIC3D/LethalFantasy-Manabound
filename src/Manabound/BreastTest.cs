using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using MagicaCloth2;
using UnityEngine;

namespace Manabound
{
    /// <summary>
    /// Breast physics (MagicaCloth Breast_L/R of the current outfit):
    /// - on all fours (crawling, a held pose) they hang down like drops: gravity straight to the ground, no falloff
    ///   cancelling it near the rest shape, a softer spring back;
    /// - heavier when another mod says so (Handle With Care's swell publishes "LF.BreastWeight.&lt;character&gt;" in the
    ///   AppDomain data: the extra weight as a factor, 0 = normal). This class is then the only one writing the cloth
    ///   settings (it announces itself as "LF.BreastPhysicsOwner"), so the two never fight over the saved originals.
    /// SetParameterChange restarts their simulation (a short pull back): settings are only written on a real change.
    /// </summary>
    [DefaultExecutionOrder(-100)]   // its LateUpdate first: other mods (Handle With Care's 3D hands) pick on the hanging shape
    internal class BreastTest : MonoBehaviour
    {
        internal static ConfigEntry<bool> CrawlDrop;
        internal static ConfigEntry<KeyCode> ToggleKey;
        private static bool off;   // switched off with the key: the game's own breast physics
        internal static ConfigEntry<float> CrawlGravity, CrawlStiffness, CrawlTilt, CrawlNeckline, CrawlStretch, CrawlGap, PosePush;

        internal const string OwnerKey = "LF.BreastPhysicsOwner", WeightKey = "LF.BreastWeight.";

        private class Saved { public float gravity, falloff, restFalloff, stiff; public Unity.Mathematics.float3 dir; public bool spring, limit; }
        private readonly Dictionary<MagicaCloth, Saved> saved = new Dictionary<MagicaCloth, Saved>();
        private readonly Dictionary<MagicaCloth, (bool drop, float weight)> written = new Dictionary<MagicaCloth, (bool, float)>();

        internal static void Bind(ConfigFile cfg)
        {
            CrawlDrop = cfg.Bind("Breasts", "HangOnAllFours", true, "On all fours (crawling, kneeling poses) her breasts hang toward the ground like drops.");
            CrawlGravity = cfg.Bind("Breasts", "AllFoursGravity", 1.5f, "How strongly they are pulled toward the ground on all fours (gravity multiplier).");
            CrawlStiffness = cfg.Bind("Breasts", "AllFoursStiffness", 0.7f, "How strongly they spring back to their rest shape on all fours (fraction of the original; lower = they hang more).");
            CrawlTilt = cfg.Bind("Breasts", "AllFoursTilt", 0.6f, "On all fours their rest shape itself turns toward the ground (0 = off, 1 = fully down), so the spring back does not pull them up again.");
            CrawlNeckline = cfg.Bind("Breasts", "AllFoursNeckline", 0f, "On all fours they lean toward the neckline opening (toward her head) instead of straight down, as if spilling out where the garment is open (0 = straight down).");
            CrawlStretch = cfg.Bind("Breasts", "AllFoursStretch", 0.2f, "On all fours they stretch a little toward the ground and get narrower – the drop shape (0 = off).");
            ToggleKey = cfg.Bind("Breasts", "ToggleKey", KeyCode.F3, "Switches all these breast physics changes off / on (to compare with the game's own).");
            CrawlGap = cfg.Bind("Breasts", "AllFoursGap", 0f, "On all fours each hangs from its own base, the tips a little apart: a natural gap between them, as with drops (0 = none).");
            PosePush = cfg.Bind("Testing", "BreastPosePush", 0f, "Continuous push toward the ground while she is on all fours (the game bounces them with 150-225 per step; 0 = off).");
            // (owner only in missions: the lobby is Handle With Care's – see Update)
        }

        internal static IEnumerable<MagicaCloth> Breasts()
        {
            if (GiantessManager.Instance == null) yield break;
            foreach (var g in GiantessManager.Instance.giantesses)
            {
                var v = g != null && g.variation != null ? g.variation.currentOutfitVariation : null;
                if (v == null) continue;
                if (v.Breast_L != null) yield return v.Breast_L;
                if (v.Breast_R != null) yield return v.Breast_R;
            }
        }

        private static bool OnAllFours(Giantess g) => g != null && (GateWalk.IsCrawling(g) || (CrawlTest.Active && CrawlTest.Instance != null && CrawlTest.Instance.Target == g));

        /// <summary>The extra weight another mod asks for (0 = none).</summary>
        private static float WeightOf(Giantess g)
        {
            try
            {
                var ch = g != null && g.dialogue != null ? g.dialogue.character.ToString() : null;
                return ch != null && AppDomain.CurrentDomain.GetData(WeightKey + ch) is float f ? Mathf.Max(0f, f) : 0f;
            }
            catch { return 0f; }
        }

        /// <summary>The live extra size another mod gives them ("LF.BreastSize.&lt;character&gt;", 0.27 = 27 % bigger); else from the weight.</summary>
        private static float SizeOf(Giantess g)
        {
            try
            {
                var ch = g != null && g.dialogue != null ? g.dialogue.character.ToString() : null;
                if (ch != null && AppDomain.CurrentDomain.GetData("LF.BreastSize." + ch) is float f) return Mathf.Max(0f, f);
            }
            catch { }
            return Mathf.Pow(1f + WeightOf(g), 1f / 3f) - 1f;
        }

        private float nextCheck;
        private bool? wasLobby;
        private readonly Dictionary<MagicaCloth, float> tilt = new Dictionary<MagicaCloth, float>();
        private readonly Dictionary<Transform, Vector3> baseScale = new Dictionary<Transform, Vector3>();
        private readonly Dictionary<Transform, Vector3> basePos = new Dictionary<Transform, Vector3>();

        /// <summary>
        /// Turns the cloth root bones toward the ground after the animation and before MagicaCloth reads them
        /// (it runs after the script LateUpdates): the rest shape itself hangs, eased in and out over ~0.5 s.
        /// </summary>
        /// <summary>
        /// The bone that turns: the second one of the chain, so the base (modelled for standing gravity, blended into
        /// the chest by the skin weights) stays put and only the lower part hangs; the root itself if the chain is short.
        /// </summary>
        private static Transform Pivot(Transform root) =>
            root.childCount > 0 && root.GetChild(0).childCount > 0 ? root.GetChild(0) : root;

        // all fours and already down: the spine about level and holding still for a moment –
        // not while she kneels down or gets up (the moving rest shape sinks into the body then)
        private readonly Dictionary<Giantess, (float settledFor, Vector3 spine)> pose = new Dictionary<Giantess, (float, Vector3)>();
        private bool Settled(Giantess g) => g != null && pose.TryGetValue(g, out var p) && p.settledFor > 0.5f;

        private void TrackPose()
        {
            if (GiantessManager.Instance == null) return;
            foreach (var g in GiantessManager.Instance.giantesses)
            {
                if (g == null || g.animator == null) continue;
                var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); var neck = g.animator.GetBoneTransform(HumanBodyBones.Neck);
                if (hips == null || neck == null) continue;
                var spine = (neck.position - hips.position).normalized;
                pose.TryGetValue(g, out var p);
                float level = Mathf.Abs(90f - Vector3.Angle(spine, Vector3.up));                 // 0 = spine flat
                float turn = p.spine == Vector3.zero ? 999f : Vector3.Angle(spine, p.spine) / Mathf.Max(1e-4f, Time.deltaTime);
                bool still = OnAllFours(g) && level < 35f && turn < 25f;
                pose[g] = (still ? p.settledFor + Time.deltaTime : 0f, spine);
            }
        }

        private void LateUpdate()
        {
            if (Plugin.InLobby) return;   // missions only
            TrackPose();
            foreach (var c in Breasts())
            {
                if (c == null) continue;
                bool on = !off && CrawlDrop.Value && CrawlTilt.Value > 0f && Settled(c.GetComponentInParent<Giantess>());
                tilt.TryGetValue(c, out var t);
                t = Mathf.MoveTowards(t, on ? 1f : 0f, Time.deltaTime * (on ? 0.7f : 3f));   // in slowly, out fast (she starts getting up)
                tilt[c] = t;
                if (t <= 0f)
                {
                    foreach (var top in c.SerializeData.rootBones)
                        {
                        if (top != null && Pivot(top) is var root && baseScale.TryGetValue(root, out var bs)) { root.localScale = bs; baseScale.Remove(root); }
                        if (top != null && basePos.TryGetValue(top, out var bp)) { top.localPosition = bp; basePos.Remove(top); }
                    }
                    continue;
                }
                float k = Mathf.SmoothStep(0f, 1f, t) * Mathf.Clamp01(CrawlTilt.Value);
                var g = c.GetComponentInParent<Giantess>();
                var target = Vector3.down;
                if (g != null)
                {
                    var head = Vector3.ProjectOnPlane(g.transform.forward, Vector3.up).normalized;   // crawling: forward = toward her head
                    target = (Vector3.down + head * Mathf.Clamp01(CrawlNeckline.Value) * 1.5f).normalized;
                }
                foreach (var top in c.SerializeData.rootBones)
                {
                    if (top == null) continue;
                    var root = Pivot(top);
                    // their parting grows with the swell (Handle With Care, up to +27 % size): none at normal size
                    float swellPart = Mathf.Clamp01(SizeOf(g) / 0.27f);
                    if (root.childCount == 0) continue;
                    var axis = root.GetChild(0).position - root.position;
                    if (axis.sqrMagnitude < 1e-8f) continue;
                    axis.Normalize();
                    var want = target;
                    if (g != null)
                    {
                        // keep them in the neckline: no sideways swing – keep the bone's own sideways lean, a bit apart (they would melt into one)
                        var right = g.transform.right;
                        float side = Vector3.Dot(axis, right);
                        float sign = Mathf.Sign(Vector3.Dot(root.position - g.transform.position, right));
                        want = Vector3.ProjectOnPlane(target, right) + right * (side * 0.7f + sign * Mathf.Max(0f, CrawlGap.Value) * swellPart);
                        want.Normalize();
                    }
                    var full = Quaternion.FromToRotation(axis, want);
                    root.rotation = Quaternion.Slerp(Quaternion.identity, full, k) * root.rotation;
                    // drop shape: longer along the bone toward the tip, a little narrower across
                    if (!baseScale.TryGetValue(root, out var b0)) baseScale[root] = b0 = root.localScale;
                    float st = Mathf.SmoothStep(0f, 1f, t) * Mathf.Max(0f, CrawlStretch.Value);
                    var lp = root.GetChild(0).localPosition;
                    var ax = new Vector3(Mathf.Abs(lp.x), Mathf.Abs(lp.y), Mathf.Abs(lp.z));
                    int main = ax.x >= ax.y && ax.x >= ax.z ? 0 : ax.y >= ax.z ? 1 : 2;
                    var sc = b0;
                    for (int i = 0; i < 3; i++) sc[i] *= i == main ? 1f + st : 1f - 0.6f * st * swellPart;   // narrower across (the tips part) only as much as they have swollen
                    root.localScale = sc;
                }
            }
        }

        private void Update()
        {
            // missions only: in the lobby Handle With Care owns her breast physics (its swell weight)
            bool lobby = Plugin.InLobby;
            if (lobby != wasLobby)
            {
                wasLobby = lobby;
                AppDomain.CurrentDomain.SetData(OwnerKey, lobby ? null : "Manabound");
                saved.Clear(); written.Clear(); tilt.Clear();
            }
            if (lobby) return;
            if (ToggleKey.Value != KeyCode.None && Input.GetKeyDown(ToggleKey.Value))
            {
                off = !off; nextCheck = 0f;
                Plugin.Log.LogInfo("breast physics changes " + (off ? "OFF (game's own)" : "ON"));
            }
            if (PosePush.Value > 0f && CrawlDrop.Value && !off)
                foreach (var c in Breasts())
                    if (OnAllFours(c.GetComponentInParent<Giantess>())) c.AddForce(Vector3.down, PosePush.Value * Time.deltaTime * 60f);
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + 0.25f;
            foreach (var c in Breasts())
            {
                if (c == null) continue;
                var g = c.GetComponentInParent<Giantess>();
                var want = off ? (drop: false, weight: 0f) : (drop: CrawlDrop.Value && Settled(g), weight: WeightOf(g));
                if (written.TryGetValue(c, out var had) && had.drop == want.drop && Mathf.Abs(had.weight - want.weight) < 0.01f) continue;
                if (!written.ContainsKey(c) && !want.drop && want.weight <= 0f) { written[c] = want; continue; }   // untouched: leave the game's own values
                written[c] = want;
                Apply(c, want.drop, want.weight);
            }
        }

        private void Apply(MagicaCloth c, bool drop, float weight)
        {
            var d = c.SerializeData;
            if (!saved.TryGetValue(c, out var s))
            {
                s = new Saved { gravity = d.gravity, falloff = d.gravityFalloff, restFalloff = d.angleRestorationConstraint.gravityFalloff, stiff = d.angleRestorationConstraint.stiffness.value, dir = d.gravityDirection, spring = d.springConstraint.useSpring, limit = d.angleLimitConstraint.useAngleLimit };
                saved[c] = s;
                Plugin.Log.LogInfo($"breast {c.name}: gravity {s.gravity}, falloff {s.falloff}/{s.restFalloff}, stiffness {s.stiff}, limit {s.limit}, spring {s.spring}");
            }
            float w = Mathf.Min(1f, weight);
            // heavier (swell): more gravity, less of the falloff that cancels it near the rest shape, a little softer
            float gravity = s.gravity * (1f + 0.6f * weight);
            float falloff = s.falloff * (1f - 0.5f * w), restFalloff = s.restFalloff * (1f - 0.5f * w);
            float stiff = s.stiff * (1f - 0.25f * w);
            if (drop)
            {
                // on all fours: straight down to the ground, nothing cancelling it, a softer spring back – a drop shape
                gravity = gravity * CrawlGravity.Value + (s.gravity <= 0f ? CrawlGravity.Value : 0f);
                falloff *= 0.5f; restFalloff *= 0.5f;
                stiff *= CrawlStiffness.Value;
            }
            d.gravity = gravity;
            d.gravityDirection = s.dir;   // the tilted rest shape points them; gravity keeps its own direction
            d.gravityFalloff = falloff;
            d.angleRestorationConstraint.gravityFalloff = restFalloff;
            d.angleRestorationConstraint.stiffness.value = Mathf.Max(0.01f, stiff);
            d.springConstraint.useSpring = s.spring;     // kept on: without it they swing out of the cup / into the body
            d.angleLimitConstraint.useAngleLimit = s.limit;
            c.SetParameterChange();
            Plugin.Log.LogInfo($"breast {c.name}: {(drop ? "hanging (all fours)" : "normal")}, weight x{1f + weight:0.00}");
        }
    }
}
