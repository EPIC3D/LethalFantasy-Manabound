using System.Collections.Generic;
using UnityEngine;

namespace Manabound
{
    /// <summary>Our clips were made on flat ground. While one plays, her model is moved up/down (after the animation,
    /// every frame) so that her lowest contact point - sole, knee, hand or seat - rests on the terrain below it.</summary>
    internal class GroundAlign : MonoBehaviour
    {
        private class Entry { public Animator a; public Giantess g; public Vector3 baseLocal; public float off; public float weight; }
        private static readonly Dictionary<Animator, Entry> active = new Dictionary<Animator, Entry>();

        // bone, and how far that bone sits above the ground when that body part touches it (fraction of hips-to-head)
        private static readonly (HumanBodyBones bone, float pad)[] Points =
        {
            (HumanBodyBones.LeftToes, 0.03f), (HumanBodyBones.RightToes, 0.03f),
            (HumanBodyBones.LeftFoot, 0.10f), (HumanBodyBones.RightFoot, 0.10f),
            (HumanBodyBones.LeftLowerLeg, 0.07f), (HumanBodyBones.RightLowerLeg, 0.07f),
            (HumanBodyBones.LeftHand, 0.04f), (HumanBodyBones.RightHand, 0.04f),
            (HumanBodyBones.Hips, 0.22f),
            // lying: back/belly, chest, head, shoulders, thighs (bone sits ~ the body's half thickness above the ground)
            (HumanBodyBones.Spine, 0.16f), (HumanBodyBones.Chest, 0.17f), (HumanBodyBones.UpperChest, 0.17f), (HumanBodyBones.Head, 0.12f),
            (HumanBodyBones.LeftUpperArm, 0.06f), (HumanBodyBones.RightUpperArm, 0.06f), (HumanBodyBones.LeftLowerArm, 0.05f), (HumanBodyBones.RightLowerArm, 0.05f),
            (HumanBodyBones.LeftUpperLeg, 0.10f), (HumanBodyBones.RightUpperLeg, 0.10f),
        };

        internal static void Set(Animator a, float weight)
        {
            if (a == null) return;
            if (!active.TryGetValue(a, out var e))
            {
                if (weight <= 0f) return;
                e = new Entry { a = a, g = a.GetComponentInParent<Giantess>(), baseLocal = a.transform.localPosition };
                // the game's hip offset at this moment is kept as the base; far off (her feet were still planted where she
                // spawned, then she was moved) it would hold her model metres away from her root
                float size = e.g != null ? e.g.scale * 30f : 0f;
                if (e.g != null && Mathf.Abs(e.baseLocal.y) * e.g.scale > 0.15f * size) { Plugin.Log.LogInfo($"pose: {e.g.name} model was {e.baseLocal.y * e.g.scale:0.00} m off her root, reset"); ResetHips(e.g); e.baseLocal.y = 0f; }
                active[a] = e;
            }
            e.weight = weight;
        }

        /// <summary>Her model back onto her root (the game's hip offset, smoothed, starts again from zero).</summary>
        internal static void ResetHips(Giantess g)
        {
            var ik = g != null ? g.giantessIK : null;
            if (ik == null) return;
            ik.hipOffset?.Set(0f);
            ik.ResetHipOffset(0f);
        }

        internal static void Clear() { foreach (var e in active.Values) if (e.a != null) e.a.transform.localPosition = e.baseLocal; active.Clear(); }

        private void LateUpdate()
        {
            if (active.Count == 0) return;
            List<Animator> done = null;
            foreach (var e in active.Values)
            {
                if (e.a == null || e.g == null) { (done ??= new List<Animator>()).Add(e.a); continue; }   // Unity-null: she is gone
                var head = e.a.GetBoneTransform(HumanBodyBones.Head);
                var hips = e.a.GetBoneTransform(HumanBodyBones.Hips);
                if (head == null || hips == null) continue;
                float u = Vector3.Distance(head.position, hips.position);
                int mask = e.g.giantessIK != null ? (int)e.g.giantessIK.floorLayerMask : ~0;
                float lowest = float.MaxValue;
                foreach (var (bone, pad) in Points)
                {
                    var t = e.a.GetBoneTransform(bone);
                    if (t == null) continue;
                    if (!Physics.Raycast(t.position + Vector3.up * u * 2f, Vector3.down, out var hit, u * 6f, mask)) continue;
                    float floorY = float.IsNaN(IndoorFloor.FloorOf(e.g)) ? hit.point.y : Mathf.Max(hit.point.y, IndoorFloor.FloorOf(e.g));   // indoors: the floor, not the terrain under it
                    lowest = Mathf.Min(lowest, t.position.y - floorY - pad * u);
                }
                float target = e.weight > 0f && lowest < float.MaxValue ? Mathf.Clamp(e.off - lowest, -0.6f * u, 0.6f * u) * e.weight : 0f;
                e.off = Mathf.MoveTowards(e.off, target, u * 1.5f * Time.deltaTime);
                var parent = e.a.transform.parent;
                Vector3 up = parent != null ? parent.InverseTransformDirection(Vector3.up) : Vector3.up;
                e.a.transform.localPosition = e.baseLocal + up * (e.off / (parent != null ? parent.lossyScale.y : 1f));
                if (e.weight <= 0f && Mathf.Abs(e.off) < 1e-3f) { e.a.transform.localPosition = e.baseLocal; (done ??= new List<Animator>()).Add(e.a); }
            }
            if (done != null) foreach (var a in done) if ((object)a != null) active.Remove(a);   // destroyed animators too
        }
    }
}
