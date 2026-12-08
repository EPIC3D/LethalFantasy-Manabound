using System.Collections.Generic;
using BepInEx.Configuration;
using MagicaCloth2;
using UnityEngine;

namespace Manabound
{
    /// <summary>Breast physics (MagicaCloth Breast_L/R of the current outfit) tests:
    /// - Minus: switch off what limits them (cloth colliders, backstop, max distance) to see what makes the "push-up" dent;
    /// - while she crawls or holds a pose (lying, all fours...), their gravity is raised so they hang towards the ground.</summary>
    internal class BreastTest : MonoBehaviour
    {
        internal static ConfigEntry<KeyCode> FreeKey;
        internal static ConfigEntry<float> PoseGravity, PosePush, PoseStiffness;

        private class Saved { public float gravity, falloff, restFalloff, stiff; public Unity.Mathematics.float3 dir; public ColliderCollisionConstraint.Mode mode; public bool backstop, maxDist, spring, restore, limit; }
        private readonly Dictionary<MagicaCloth, Saved> saved = new Dictionary<MagicaCloth, Saved>();
        private bool free, heavy;
        private float refresh;

        private static Vector3 ChestForward(Giantess g)
        {
            var a = g.animator;
            var l = a.GetBoneTransform(HumanBodyBones.LeftUpperArm); var r = a.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var hips = a.GetBoneTransform(HumanBodyBones.Hips); var neck = a.GetBoneTransform(HumanBodyBones.Neck);
            if (l == null || r == null || hips == null || neck == null) return Vector3.down;
            return Vector3.Cross(r.position - l.position, neck.position - hips.position).normalized;
        }

        internal static void Bind(ConfigFile cfg)
        {
            PoseStiffness = cfg.Bind("Testing", "BreastPoseStiffness", 1f, "How strongly they spring back to their rest shape during a pose (fraction of the original; lower = they hang more).");
            PosePush = cfg.Bind("Testing", "BreastPosePush", 0f, "Continuous push out of her chest while she crawls or holds a pose (the game bounces them with 150-225 per step; 0 = off).");
            PoseGravity = cfg.Bind("Testing", "BreastPoseGravity", 1f, "Breast pull out of her chest (forward of the body) while she crawls or holds a pose, as a gravity multiplier (1 = off).");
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

        private void Update()
        {
            var g = GiantessManager.GetFirstGiantess;
            bool h = PoseGravity.Value != 1f && (CrawlTest.Active || (g != null && GateWalk.IsCrawling(g)));
            // the gravity settings alone did not show: push them like the game's step bounce does, every frame
            if (h && PosePush.Value > 0f)
                foreach (var c in Breasts())
                {
                    var gg = c.GetComponentInParent<Giantess>();
                    if (gg != null) c.AddForce(ChestForward(gg), PosePush.Value * Time.deltaTime * 60f);
                }
            // only on change: SetParameterChange seems to restart their simulation (the 0.5 s pull back)
            if (h != heavy) { heavy = h; Apply(); }
        }

        private bool probed;
        /// <summary>Once: which cloth simulations she has, and which bones her top is skinned to (does it use the breast bones?).</summary>
        private static void ProbeClothes()
        {
            var g = GiantessManager.GetFirstGiantess;
            if (g == null) return;
            foreach (var mc in g.GetComponentsInChildren<MagicaCloth>(true))
                Plugin.Log.LogInfo($"cloth sim: {mc.name} type {mc.SerializeData.clothType} roots [{string.Join(",", mc.SerializeData.rootBones.ConvertAll(t => t != null ? t.name : "-"))}]"
                    + $" mesh [{string.Join(",", mc.SerializeData.sourceRenderers.ConvertAll(r => r != null ? r.name : "-"))}]");
            var v = g.variation != null ? g.variation.currentOutfitVariation : null;
            var breastRoots = new System.Collections.Generic.HashSet<Transform>();
            if (v != null) foreach (var c in new[] { v.Breast_L, v.Breast_R }) if (c != null) foreach (var t in c.SerializeData.rootBones) if (t != null) foreach (var x in t.GetComponentsInChildren<Transform>()) breastRoots.Add(x);
            foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.enabled) continue;
                int n = 0; foreach (var b in r.bones) if (b != null && breastRoots.Contains(b)) n++;
                Plugin.Log.LogInfo($"skin {r.name}: {r.bones.Length} bones, {n} of them breast bones");
            }
        }

        private void Apply()
        {
            if (!probed) { probed = true; try { ProbeClothes(); } catch (System.Exception e) { Plugin.Log.LogWarning("cloth probe: " + e.Message); } }
            foreach (var c in Breasts())
            {
                var d = c.SerializeData;
                if (!saved.TryGetValue(c, out var s))
                {
                    s = new Saved { gravity = d.gravity, falloff = d.gravityFalloff, restFalloff = d.angleRestorationConstraint.gravityFalloff, stiff = d.angleRestorationConstraint.stiffness.value, dir = d.gravityDirection, mode = d.colliderCollisionConstraint.mode, backstop = d.motionConstraint.useBackstop, maxDist = d.motionConstraint.useMaxDistance, spring = d.springConstraint.useSpring, restore = d.angleRestorationConstraint.useAngleRestoration, limit = d.angleLimitConstraint.useAngleLimit };
                    saved[c] = s;
                    Plugin.Log.LogInfo($"breast {c.name}: gravity {s.gravity}, colliders {s.mode} ({d.colliderCollisionConstraint.colliderList.Count}), backstop {s.backstop}, maxDistance {s.maxDist}, restoration {s.restore}/{s.stiff} limit {s.limit} spring {s.spring}");
                }
                d.gravity = heavy ? s.gravity * PoseGravity.Value + (s.gravity <= 0f ? PoseGravity.Value : 0f) : s.gravity;
                // pull out of her chest ("forward" of the body): towards the ground on all fours, upwards lying on her back
                var g = c.GetComponentInParent<Giantess>();
                Vector3 fwd = g != null ? ChestForward(g) : Vector3.down;
                d.gravityDirection = heavy ? new Unity.Mathematics.float3(fwd.x, fwd.y, fwd.z) : s.dir;
                // the rest pose must not cancel the pull (falloff), and a softer return so it shows
                d.gravityFalloff = heavy ? 0f : s.falloff;
                d.angleRestorationConstraint.gravityFalloff = heavy ? 0f : s.restFalloff;
                d.angleRestorationConstraint.stiffness.value = heavy ? s.stiff * PoseStiffness.Value : s.stiff;
                d.springConstraint.useSpring = heavy ? false : s.spring;
                // stiffness 0 = no pull back to the rest shape at all; the angle limit would stop them early
                if (PoseStiffness.Value <= 0f) d.angleRestorationConstraint.useAngleRestoration = !heavy && s.restore;
                d.angleLimitConstraint.useAngleLimit = !heavy && s.limit;   // the spring pulls them back to the bone too
                d.colliderCollisionConstraint.mode = free ? ColliderCollisionConstraint.Mode.None : s.mode;
                d.motionConstraint.useBackstop = !free && s.backstop;
                d.motionConstraint.useMaxDistance = !free && s.maxDist;
                c.SetParameterChange();
            }
        }
    }
}
