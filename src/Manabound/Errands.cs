using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>The game gives a leyline or a shrink house to the nearest giantess. A tiny one who sits, is in your arms or cannot
    /// even break anything never goes, and the job waits on her forever: the duo's other one gets it instead.</summary>
    [HarmonyPatch]
    internal static class Errands
    {
        private static bool sorting;

        /// <summary>She cannot do it now, and there is another one who can (alone, or both small: the game's own way).</summary>
        internal static bool Excused(Giantess g)
        {
            var gm = GiantessManager.Instance;
            return g != null && gm != null && !Plugin.InLobby && Plugin.SmallStart.Value && gm.giantesses.Count > 1 && Unable(g) && gm.giantesses.Any(x => x != null && x != g && !Unable(x));
        }
        private static bool Unable(Giantess g) => Weak.IsWeak(g) || PickupPatches.Posed(g) || g.scale * 30f < Plugin.NoDestroyBelow.Value;

        [HarmonyPatch(typeof(GiantessManager), nameof(GiantessManager.FilterThroughBehaviourPayloads)), HarmonyPrefix]
        private static void SortPre() => sorting = true;
        [HarmonyPatch(typeof(GiantessManager), nameof(GiantessManager.FilterThroughBehaviourPayloads)), HarmonyFinalizer]
        private static void SortPost() => sorting = false;

        [HarmonyPatch(typeof(GiantessManager), nameof(GiantessManager.GetGiantesses)), HarmonyPostfix]
        private static void Candidates(CharacterType __0, ref IEnumerable<Giantess> __result)
        {
            // meant for one of them who cannot come: nobody left here makes the game offer it to anyone (it is not deleted)
            if (sorting && __result != null && __0 != CharacterType.None) __result = __result.Where(g => Fit(g, true));
        }

        /// <summary>May this job go to her now? Food (leyline, orb): a full one does not count as able, she never takes it. One who sits or is
        /// in your arms gets nothing: it would wait on her and hold up the other one; it stays with the game until somebody can.</summary>
        private static bool Fit(Giantess g, bool food)
        {
            var gm = GiantessManager.Instance;
            if (g == null || gm == null || Plugin.InLobby || !Plugin.SmallStart.Value || gm.giantesses.Count < 2 || !Unable(g)) return true;
            if (gm.giantesses.Any(x => x != null && x != g && !Unable(x) && !(food && x.growth.completedNutrition))) return false;
            return !Weak.IsWeak(g) && !PickupPatches.Posed(g);
        }
        [HarmonyPatch(typeof(GiantessBehaviourGrabFood), nameof(GiantessBehaviour.CheckIfGiantessesValidToUse)), HarmonyPostfix]
        private static void ForOrb(ref IEnumerable<Giantess> __result) { if (__result != null) __result = __result.Where(g => Fit(g, true)); }
        [HarmonyPatch(typeof(GiantessBehaviourStompLeyline), nameof(GiantessBehaviour.CheckIfGiantessesValidToUse)), HarmonyPostfix]
        private static void ForLeyline(ref IEnumerable<Giantess> __result) { if (__result != null) __result = __result.Where(g => Fit(g, true)); }
        [HarmonyPatch(typeof(GiantessBehaviour), nameof(GiantessBehaviour.CheckIfGiantessesValidToUse)), HarmonyPostfix]
        private static void ForHouse(GiantessBehaviour __instance, ref IEnumerable<Giantess> __result) { if (__result != null && __instance is GiantessBehaviourAttackHouse) __result = __result.Where(g => Fit(g, false)); }

        /// <summary>Sitting or in your arms we grow her ourselves: a growth spurt queued by the game would never start there and hold up
        /// everything else (the other one's anger, the end game).</summary>
        [HarmonyPatch(typeof(GiantessGrowth), nameof(GiantessGrowth.WantsToGrowSpurt), MethodType.Getter), HarmonyPostfix]
        private static void NoSpurt(GiantessGrowth __instance, ref bool __result) { if (__result && !Plugin.InLobby && PickupPatches.Posed(__instance.giantess)) __result = false; }

        // A tiny one is in nobody's way: she stood in the shrink house with you, and the big one waited for her to leave it (WaitTwin) forever.
        internal static bool Underfoot(Giantess small, Giantess big) => small != null && big != null && !Plugin.InLobby && Plugin.SmallStart.Value
            && small.scale * 30f < Plugin.NoDestroyBelow.Value && big.scale * 30f >= Plugin.NoDestroyBelow.Value;

        // nor does the tiny one walk off because the big one stands over her
        private static bool Apart(Giantess a, Giantess b) => Underfoot(a, b) || Underfoot(b, a);

        [HarmonyPatch(typeof(GiantessManager), nameof(GiantessManager.GetOtherGiantesses)), HarmonyPostfix]
        private static void InTheWay(Giantess giantess, ref IEnumerable<Giantess> __result)
        {
            if (sorting && __result != null) __result = __result.Where(o => !Underfoot(o, giantess));
        }
        [HarmonyPatch(typeof(GiantessManager), nameof(GiantessManager.DoesOtherGiantessIntersectPath)), HarmonyPostfix]
        private static void OnPath(Giantess mainGiantess, ref GiantessManager.IntersectResult __result) { if (__result.result && Apart(__result.giantess, mainGiantess)) __result = default; }
        [HarmonyPatch(typeof(GiantessManager), nameof(GiantessManager.DoesOtherGiantessIntersectPoint)), HarmonyPostfix]
        private static void OnPoint(Giantess mainGiantess, ref GiantessManager.IntersectResult __result) { if (__result.result && Apart(__result.giantess, mainGiantess)) __result = default; }

        /// <summary>In your arms, or shrunk with you: she cannot stomp the shrink house she is in herself. With nobody else to do it
        /// the job is dropped by the game and you can walk out in peace.</summary>
        [HarmonyPatch(typeof(GiantessBehaviourAttackHouse), nameof(GiantessBehaviourAttackHouse.IsStillValidInSequence)), HarmonyPostfix]
        private static void NotFromInside(GiantessAI giantessAI, ref bool __result)
        {
            if (__result && !Plugin.InLobby && giantessAI != null && (PlayerLift.Holds(giantessAI.giantess) || ShrinkAlong.Tiny(giantessAI.giantess))) __result = false;
        }

        /// <summary>Anger, a statue's firework, making room for her sister: queued on her it would never start, and hold up the other one's anger.</summary>
        [HarmonyPatch(typeof(GiantessGrowth), nameof(GiantessGrowth.WantsToBeAngry), MethodType.Getter), HarmonyPostfix]
        private static void NoAnger(GiantessGrowth __instance, ref bool __result) { if (__result && Excused(__instance.giantess)) __result = false; }

        [HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.QueueBehaviour)), HarmonyPrefix]
        private static bool Queue(GiantessAI __instance, GiantessAI.BehaviourPayload p)
        {
            if (p.behaviour == null || Plugin.InLobby) return true;
            // one waiting job is all she can remember: a walk (following you) replaced the leyline or orb she was about to go for
            if ((p.behaviour == typeof(GiantessBehaviourStompWalking) || p.behaviour == typeof(GiantessBehaviourCasualWalking))
                && (__instance.HasImportantBehaviourQueued || (__instance.currentBehaviour != null && __instance.currentBehaviour.GetPriority() > 0 && !__instance.currentBehaviour.IsDone(__instance)))) return false;
            if (!Excused(__instance.giantess)) return true;
            if (p.behaviour != typeof(GiantessBehaviourRecoil) && p.behaviour != typeof(GiantessBehaviourMakeSpace)) return true;
            Plugin.Log.LogInfo($"errands: {__instance.giantess.name} is too small for {p.behaviour.Name}, skipped");
            return false;
        }
    }

    /// <summary>A leyline or a crucible orb is given to her once. Whatever stops her on the way (feeding, a pose, your arms) gives it back,
    /// so she, or her twin, goes for it afterwards.</summary>
    [HarmonyPatch]
    internal static class Jobs
    {
        /// <summary>Call before her behaviour and queue are thrown away.</summary>
        internal static void GiveBack(GiantessAI ai)
        {
            var gm = GiantessManager.Instance;
            if (ai == null || gm == null || Plugin.InLobby) return;
            var next = ai.nextBehaviourQueue;
            if (next.behaviour != null && next.priority > 0) gm.TryAddOldGlobalBehaviourPayload(next, 2f);   // the game keeps only leylines and orbs
            var cur = ai.currentBehaviour;
            if (cur is GiantessBehaviourGrabFood || cur is GiantessBehaviourWaitTwin) { if (!cur.IsDone(ai)) cur.BehaviourDestroyEnd(ai); }   // the game's own way (not if she has eaten it)
            else if (cur is GiantessBehaviourStompLeyline s && s.layline != null && s.layline.activated) Again(ai.giantess, s.layline);
        }

        private static void Again(Giantess g, Layline l) =>
            GiantessManager.Instance.AddGlobalBehaviourPayload(new GiantessAI.BehaviourPayload(g.gtsBehLeylineScript, l.transform.position, l));

        private static bool Is(GiantessAI.BehaviourPayload p, Layline l) =>
            ReferenceEquals(p.payload, l) || (p.payload is GiantessAI.BehaviourPayload inner && ReferenceEquals(inner.payload, l));

        private static float nextCheck;
        /// <summary>A leyline that is on while nobody has it as a job would stay on for good: give it out again.</summary>
        [HarmonyPatch(typeof(GiantessManager), "Update"), HarmonyPostfix]
        private static void Forgotten(GiantessManager __instance)
        {
            if (Time.time < nextCheck && nextCheck - Time.time < 16f) return;
            nextCheck = Time.time + 15f;
            if (Plugin.InLobby || SceneLoader.InSceneTransition || GiantessAI.endGameActive || __instance.giantesses.Count == 0 || __instance.globalBehaviourPayloads == null) return;
            var all = __instance.giantesses.Where(g => g != null && g.aiLogic != null && g.growth != null).ToList();
            var free = all.FirstOrDefault(g => !g.growth.completedNutrition);
            if (free == null) return;   // all full: the game ends the mission
            foreach (var l in UnityEngine.Object.FindObjectsOfType<Layline>())
            {
                if (!l.activated || l.activating || l.drained) continue;
                if (__instance.globalBehaviourPayloads.Any(p => Is(p, l))) continue;
                if (all.Any(g => Is(g.aiLogic.nextBehaviourQueue, l) || (g.aiLogic.currentBehaviour is GiantessBehaviourStompLeyline s && s.layline == l)
                    || (g.aiLogic.currentBehaviour is GiantessBehaviourWaitTwin w && Is(w.nextPayload, l)))) continue;
                Plugin.Log.LogInfo("errands: a leyline is on and nobody is on her way, given out again");
                Again(free, l);
            }
        }
    }

    /// <summary>The game's shrink house always ends: she stomps it. With nobody who can come (she is in there with you) and the keys not
    /// found you would be locked in for good: after a while the door opens by itself. No reward for that; the keys still give it.</summary>
    [HarmonyPatch(typeof(AttackHouseBuildingData), nameof(AttackHouseBuildingData.StartEvent))]
    internal static class HouseLetsGo
    {
        private static BepInEx.Configuration.ConfigEntry<float> after;
        internal static void Bind(BepInEx.Configuration.ConfigFile cfg) => after = cfg.Bind("Lift", "ShrinkHouseOpens", 120f, "Shrink house with nobody coming to stomp it (she is in there with you): its door opens by itself after this many seconds, without the reward. 0 = never.");

        [HarmonyPostfix]
        private static void Postfix(AttackHouseBuildingData __instance)
        {
            entered = __instance;
            if (!Plugin.InLobby && after.Value > 0f) __instance.StartCoroutine(Wait(__instance));
        }

        private static AttackHouseBuildingData entered;   // the shrink house you went into last

        /// <summary>Another one has arrived at this house and will stomp it (still on her way she gives up once you are out).</summary>
        private static bool Taken(Giantess g)
        {
            var gm = GiantessManager.Instance; if (gm == null) return false;
            foreach (var x in gm.giantesses)
                if (x != null && x != g && x.aiLogic != null && x.aiLogic.currentBehaviour is GiantessBehaviourAttackHouse a && a.data == entered
                    && a.state >= GiantessBehaviourAttackHouse.BehaviourState.SuspenseTalkDelay && a.state <= GiantessBehaviourAttackHouse.BehaviourState.AttackHouse) return true;
            return false;
        }

        internal static bool CanBurst(Giantess g)
        {
            var parent = entered != null ? entered.destructibleParent : null;
            if (parent == null || !parent.active || !parent.gameObject.activeInHierarchy) return false;
            if (Taken(g)) return false;   // her twin stands over it and is about to stomp it: out next to you instead
            return Stands() && IsIn(g);
        }

        /// <summary>She is behind the door of the shrink house you went into.</summary>
        internal static bool IsIn(Giantess g)
        {
            if (entered == null || g == null) return false;
            Vector3 d = entered.GetCenterPosition - g.GetPosition(); d.y = 0f;
            return d.magnitude <= 15f && Past(entered.houseShrinkStart, g.GetPosition()) > 0f;
        }

        /// <summary>How far past the door, inwards (m); below 0 = in front of it.</summary>
        internal static float Past(HouseShrinkStart door, Vector3 at)
        {
            if (door == null || door.startTransform == null || door.endTransform == null) return 0.01f;   // no door to go by
            Vector3 way = Vector3.ProjectOnPlane(door.endTransform.position - door.startTransform.position, Vector3.up);
            return Vector3.Dot(at - door.transform.position, way.normalized);
        }

        /// <summary>The house is still there (the game only switches its parts off, never the house itself); the roof may be gone.</summary>
        private static bool Stands()
        {
            int all = 0, up = 0;
            foreach (var x in entered.destructibleParent.GetComponentsInChildren<DestructibleCreateCacheItem>(true)) { all++; if (x.enabled) up++; }
            return all == 0 || up * 3 >= all;
        }

        /// <summary>She grows back inside it: the whole house flies apart round her. false = no house here.</summary>
        internal static bool Burst(Giantess g)
        {
            if (!CanBurst(g)) return false;
            var parent = entered.destructibleParent;
            var how = DestructibleUtils.DestructibleAdditionalVariables.CreateSimpleExplosion();
            Vector3 from = g.GetPosition() + Vector3.up * 0.5f;
            foreach (var x in parent.GetComponentsInChildren<Destructible>())
                if (x != null && x != parent) x.ApplyForce(parent, (x.transform.position - from).normalized, 5f, how);
            Plugin.Log.LogInfo($"shrink house: {g.name} grows back inside ({g.scale * 30f:0.0} m), the house breaks apart");
            return true;
        }

        private static System.Collections.IEnumerator Wait(AttackHouseBuildingData house)
        {
            float alone = 0f;
            while (alone < after.Value)
            {
                yield return new WaitForSeconds(1f);
                if (house.eventEnded || house.objectiveComplete || !house.eventStarted) yield break;
                var gm = GiantessManager.Instance; if (gm == null) yield break;
                bool coming = gm.giantesses.Any(g => g != null && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourAttackHouse);
                alone = coming ? 0f : alone + 1f;
            }
            var door = house.houseShrinkStart;
            if (door == null || door.exitGameObject == null) yield break;
            Plugin.Log.LogInfo($"shrink house: nobody came for {after.Value:0} s, the door opens");
            door.SetOpenDoorColor(1f);
            yield return new WaitForSeconds(1.5f);
            if (house.eventEnded || house.objectiveComplete) yield break;
            door.mainInteract.physicsBody.Open();
            door.exitGameObject.SetActive(true);
        }
    }

    /// <summary>The shrink house throws you in through its door and shuts it. With a big her in your arms you can end up in front of the
    /// closed door, both tiny: then in you go. (Door space: the start node is outside, the end node inside.)</summary>
    [HarmonyPatch(typeof(AttackHouseBuildingData), nameof(AttackHouseBuildingData.SpawnKeys))]
    internal static class HouseTakesYouIn
    {
        [HarmonyPrefix]
        private static void Prefix(AttackHouseBuildingData __instance)
        {
            var p = PlayerDriver.LocalPlayer; var door = __instance.houseShrinkStart;
            if (Plugin.InLobby || !PlayerLift.Active || p == null || !p.shrunk || door == null || door.startTransform == null || door.endTransform == null) return;
            float gone = HouseLetsGo.Past(door, PlayerDriver.GetPlayerPosition());
            Plugin.Log.LogInfo($"shrink house: door shut, you are {Mathf.Abs(gone):0.00} m {(gone > 0f ? "inside" : "outside")}");
            if (gone > 0f) return;
            p.controller.m_Velocity = Vector3.zero;
            p.Warp(door.endTransform.position + Vector3.up * 0.05f);
            Plugin.Log.LogInfo("shrink house: left outside with her, now inside");
        }
    }

    /// <summary>An active leyline takes the food out of your hands while you stand in its circle. It learns that you left only from a
    /// trigger event; if that is missed, or the leyline was switched off with you inside, everything you pick up is gone at once.</summary>
    [HarmonyPatch(typeof(Layline), "Update")]
    internal static class LeylineLetsGo
    {
        private static float nextLog;

        [HarmonyPrefix]
        private static void Prefix(Layline __instance)
        {
            if (Plugin.InLobby || __instance.completed || __instance.interactables.Count == 0) return;
            PlayerDropZoneTrigger you = null;
            foreach (var i in __instance.interactables) if (i is PlayerDropZoneTrigger t) { you = t; break; }
            if (you == null) return;
            bool on = __instance.activated && __instance.snifferGameObject != null && __instance.snifferGameObject.activeInHierarchy;
            if (on && Touching(__instance, you)) 
            {
                var inv = you.player != null ? you.player.inventoryDriver : null;
                if (Time.time >= nextLog && inv != null && inv.GetFirstFoodItem() != null) { nextLog = Time.time + 5f; Plugin.Log.LogInfo($"leyline: takes your food (you stand in its circle), {__instance.goldHeld}/{__instance.goldRequired}"); }
                return;
            }
            __instance.interactables.Remove(you);
            Plugin.Log.LogInfo($"leyline: you are {(on ? "out of its circle" : "at a leyline that is off")}, it lets go of your food");
        }

        private static bool Touching(Layline l, PlayerDropZoneTrigger you)
        {
            var yours = you.GetComponents<Collider>();
            bool any = false;
            foreach (var z in l.snifferGameObject.GetComponentsInChildren<Collider>())
                foreach (var c in yours)
                {
                    if (!z.enabled || !c.enabled) continue;
                    any = true;
                    var b = z.bounds; b.Expand(0.3f);
                    if (b.Intersects(c.bounds)) return true;
                }
            return !any;   // nothing to measure: leave it to the game
        }
    }
}
