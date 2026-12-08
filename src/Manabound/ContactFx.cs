using UnityEngine;

namespace Manabound
{
    /// <summary>Gives our played clips weight in the world: when a foot, knee, hand or her hips comes down onto
    /// the ground, the game's impact sound plays there and the camera shakes (falloff like her own footsteps).</summary>
    internal class ContactFx
    {
        private static readonly (HumanBodyBones bone, HumanBodyBones sfx, float weight, SoundType sound)[] Parts =
        {
            (HumanBodyBones.LeftFoot, HumanBodyBones.LeftFoot, 1f, SoundType.GiantessStep),
            (HumanBodyBones.RightFoot, HumanBodyBones.RightFoot, 1f, SoundType.GiantessStep),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 1.3f, SoundType.GiantessHand),   // knee
            (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 1.3f, SoundType.GiantessHand),
            (HumanBodyBones.LeftHand, HumanBodyBones.LeftHand, 0.7f, SoundType.GiantessHand),
            (HumanBodyBones.RightHand, HumanBodyBones.RightHand, 0.7f, SoundType.GiantessHand),
            (HumanBodyBones.Hips, HumanBodyBones.LeftFoot, 1.8f, SoundType.GiantessStep),
        };

        private readonly Giantess g;
        private readonly bool[] down = new bool[Parts.Length];
        private readonly float[] lastY = new float[Parts.Length];
        private bool primed;

        internal ContactFx(Giantess giantess) { g = giantess; }

        internal void Update()
        {
            if (g == null || g.animator == null) return;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            if (head == null || hips == null) return;
            float u = Vector3.Distance(head.position, hips.position);   // her size in world units
            int mask = g.giantessIK != null ? (int)g.giantessIK.floorLayerMask : ~0;
            for (int i = 0; i < Parts.Length; i++)
            {
                var t = g.animator.GetBoneTransform(Parts[i].bone);
                if (t == null) continue;
                float h = Physics.Raycast(t.position + Vector3.up * u, Vector3.down, out var hit, u * 3f, mask) ? t.position.y - hit.point.y : 99f;
                // the knee bone sits inside the leg, the hips bone inside the body: allow more height for them
                float touch = (Parts[i].bone == HumanBodyBones.Hips ? 0.35f : Parts[i].bone.ToString().Contains("LowerLeg") ? 0.12f : 0.06f) * u;
                bool isDown = h < touch;
                float vy = (t.position.y - lastY[i]) / Mathf.Max(Time.deltaTime, 1e-4f);
                lastY[i] = t.position.y;
                if (primed && isDown && !down[i] && vy < -0.05f * u) Impact(i, t.position, Mathf.Clamp01(-vy / (1.5f * u)));
                if (isDown) down[i] = true;
                else if (h > touch * 1.6f)
                {
                    if (down[i] && primed) { var arm = ArmatureOf(Parts[i].bone); if (arm != null) arm.raiseFootEvent = Armature.RaiseEvent.Normal; }
                    down[i] = false;
                }
            }
            primed = true;
        }

        /// <summary>The game's own step pipeline (dust prefab, sound, shake, terrain paint, destruction, wind)
        /// exists for feet and hands: their Armature handles a step flagged here in its next PostLateUpdate.</summary>
        private Armature ArmatureOf(HumanBodyBones b)
        {
            var ik = g.giantessIK;
            if (ik == null) return null;
            switch (b)
            {
                case HumanBodyBones.LeftFoot: return ik.leftFootIK.armature;
                case HumanBodyBones.RightFoot: return ik.rightFootIK.armature;
                case HumanBodyBones.LeftHand: return ik.leftHandIK.armature;
                case HumanBodyBones.RightHand: return ik.rightHandIK.armature;
                default: return null;
            }
        }

        private void Impact(int i, Vector3 pos, float speed)
        {
            var p = Parts[i];
            var arm = ArmatureOf(p.bone);
            if (arm != null)
            {
                arm.stepFootEvent = speed > 0.35f ? Armature.StepEvent.Step : Armature.StepEvent.Light;
                return;
            }
            float vol = Mathf.Clamp(0.3f + speed, 0.3f, 1f) * Mathf.Min(p.weight, 1f);
            try { g.sfxManager.GetSFX(p.sfx).PlaySFX(p.sound, vol); } catch { }
            if (PlayerDriver.LocalPlayer == null) return;
            float s = g.scale;
            float dist = Vector3.Distance(PlayerDriver.GetPlayerPosition(), pos);
            float far = Mathf.InverseLerp(8f * s * 3f, 36f * s * 3f, dist);   // same falloff shape as her footsteps
            float amount = 0.25f * (1f - far) * p.weight * (0.5f + speed);
            if (amount > 0.01f) CameraShake.Shake(Mathf.Lerp(Mathf.Clamp(0.475f + s * 0.025f, 0.5f, 1.25f), 0.25f, far), amount);
        }
    }
}
