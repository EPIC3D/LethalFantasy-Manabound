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

        /// <summary>The game's height offset for her shoes (m): her root rests this much below the ground.</summary>
        internal static float YOff(Giantess g) => ((Vector3)yOff.Invoke(g, null)).y;

        private static bool warned = true;
        // each one's indoor floor height, NaN outdoors (one shared value let the twin outside erase the floor of the one inside)
        private static readonly System.Collections.Generic.Dictionary<Giantess, float> floors = new System.Collections.Generic.Dictionary<Giantess, float>();
        internal static float FloorOf(Giantess g) => g != null && floors.TryGetValue(g, out float f) ? f : float.NaN;
        internal static void SetFloor(Giantess g, float f)
        {
            if (g == null) return;
            if (float.IsNaN(f)) { floors.Remove(g); placed.Remove(g); } else floors[g] = f;
        }
        internal static void ResetState() { floors.Clear(); placed.Clear(); }

        // put down on something solid without a roof (a shrink house with its roof off, a leyline): where; she stays on it until she leaves the spot
        private static readonly System.Collections.Generic.Dictionary<Giantess, Vector3> placed = new System.Collections.Generic.Dictionary<Giantess, Vector3>();
        internal static void Place(Giantess g, Vector3 pos) { SetFloor(g, pos.y); placed[g] = pos; }
        private static bool Placed(Giantess g, Vector3 p) => placed.TryGetValue(g, out var at) && new Vector2(p.x - at.x, p.z - at.z).magnitude < 1f;

        /// <summary>She is in a house: the game's own roof test, or she shrank with you (the big one takes the roof off the shrink house
        /// to look in; without it she was put on the terrain under the floor).</summary>
        internal static bool Inside(Giantess g, Vector3 p) => ShrinkAlong.Tiny(g) || Physics.Raycast(p + Vector3.up * 0.3f, Vector3.up, float.MaxValue, 4096, QueryTriggerInteraction.Collide);

        /// <summary>Her foot IK finds the floor with a ray from 40 m above on the ground layer only (terrain under the house):
        /// indoors the feet (and with them her hips) are pulled down through the floor. Put them on the floor instead.</summary>
        [HarmonyPatch(typeof(FootType), nameof(FootType.GetFloorPosition)), HarmonyPostfix]
        private static void FootFloor(FootType __instance, Vector3 position, ref Vector3 __result)
        {
            // kneeling / crawling: a heel hanging over a steep bank found its top and lifted her whole body; stay on her own ground
            if (CrawlTest.Active && !PlayerLift.Active && CrawlTest.Instance != null)
            {
                var g = __instance != null ? __instance.GetComponentInParent<Giantess>() : null;
                if (g != null && g == CrawlTest.Instance.Target && g.scale * 30f < 90f && __result.y > g.transform.position.y + g.scale * 30f * 0.05f) __result.y = g.transform.position.y;
            }
            if (floors.Count == 0 || Plugin.InLobby) return;
            var who = Killer.OwnerOf(__instance);
            float Current = FloorOf(who);
            if (float.IsNaN(Current) || PlayerLift.Holds(who) || __result.y >= Current - (ShrinkAlong.Tiny(who) ? 0.002f : 0.02f) || BigOfDuo(who)) return;
            if (itemLayers < 0) itemLayers = LayerMask.GetMask("Item", "ItemColliders");
            float top = Current + (ShrinkAlong.Tiny(who) ? 0.05f : 1f), eps = ShrinkAlong.Tiny(who) ? 0.002f : 0.02f;
            foreach (var h in Physics.RaycastAll(new Vector3(position.x, top, position.z), Vector3.down, top - __result.y + 0.05f, ~itemLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.normal.y < 0.7f || h.point.y <= __result.y + eps || Hers(h.collider)) continue;
                if (h.collider.GetComponentInParent<CharacterController>() != null) continue;
                if (h.point.y > __result.y) __result = h.point;   // the highest flat surface (the floor) within 1 m above hers
            }
        }
        private static int itemLayers = -1;

        /// <summary>Part of a giantess, our own body capsules (TestAids, not under her in the scene) included: never a floor. Tiny and sitting
        /// she took her own seat for the floor, was put on top of it, and so rose through the roof without end.</summary>
        private static bool Hers(Collider c) => TestAids.Capsules.Contains(c) || c.GetComponentInParent<Giantess>() != null;

        /// <summary>The highest flat surface under her hips that is not furniture or an item; NaN if none above the ground.</summary>
        internal static float Floor(Giantess g, float ground)
        {
            if (itemLayers < 0) itemLayers = LayerMask.GetMask("Item", "ItemColliders");
            var hips = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            Vector3 p = g.transform.position;
            bool tiny = ShrinkAlong.Tiny(g); float up = tiny ? 0.05f : 0.15f;
            float top = Mathf.Max(Mathf.Max(ground + (tiny ? 0.05f : 0.5f), p.y + up), hips != null ? hips.position.y : 0f);   // sitting (heels) her hips can be below the floor she is on
            float known = FloorOf(g);   // sunk a little: still look from above the floor she was on
            if (!float.IsNaN(known) && known - p.y < 1.5f) top = Mathf.Max(top, known + up);
            float best = float.NaN;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, top, p.z), Vector3.down, top - ground + 0.1f, ~itemLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.normal.y < 0.7f || h.point.y < ground - 0.05f || Hers(h.collider)) continue;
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
                if (h.normal.y < 0.7f || h.point.y < ground - 0.05f || Hers(h.collider)) continue;
                if (h.collider.GetComponentInParent<CharacterController>() != null || h.collider.GetComponentInParent<PlayerDriver>() != null) continue;
                if (float.IsNaN(best) || h.point.y > best) best = h.point.y;
            }
            return best;
        }

        /// <summary>Small and standing free (the duo's other one, not in a pose): the game's height offset, set up for her
        /// normal size, sank her into the ground. Never below the terrain right under her.</summary>
        private static void KeepOnGround(Giantess g, Vector3 p)
        {
            if (g.scale * 30f >= 90f || Weak.OtherSits(g) || (CrawlTest.Active && CrawlTest.Instance != null && CrawlTest.Instance.Target == g)) return;
            if (!Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out var hit, 10f, 512, QueryTriggerInteraction.Ignore)) return;
            // where the game itself rests her (ground minus the shoe offset): clamping to the bare ground instead fought its
            // smoothing every frame, a small constant hop
            float rest = hit.point.y - YOff(g);
            if (target(g) < rest) target(g) = rest;
            if (p.y < rest - 0.001f) { p.y = rest; g.transform.position = p; vel(g) = 0f; }
        }

        /// <summary>The big one while there are several: indoors is only about the small one.</summary>
        private static bool BigOfDuo(Giantess g) => g != null && g.scale * 30f >= 90f && GiantessManager.Instance != null && GiantessManager.Instance.giantesses.Count > 1;

        private static void Lift(Giantess g)
        {
            if (Plugin.InLobby || PlayerLift.Holds(g)) { if (PlayerLift.Holds(g)) SetFloor(g, float.NaN); return; }
            if (BigOfDuo(g)) return;   // she must not overwrite the small one's floor
            Vector3 p = g.transform.position;
            bool onSpot = Placed(g, p), inside = Inside(g, p);
            if (!onSpot && !inside) { SetFloor(g, float.NaN); KeepOnGround(g, p); return; }   // not under a roof
            float off = ((Vector3)yOff.Invoke(g, null)).y;
            float ground = target(g) + off;
            // in the open only what she was put on: growing there, a wall top or a branch at her hips is not her floor
            float floor = inside ? Floor(g, ground) : FloorAt(p, placed[g].y + 0.3f, ground);
            if (!inside && floor <= ground + 0.02f) floor = float.NaN;   // it is gone, only the ground is left
            if (float.IsNaN(floor)) { SetFloor(g, float.NaN); if (!warned) { warned = true; Plugin.Log.LogInfo($"indoors: no floor found above the ground ({ground:0.00})"); } if (onSpot || ShrinkAlong.Tiny(g)) KeepOnGround(g, p); return; }
            if (warned || Time.frameCount % 600 == 0) { warned = false; Plugin.Log.LogInfo($"indoors: floor {floor:0.00} ({floor - ground:0.00} m above the ground)"); }
            SetFloor(g, floor);
            target(g) = floor - off;
            if (p.y < target(g)) { p.y = target(g); g.transform.position = p; vel(g) = 0f; }   // no built-up fall from fighting the game's smoothing
        }
    }
}
