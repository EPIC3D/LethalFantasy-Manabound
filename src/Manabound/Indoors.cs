using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Indoor test: measures the ceiling above her. Under a low ceiling she takes the tallest pose that fits
    /// (kneel, crouch, all fours); when not even that fits, her destruction comes back on, she stands up and breaks
    /// through. Out in the open again she walks normally. Poses are still standing still (no crouch walk yet).</summary>
    internal class Indoors : MonoBehaviour
    {
        private static ConfigEntry<bool> enabled;
        private static ConfigEntry<string> poseHeights;
        private static ConfigEntry<float> margin, probeHeight;
        internal static bool Breaking;
        internal static bool Outgrown;          // she broke out of a building once: houses are done, normal play (reset per mission)          // too tall for this ceiling: she breaks what she moves through again
        internal static float Ceiling = -1f;
        internal static bool Waiting;
        internal static bool Called;            // you called her (F7) while inside: no waiting until she is out           // inside: she stands and waits (no walking off) until you call her    // height of the ceiling above her feet (m), -1 = open sky

        internal static void Bind(ConfigFile cfg)
        {
            enabled = cfg.Bind("Indoors", "Enabled", true, "Measure the ceiling above her and fit her pose under it.");
            poseHeights = cfg.Bind("Indoors", "PoseHeights2", "Sit=0.55,Lap=0.75,Crouch=0.6,Crawl=0.45", "Poses in order of preference with her height in each as a share of her standing height: the first that fits is taken. Logged values help tune.");
            margin = cfg.Bind("Indoors", "Margin", 0.1f, "Room kept free between the top of her head and the ceiling (m).");
            probeHeight = cfg.Bind("Indoors", "ProbeHeight", 60f, "A ceiling higher than this (m) counts as open sky.");
        }

        private float next, standRatio; private string ours, wantPrev; private int same; private bool wasInside;

        // the other twin (the rest here is about the first one): small and under a roof she waits as well, until you call (F7) or she is out
        private static readonly System.Collections.Generic.HashSet<Giantess> othersIn = new System.Collections.Generic.HashSet<Giantess>(), freed = new System.Collections.Generic.HashSet<Giantess>();
        private float nextOthers;
        internal static bool OtherWaits(Giantess g) => g != null && othersIn.Count > 0 && othersIn.Contains(g) && !freed.Contains(g);
        internal static void Revived() { resetAll = true; }

        private void Others()
        {
            var gm = GiantessManager.Instance;
            if (!enabled.Value || Plugin.InLobby || gm == null || gm.giantesses.Count < 2) { if (othersIn.Count > 0) { othersIn.Clear(); freed.Clear(); } return; }
            if (Input.GetKeyDown(Plugin.ComeKey.Value)) freed.UnionWith(othersIn);
            if (Time.time < nextOthers && nextOthers - Time.time < 1f) return;
            nextOthers = Time.time + 0.5f;
            othersIn.RemoveWhere(x => x == null); freed.RemoveWhere(x => x == null);
            for (int i = 1; i < gm.giantesses.Count; i++)
            {
                var g = gm.giantesses[i];
                if (g == null) continue;
                bool inside = Weak.StoryFor(g) && g.scale * 30f < Plugin.NoDestroyBelow.Value && !PlayerLift.Holds(g)
                    && Physics.Raycast(g.transform.position + Vector3.up * 0.3f, Vector3.up, float.MaxValue, 4096, QueryTriggerInteraction.Collide);
                if (!inside) { othersIn.Remove(g); freed.Remove(g); continue; }
                if (!othersIn.Add(g)) continue;
                var b = g.aiLogic != null ? g.aiLogic.currentBehaviour : null;
                if (b != null && b.GetPriority() == 0 && !(b is GiantessBehaviourGrow) && !PickupPatches.Posed(g)) Carry.Instance.SwitchToIdle(g);
                Plugin.Log.LogInfo($"indoors: {g.name} waits here");
            }
        }

        private void Update()
        {
            Others();
            if (resetAll) { resetAll = false; growTo = 0f; ours = wantPrev = null; standRatio = 0f; wasInside = false; same = 0; }
            if (!clipsListed && GiantessManager.GetFirstGiantess is Giantess cg && cg.animator != null && cg.animator.runtimeAnimatorController != null)
            {
                clipsListed = true;
                var names = new System.Collections.Generic.SortedSet<string>();
                foreach (var c in cg.animator.runtimeAnimatorController.animationClips) if (c != null) { var n = c.name.ToLowerInvariant(); if (n.Contains("walk") || n.Contains("march") || n.Contains("step") || n.Contains("stomp") || n.Contains("run")) names.Add(c.name + $" ({c.length:0.0}s)"); }
                Plugin.Log.LogInfo("walk clips: " + string.Join(", ", names));
            }
            if (Outgrown && growTo <= 0f && ours != null) { if (CrawlTest.Active) CrawlTest.Instance?.Stop(); ours = null; }   // up, and out
            if (Outgrown && growTo > 0f) { GrowInPose(); return; }
            if (Outgrown && !walkedOut && !CrawlTest.Active) WalkOut();
            if (!enabled.Value || Plugin.InLobby || Outgrown) { Waiting = false; return; }
            GrowInPose();
            if (Time.time < next) return;
            next = Time.time + 0.5f;
            var g = GiantessManager.GetFirstGiantess;
            if (g == null || g.animator == null) return;
            if (PlayerLift.Active || Carry.Active) { ours = null; Waiting = false; return; }
            // never during a growth spurt: a pose would end it (she clips the ceiling for a moment, nothing breaks below 11 m)
            if (growTo <= 0f && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourGrow) { wantPrev = null; same = 0; return; }
            if (ours != null && !CrawlTest.Active) ours = null;   // ended elsewhere

            // the game's own test (PlayerDriver.underRoof, what muffles the sound indoors): a ray up hits the roof layer (12)
            Vector3 up0 = g.transform.position + Vector3.up * 0.3f;
            bool inside = Physics.Raycast(up0, Vector3.up, out var roof, float.MaxValue, 4096, QueryTriggerInteraction.Collide);
            float measured = inside ? MeasureCeiling(g) : -1f;
            // in a pose her own body / what she leans over can fool the ray: keep the ceiling measured while she stood
            Ceiling = inside && ours != null && Ceiling > 0f ? Mathf.Max(Ceiling, measured) : measured;
            if (inside && Ceiling < 0f) Ceiling = roof.point.y - g.transform.position.y;
            if (inside && !wasInside) Plugin.Log.LogInfo($"indoors: roof '{roof.collider.name}' (layer {LayerMask.LayerToName(roof.collider.gameObject.layer)}, trigger {roof.collider.isTrigger}) {roof.point.y - g.transform.position.y:0.00} m up");
            if (!inside) Called = false;   // out: the call is done
            bool wait = inside && !GateWalk.ComeHere && !Called;
            if (wait && !Waiting && !CrawlTest.Active) { Carry.Instance.SwitchToIdle(g); Plugin.Log.LogInfo("indoors: she waits here"); }
            Waiting = wait;
            if (inside != wasInside) { wasInside = inside; Plugin.Log.LogInfo(inside ? $"indoors: inside, ceiling {Ceiling:0.00} m" : "indoors: out in the open"); }

            float top = Carry.HeadHeight(g) * 1.1f;   // head bone + the rest of her head
            if (!CrawlTest.Active) standRatio = top / g.scale;
            float stand = standRatio > 0f ? standRatio * Mathf.Max(g.scale, growTo) : top;
            if (ours != null && stand > 0f && Time.frameCount % 4 == 0) Plugin.Log.LogInfo($"indoors: pose {ours} top {top:0.00} m = {top / stand:0.00} of standing {stand:0.00} m, ceiling {Ceiling:0.00} m");

            string want = null;
            if (!inside) Breaking = false;
            else if (stand + margin.Value > Ceiling && !Breaking)
            {
                want = "!";
                foreach (var p in poseHeights.Value.Split(','))
                {
                    var kv = p.Split('=');
                    if (kv.Length == 2 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) && stand * r + margin.Value <= Ceiling)
                    { want = kv[0].Trim(); break; }
                }
            }
            // a choice must hold for two checks (1 s) before she changes pose
            if (want != wantPrev) { wantPrev = want; same = 0; }
            if (++same < (want == null || want == "!" ? 3 : 1)) return;

            if (want == "!")
            {
                Breaking = Outgrown = true; want = null; Waiting = false;
                Plugin.Log.LogInfo($"indoors: too tall ({stand:0.00} m) for the ceiling ({Ceiling:0.00} m) even on all fours: she stands up and breaks through");
            }
            if (want == ours) return;
            if (CrawlTest.Active)
            {
                if (ours != null) CrawlTest.Instance?.Stop();   // up first, the next pose on a later check
                return;
            }
            if (want != null && CrawlTest.Instance != null && CrawlTest.Instance.StartPose(want))
            {
                ours = want;
                Plugin.Log.LogInfo($"indoors: ceiling {Ceiling:0.00} m, standing {stand:0.00} m: pose {want}");
            }
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<GiantessBehaviourGrow, float> endScale = HarmonyLib.AccessTools.FieldRefAccess<GiantessBehaviourGrow, float>("endScale");
        private float growTo;   // > 0: she grows here herself, in her pose (no growth animation indoors)

        /// <summary>Indoors a growth spurt that would not fit standing is not played: she goes straight into the pose that
        /// fits her new size and grows in it.</summary>
        private void GrowInPose()
        {
            var g = GiantessManager.GetFirstGiantess;
            if (g == null || g.aiLogic == null) return;
            if (growTo > 0f)
            {
                g.scale = Mathf.MoveTowards(g.scale, growTo, Mathf.Max(0.02f, growTo * 0.25f) * Time.deltaTime);
                g.UpdateScale();
                if (g.scale >= growTo) { growTo = 0f; next = 0f; Plugin.Log.LogInfo($"indoors: grown in pose to {g.scale * 30f:0.0} m"); }
                return;
            }
            if (Ceiling <= 0f || standRatio <= 0f) return;
            float end;
            var grow = g.aiLogic.currentBehaviour as GiantessBehaviourGrow;
            if (grow != null) end = endScale(grow);
            else
            {
                // in our pose the game never starts a growth spurt (it is dropped): a full growth bar starts ours here
                var gr = g.growth;
                if (ours == null || !CrawlTest.Active || gr == null || gr.growthMaxCharge <= 0f || gr.growthCharge < gr.growthMaxCharge) return;
                end = NextStep(g.scale);
                gr.growthCharge -= gr.growthMaxCharge;
                gr.wantsToGrowTrigger = false;
            }
            if (end <= g.scale) return;
            float stand = standRatio * end;
            if (grow != null && stand + margin.Value <= Ceiling) return;   // fits standing: the normal growth animation
            string want = null;
            foreach (var p in poseHeights.Value.Split(','))
            {
                var kv = p.Split('=');
                if (kv.Length == 2 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) && stand * r + margin.Value <= Ceiling) { want = kv[0].Trim(); break; }
            }
            if (want == null && grow != null) return;   // nothing fits: the normal growth, then she breaks through
            Plugin.Log.LogInfo($"indoors: growing to {end * 30f:0.0} m ({stand:0.00} m standing) under a {Ceiling:0.00} m ceiling: pose {want ?? "none fits"} instead of the growth animation");
            if (want == null) { growTo = end; Breaking = Outgrown = true; Waiting = false; Plugin.Log.LogInfo("indoors: she will not fit any more: breaks out, houses are done for this mission"); return; }
            if (grow != null) Carry.Instance.SwitchToIdle(g);   // end the game's growth spurt: we grow her ourselves
            growTo = end;
            if (CrawlTest.Active) { if (ours != want) CrawlTest.Instance?.Stop(); return; }   // the next pose comes on a later check
            if (CrawlTest.Instance != null && CrawlTest.Instance.StartPose(want)) ours = want;
            // the growth behaviour was cut short: its face (eyes closed etc.) would stay
            var ex = g.expressionManager;
            if (ex != null) { ex.eyeOverride.ClearBehaviour(); ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearBehaviour(); ex.mouthOverride.ClearEvent(); }
        }

        private static bool walkedOut, clipsListed;
        internal static void ResetWalk() { walkedOut = false; Called = false; Ceiling = -1f; resetAll = true; }
        private static bool resetAll;

        /// <summary>She broke out of the house: walk (not jump) from the rubble to the nearest path node.</summary>
        private void WalkOut()
        {
            walkedOut = true;
            var g = GiantessManager.GetFirstGiantess;
            GateWalk.ToPath(g, "indoors: out of the rubble");
        }

        /// <summary>The next GrowthSteps size above this one (else about the game's spurt).</summary>
        internal static float NextStep(float scale)
        {
            foreach (var t in Plugin.GrowthSteps.Value.Split(','))
                if (float.TryParse(t.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v > scale + 0.02f) return v;
            return scale * 1.5f;
        }

        /// <summary>Called inside (F7): list what looks like a door around her, so the walk out can be built on it.</summary>
        private void LateUpdate()
        {
            if (!enabled.Value || Plugin.InLobby || !Input.GetKeyDown(Plugin.ComeKey.Value) || Ceiling <= 0f) return;
            var g = GiantessManager.GetFirstGiantess;
            if (g == null) return;
            var seen = new System.Collections.Generic.HashSet<Transform>();
            foreach (var c in Physics.OverlapSphere(g.transform.position, 40f, ~0, QueryTriggerInteraction.Collide))
                for (var t = c.transform; t != null; t = t.parent)
                {
                    string n = t.name.ToLowerInvariant();
                    if ((n.Contains("door") || n.Contains("entr") || n.Contains("exit")) && seen.Add(t))
                    {
                        var b = c.bounds;
                        Plugin.Log.LogInfo($"indoors: door? '{t.name}' (collider '{c.name}', layer {LayerMask.LayerToName(c.gameObject.layer)}, trigger {c.isTrigger}) at {Vector3.Distance(g.transform.position, t.position):0.0} m, size {b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}");
                        break;
                    }
                }
            Plugin.Log.LogInfo($"indoors: called inside, {seen.Count} door candidates within 40 m");
        }

        /// <summary>The first thing above her (not herself, not the player) within ProbeHeight; -1 if nothing.</summary>
        private static float MeasureCeiling(Giantess g)
        {
            Vector3 from = g.transform.position + Vector3.up * 0.3f;
            float fl = IndoorFloor.Floor(g, g.transform.position.y - 2f);
            if (!float.IsNaN(fl)) from.y = Mathf.Max(from.y, fl + 0.3f);
            var head = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            if (head != null) { from.x = head.position.x; from.z = head.position.z; }
            float best = -1f;
            foreach (var h in Physics.RaycastAll(from, Vector3.up, probeHeight.Value, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(g.transform) || h.collider.GetComponentInParent<Giantess>() != null) continue;
                if (h.collider.GetComponentInParent<CharacterController>() != null) continue;   // the player
                if (((1 << h.collider.gameObject.layer) & LayerMask.GetMask("Item", "ItemColliders")) != 0 || h.normal.y > -0.5f) continue;   // furniture, items, not a ceiling
                var bs = h.collider.bounds.size;
                if (bs.x < 1.5f && bs.z < 1.5f) continue;   // small hanging things (chandelier, lamp): not the ceiling
                float d = h.point.y - (from.y - 0.3f);
                if (best < 0f || d < best) best = d;
            }
            return best;
        }
    }
}
