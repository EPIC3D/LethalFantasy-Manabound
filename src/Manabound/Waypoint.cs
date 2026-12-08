using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>Riding on her chest or head: a thrown warp item does not teleport the player but marks a waypoint.
    /// She walks there, idles a few seconds, then wanders as she likes again.</summary>
    internal class Waypoint : MonoBehaviour
    {
        internal static Vector3? Target;
        internal static float IdleUntil;
        private static Giantess g;
        private float nextCheck;

        internal static bool Riding => Carry.State == Carry.Phase.Carrying && (Carry.Where == Mount.Chest || Carry.Where == Mount.Head || Carry.Where == Mount.Shoulder || Carry.Where == Mount.Thigh);
        internal static bool Idling => Time.time < IdleUntil;

        internal static void Set(Vector3 p)
        {
            g = Object.FindObjectOfType<Giantess>();
            if (g == null) return;
            Target = p;
            IdleUntil = 0f;
            GateWalk.PathTo(g, p);
            ShowMarker(p, Mathf.Max(1f, g.scale * 30f * 0.15f));
            Plugin.Log.LogInfo($"waypoint set {Vector3.Distance(g.GetPosition(), p):0.0} m away");
        }

        internal static void Reset() { if (Target != null) { GateWalk.Goal = null; GateWalk.ComeHere = false; } Target = null; IdleUntil = 0f; HideMarker(); }

        internal static BepInEx.Configuration.ConfigEntry<KeyCode> Key;
        private static GameObject marker;

        /// <summary>Riding her chest or head: the key marks the ground where you look (no item needed).</summary>
        private static void Aim()
        {
            if (!Riding || Key == null || !Input.GetKeyDown(Key.Value) || Camera.main == null) return;
            var c = Camera.main.transform;
            var hits = Physics.RaycastAll(c.position, c.forward, 2000f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; Vector3? at = null;
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<Giantess>() != null || h.collider.GetComponentInParent<PlayerDriver>() != null) continue;   // not her, not you
                if (h.distance < best) { best = h.distance; at = h.point; }
            }
            if (at == null) { Plugin.Log.LogInfo("waypoint: nothing hit where you look"); return; }
            Set(at.Value);
        }

        private static void ShowMarker(Vector3 p, float size)
        {
            if (marker == null)
            {
                marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(marker.GetComponent<Collider>());
                var r = marker.GetComponent<Renderer>();
                r.material = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.4f, 0.9f, 1f, 0.55f) };
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Object.DontDestroyOnLoad(marker);
            }
            marker.transform.localScale = new Vector3(size * 0.15f, size, size * 0.15f);
            marker.transform.position = p + Vector3.up * size;
            marker.SetActive(true);
        }

        private static void HideMarker() { if (marker != null) marker.SetActive(false); }

        private void Update()
        {
            Aim();
            if (marker != null && marker.activeSelf && Target == null) HideMarker();
            if (Target == null || Time.time < nextCheck) return;
            nextCheck = Time.time + 0.5f;
            if (g == null || !Carry.Active) { Reset(); return; }
            Vector3 d = Target.Value - g.GetPosition(); d.y = 0f;
            if (d.magnitude < Mathf.Max(2f, g.scale * 3f))
            {
                Target = null; GateWalk.Goal = null; GateWalk.ComeHere = false;
                IdleUntil = Time.time + Plugin.WaypointIdle.Value;
                var ai = g.aiLogic;
                if (ai != null && ai.currentBehaviour == g.gtsBehWalkingScript) g.gtsBehWalkingScript.State(GiantessBehaviourStompWalking.BehaviourState.Finished);
                Plugin.Log.LogInfo("waypoint reached, idling");
                return;
            }
            // something else got picked (casual walk etc.): send her again
            var cur = g.aiLogic != null ? g.aiLogic.currentBehaviour : null;
            if (cur != null && cur != g.gtsBehWalkingScript && !(cur is GiantessBehaviourCasualWalking) && !GateWalk.IsCrawling(g)) GateWalk.PathTo(g, Target.Value);
        }
    }

    [HarmonyPatch(typeof(Warp), "OnCollisionEnter")]
    internal static class WaypointWarp
    {
        [HarmonyPrefix]
        private static bool Prefix(Warp __instance, Collision collision)
        {
            if (!__instance.active || collision.contactCount <= 0 || !Waypoint.Riding) return true;
            var c = collision.GetContact(0);
            if (c.otherCollider.gameObject.layer == 13) return true;   // the game's own bounce case
            Waypoint.Set(c.point);
            Traverse.Create(__instance).Method("Deactivate", true).GetValue();
            return false;   // no teleport
        }
    }
}
