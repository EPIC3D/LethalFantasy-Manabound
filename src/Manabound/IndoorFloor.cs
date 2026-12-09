using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>The game puts her feet on the ground layer only (terrain), so indoors she sinks through the wooden floor.
    /// Under a roof: stand on the lowest flat surface above the terrain instead.</summary>
    [HarmonyPatch]
    internal static class IndoorFloor
    {
        private static readonly AccessTools.FieldRef<Giantess, float> target = AccessTools.FieldRefAccess<Giantess, float>("yOffsetTarget");
        private static readonly AccessTools.FieldRef<Giantess, float> vel = AccessTools.FieldRefAccess<Giantess, float>("yOffsetVelocity");
        private static readonly System.Reflection.MethodInfo yOff = AccessTools.Method(typeof(Giantess), "GetYOffset");

        [HarmonyPatch(typeof(Giantess), "UpdateYPosition"), HarmonyPostfix]
        private static void Smooth(Giantess __instance) => Lift(__instance);

        [HarmonyPatch(typeof(Giantess), nameof(Giantess.ForceUpdateYOffset)), HarmonyPostfix]
        private static void Force(Giantess __instance) => Lift(__instance);

        private static bool warned = true;
        internal static float Current = float.NaN;   // her indoor floor height, NaN outdoors

        /// <summary>Her foot IK finds the floor with a ray from 40 m above on the ground layer only (terrain under the house):
        /// indoors the feet (and with them her hips) are pulled down through the floor. Put them on the floor instead.</summary>
        [HarmonyPatch(typeof(FootType), nameof(FootType.GetFloorPosition)), HarmonyPostfix]
        private static void FootFloor(FootType __instance, Vector3 position, ref Vector3 __result)
        {
            // kneeling / crawling: a heel hanging over a steep bank found its top and lifted her whole body; stay on her own ground
            if (CrawlTest.Active && !PlayerLift.Active)
            {
                var g = __instance != null ? __instance.GetComponentInParent<Giantess>() : null;
                if (g != null && g.scale * 30f < 90f && __result.y > g.transform.position.y + g.scale * 30f * 0.05f) __result.y = g.transform.position.y;
            }
            if (float.IsNaN(Current) || Plugin.InLobby || PlayerLift.Active || __result.y >= Current - 0.02f) return;
            if (itemLayers < 0) itemLayers = LayerMask.GetMask("Item", "ItemColliders");
            float top = Current + 1f;
            foreach (var h in Physics.RaycastAll(new Vector3(position.x, top, position.z), Vector3.down, top - __result.y + 0.05f, ~itemLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.normal.y < 0.7f || h.point.y <= __result.y + 0.02f || h.collider.GetComponentInParent<Giantess>() != null) continue;
                if (h.collider.GetComponentInParent<CharacterController>() != null) continue;
                if (h.point.y > __result.y) __result = h.point;   // the highest flat surface (the floor) within 1 m above hers
            }
        }
        private static int itemLayers = -1;

        /// <summary>The highest flat surface under her hips that is not furniture or an item; NaN if none above the ground.</summary>
        internal static float Floor(Giantess g, float ground)
        {
            if (itemLayers < 0) itemLayers = LayerMask.GetMask("Item", "ItemColliders");
            var hips = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            Vector3 p = g.transform.position;
            float top = Mathf.Max(Mathf.Max(ground + 0.5f, p.y + 0.15f), hips != null ? hips.position.y : 0f);   // sitting (heels) her hips can be below the floor she is on
            float best = float.NaN;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, top, p.z), Vector3.down, top - ground + 0.1f, ~itemLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.normal.y < 0.7f || h.point.y < ground - 0.05f || h.collider.GetComponentInParent<Giantess>() != null) continue;
                if (h.collider.GetComponentInParent<CharacterController>() != null) continue;
                if (float.IsNaN(best) || h.point.y > best) best = h.point.y;
            }
            return best;
        }

        /// <summary>The highest flat surface (not furniture, items, her or the player) between from and ground at pos; NaN if none.</summary>
        internal static float FloorAt(Vector3 pos, float from, float ground)
        {
            if (itemLayers < 0) itemLayers = LayerMask.GetMask("Item", "ItemColliders");
            float best = float.NaN;
            if (from <= ground) return best;
            foreach (var h in Physics.RaycastAll(new Vector3(pos.x, from, pos.z), Vector3.down, from - ground + 0.1f, ~itemLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.normal.y < 0.7f || h.point.y < ground - 0.05f || h.collider.GetComponentInParent<Giantess>() != null) continue;
                if (h.collider.GetComponentInParent<CharacterController>() != null || h.collider.GetComponentInParent<PlayerDriver>() != null) continue;
                if (float.IsNaN(best) || h.point.y > best) best = h.point.y;
            }
            return best;
        }

        private static void Lift(Giantess g)
        {
            if (Plugin.InLobby || PlayerLift.Active) { Current = float.NaN; return; }
            Vector3 p = g.transform.position;
            if (!Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, float.MaxValue, 4096, QueryTriggerInteraction.Collide)) { Current = float.NaN; return; }   // not under a roof
            float off = ((Vector3)yOff.Invoke(g, null)).y;
            float ground = target(g) + off;
            float floor = Floor(g, ground);
            if (float.IsNaN(floor)) { Current = float.NaN; if (!warned) { warned = true; Plugin.Log.LogInfo($"indoors: no floor found above the ground ({ground:0.00})"); } return; }
            if (warned || Time.frameCount % 600 == 0) { warned = false; Plugin.Log.LogInfo($"indoors: floor {floor:0.00} ({floor - ground:0.00} m above the ground)"); }
            Current = floor;
            target(g) = floor - off;
            if (p.y < target(g)) { p.y = target(g); g.transform.position = p; vel(g) = 0f; }   // no built-up fall from fighting the game's smoothing
        }
    }
}
