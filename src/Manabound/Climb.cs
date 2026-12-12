using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Climb anything solid all the way up: facing a surface press E to grab it, W/S up/down, A/D sideways,
    /// R to let go. Where it ends at the top you pull yourself over it (the game's ledge grab). You hang on to what you
    /// grabbed: when it moves (Akipo), you move with it.
    /// Akipo's body capsules are solid while you are near her, so you can climb up her legs and body.</summary>
    internal class Climb : MonoBehaviour
    {
        private static ConfigEntry<bool> enabled;
        private static ConfigEntry<KeyCode> key, release;
        private Transform anchor; private Vector3 anchorLocal;
        private static ConfigEntry<float> speed, reach;
        internal static bool Active;
        private Vector3 normal;

        internal static void Bind(ConfigFile cfg)
        {
            enabled = cfg.Bind("Climb", "FreeClimb", false, "Our own free climbing of any solid surface with E / R (off: the game's foot grab is used, see WholeBodyGrab).");
            key = cfg.Bind("Climb", "GrabKey", KeyCode.E, "Grab the surface in front of you.");
            release = cfg.Bind("Climb", "ReleaseKey", KeyCode.R, "Let go.");
            speed = cfg.Bind("Climb", "Speed", 2.5f, "Climbing speed (m/s at normal player size).");
            reach = cfg.Bind("Climb", "Reach", 0.8f, "How close the surface must be in front of you (m at normal player size).");
        }

        /// <summary>The player is near Akipo: her body capsules are solid then.</summary>
        internal static bool NearHer(Giantess g)
        {
            if (!enabled.Value || g == null || PlayerDriver.LocalPlayer == null) return false;
            float h = Mathf.Max(2f, Carry.HeadHeight(g));
            return Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.transform.position) < h * 0.8f;
        }

        private static bool Cast(PlayerDriver p, Vector3 from, Vector3 dir, float dist, out RaycastHit hit)
        {
            hit = default; float best = float.MaxValue;
            foreach (var h in Physics.RaycastAll(from, dir, dist, ~0, QueryTriggerInteraction.Ignore))
                if (h.distance < best && !h.collider.transform.IsChildOf(p.transform)) { best = h.distance; hit = h; }
            return best < float.MaxValue;
        }

        private void LateUpdate()
        {
            var p = PlayerDriver.LocalPlayer;
            var cam = Camera.main;
            if (!enabled.Value || Plugin.InLobby || p == null || cam == null || p.killed || p.ledgeGrabbed || Carry.Active || p.controller == null) { Active = false; return; }
            float s = Mathf.Max(0.05f, p.playerScale.GetModifiedValue);
            Vector3 feet = PlayerDriver.GetPlayerPosition(), eye = cam.transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            float eyeH = Mathf.Max(0.3f * s, eye.y - feet.y);
            Vector3 chest = feet + Vector3.up * eyeH * 0.6f;
            Vector3 into = Active ? -normal : fwd;
            bool wall = Cast(p, chest, into, reach.Value * s, out var hit);
            bool pushUp = Input.GetKey(KeyCode.W);

            if (!Active)
            {
                if (!Input.GetKeyDown(key.Value) || !wall || Vector3.Angle(hit.normal, Vector3.up) < 50f) return;   // nothing (or a floor) in front
                Active = true; normal = hit.normal;
                anchor = hit.collider.transform; anchorLocal = anchor.InverseTransformPoint(feet);
                Plugin.Log.LogInfo("climb: grabbed " + hit.collider.name);
                return;
            }
            if (Input.GetKeyDown(release.Value)) { Active = false; Plugin.Log.LogInfo("climb: let go"); return; }
            // hang on to what was grabbed: if it moved (Akipo walking, breathing), move along
            if (anchor != null) { feet = anchor.TransformPoint(anchorLocal); chest = feet + Vector3.up * eyeH * 0.6f; eye = feet + Vector3.up * eyeH; }
            wall = Cast(p, chest, -normal, reach.Value * s * 1.5f, out hit);
            if (!wall)
            {
                // nothing in front of the chest any more: over the top, or off the side
                Active = false;
                Vector3 over = eye + Vector3.up * 0.5f * s - normal * reach.Value * s;
                if (pushUp && Cast(p, over, Vector3.down, eyeH * 1.5f + s, out var top) && Vector3.Angle(top.normal, Vector3.up) < 50f)
                {
                    p.LedgeGrab(top.point + Vector3.up * 0.05f * s, -normal);
                    Plugin.Log.LogInfo("climb: over the top");
                }
                else Plugin.Log.LogInfo("climb: lost the surface");
                return;
            }
            normal = Vector3.Lerp(normal, hit.normal, 0.3f).normalized;
            // up the surface (along its slope), sideways with A/D, held at arm's length from it
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
            Vector3 side = Vector3.Cross(normal, up).normalized;
            float lr = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            float ud = pushUp ? 1f : Input.GetKey(KeyCode.S) ? -1f : 0f;
            Vector3 move = (up * ud - side * lr * 0.7f) * speed.Value * s * Time.deltaTime;
            Vector3 keep = (hit.point + normal * 0.35f * s) - chest;   // stay close to the surface
            keep = Vector3.Project(keep, normal);
            p.controller.m_Velocity = Vector3.zero;
            Vector3 to = feet + move + keep * 0.5f;
            p.Warp(to);
            if (hit.collider.transform != anchor) anchor = hit.collider.transform;   // moved onto another part (shin -> thigh)
            anchorLocal = anchor.InverseTransformPoint(to);
        }
    }
}
