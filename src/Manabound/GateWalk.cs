using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using CW = GiantessBehaviourCasualWalking;

namespace Manabound
{
    /// <summary>Small Akipo walks the level's path network (the game's own CasualWalking, missing from the mission
    /// giantess, is added back) instead of StompWalking's straight lines - so walls are passed through the gates.
    /// Every generated gate has a path segment named "Crawl Start": there the alpha crawl plays (CrawlAnim).</summary>
    [HarmonyPatch]
    internal static class GateWalk
    {
        private static readonly Dictionary<Giantess, CrawlAnim> crawls = new Dictionary<Giantess, CrawlAnim>();
        private static bool pickingTarget;
        /// <summary>For the debug overlay.</summary>
        internal static string LastPath = "-";
        /// <summary>Follow mode (F6): she walks after the player along the paths, crawling through gates on the way.</summary>
        internal static bool Follow;
        /// <summary>Follow mode and the player is in another zone (walled area between gates); refreshed every second.</summary>
        internal static bool PlayerElsewhere;
        /// <summary>"Come here" (F7): one walk to the player, wherever she is; cleared when that walk starts.</summary>
        internal static bool ComeHere;
        /// <summary>Where a path walk should end instead of at the player (a waypoint); used once.</summary>
        internal static Vector3? Goal;
        internal static bool FollowOff;

        /// <summary>To a point: straight when nothing is in between (or she is big), else along the paths and gates.</summary>
        internal static void PathTo(Giantess g, Vector3 p)
        {
            if (g == null) return;
            if (!Small(g) || Clear(g, p)) { WalkTo(g, p); return; }
            Goal = p; ComeHere = true;
            if (!OnNetwork(g)) { ToPath(g, "waypoint"); return; }
            if (IsCrawling(g)) return;
            var ai = g.aiLogic; var cw = ai != null ? ai.GetBehaviour(typeof(CW)) : null;
            if (cw == null) { WalkTo(g, p); return; }
            if (ai.currentBehaviour == cw) ((CW)cw).State(CW.BehaviourState.Finished);
            ai.QueueBehaviour(new GiantessAI.BehaviourPayload(cw, null));
            Plugin.Log.LogInfo("path to point: blocked by " + Blocker + ", taking the paths");
        }

        internal static bool IsCrawling(Giantess g) => g != null && crawls.ContainsKey(g);

        /// <summary>F5: Akipo stays on all fours; whenever she moves, she crawls (path walk only).</summary>
        internal static bool CrawlMode;
        internal static void ResetState() { crawls.Clear(); CrawlMode = false; modeG = null; Follow = PlayerElsewhere = ComeHere = false; Goal = null; FollowOff = false; }
        private static Giantess modeG;

        internal static bool Akipo(Giantess g) => g != null && g.dialogue != null && g.dialogue.character == CharacterType.Akipo;
        /// <summary>She walks the path network: small enough, or crawl mode in a mission.</summary>
        private static bool Roams(Giantess g) => Small(g) || (CrawlMode && Akipo(g) && SetupManager.Instance != null && !SetupManager.Instance.isLobby);

        internal static void ToggleCrawlMode()
        {
            var g = GiantessManager.GetFirstGiantess;
            if (!CrawlMode)
            {
                if (!Akipo(g) || g.animator == null) { Plugin.Log.LogInfo("crawl mode: Akipo only"); return; }
                if (IsCrawling(g)) return;
                CrawlMode = true; modeG = g;
                if (g.aiLogic != null && !(g.aiLogic.currentBehaviour is CW)) Carry.Instance.SwitchToIdle(g);
                StartCrawl(g);
                Plugin.Log.LogInfo("crawl mode ON");
                return;
            }
            CrawlMode = false;
            if (modeG != null && crawls.TryGetValue(modeG, out var c)) c.WantStop = true;
            if (modeG != null && modeG.aiLogic != null && modeG.aiLogic.currentBehaviour is CW cw) cw.State(CW.BehaviourState.Pause);
            Plugin.Log.LogInfo("crawl mode OFF: standing up");
        }

        /// <summary>Every frame: limbs follow the crawl; the loop runs only while she is actually moving.</summary>
        private static void ModeTick()
        {
            var g = modeG;
            if (g == null || !crawls.TryGetValue(g, out var c)) { if (!CrawlMode) modeG = null; return; }
            if (!CrawlMode)
            {
                if (!c.Done) return;
                crawls.Remove(g);
                CrawlAnim.Limbs(g, false);
                if (g.aiLogic != null) Carry.Instance.SwitchToIdle(g);
                modeG = null;
                return;
            }
            var ik = g.giantessIK;
            ik.leftFootIK.nextStepState = ik.rightFootIK.nextStepState = ik.leftHandIK.nextStepState = ik.rightHandIK.nextStepState = FollowingStepState.FollowingAnimation;
            g.aiLogic.hintIKTarget = 0f;
            c.Hold = !(g.aiLogic.currentBehaviour is CW cw && cw.state == CW.BehaviourState.Crawling && cw.giantessPath != null && !cw.giantessPath.IsFinished());
        }

        /// <summary>Small enough to crawl through a gate (and too small to step over the walls).</summary>
        internal static bool Small(Giantess g) =>
            Plugin.GateWalkOn.Value && g != null && g.scale <= Plugin.CrawlMaxScale.Value
            && g.dialogue != null && g.dialogue.character == CharacterType.Akipo
            && SetupManager.Instance != null && !SetupManager.Instance.isLobby;

        /// <summary>Small, but big enough that the gate arch is too low for her upright (under ~8 m she walks through).</summary>
        /// <summary>Off the path network: walk to the nearest path node.</summary>
        internal static void ToPath(Giantess g, string why)
        {
            var node = g != null ? NodeTags.GetClosestTransform("AINode", g.GetPosition()) : null;
            if (node == null) return;
            WalkTo(g, node.position);
            Plugin.Log.LogInfo($"{why}: off the paths, walking {Vector3.Distance(g.GetPosition(), node.position):0.0} m to the nearest path node");
        }

        /// <summary>Walk straight to a point (the game's own walk-to-target of StompWalking), now.</summary>
        internal static void WalkTo(Giantess g, Vector3 pos)
        {
            var ai = g != null ? g.aiLogic : null;
            var w = g != null ? g.gtsBehWalkingScript : null;
            if (ai == null || w == null) return;
            if (ai.currentBehaviour == w) w.State(GiantessBehaviourStompWalking.BehaviourState.Finished);
            ai.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)pos));   // ReceivePayload(Vector3) = walk to that point
        }

        private static int blockMask = -1;
        internal static string Blocker;

        /// <summary>Nothing (house, wall) between her and the point, at knee, waist and head height.</summary>
        internal static bool Clear(Giantess g, Vector3 to)
        {
            if (blockMask < 0) blockMask = ~(LayerMask.GetMask("Item", "ItemColliders") | 512);
            Vector3 from = g.GetPosition();
            float h = Mathf.Max(0.5f, Carry.HeadHeight(g));
            foreach (float f in new[] { 0.5f, 0.9f })
            {
                Vector3 a = from + Vector3.up * h * f, b = new Vector3(to.x, a.y, to.z);
                foreach (var hit in Physics.RaycastAll(a, b - a, Vector3.Distance(a, b), blockMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.GetComponentInParent<Giantess>() != null || hit.collider.GetComponentInParent<PlayerDriver>() != null || hit.collider.GetComponentInParent<CharacterController>() != null) continue;
                    if (hit.normal.y > 0.5f) continue;   // ground, a slope: not a wall
                    Blocker = $"{hit.collider.name} (layer {LayerMask.LayerToName(hit.collider.gameObject.layer)}) {hit.distance:0.0} m";
                    return false;
                }
            }
            return true;
        }

        internal static bool MustCrawl(Giantess g) => Small(g) && g.scale >= Plugin.CrawlMinScale.Value;

        // ---- give the mission giantess the path-following walk back ----
        [HarmonyPatch(typeof(GiantessAI), "Awake"), HarmonyPostfix]
        private static void AddCasualWalking(GiantessAI __instance)
        {
            if (SetupManager.Instance == null || SetupManager.Instance.isLobby || __instance.typeToBehaviour == null) return;
            if (__instance.typeToBehaviour.ContainsKey(typeof(CW))) return;
            var host = __instance.behaviours != null && __instance.behaviours.Length > 0 ? __instance.behaviours[0].gameObject : __instance.gameObject;
            var cw = host.AddComponent<CW>();
            __instance.behaviours = __instance.behaviours.Append(cw).ToArray();
            __instance.typeToBehaviour[typeof(CW)] = cw;
            Plugin.Log.LogInfo("CasualWalking added to the mission giantess");
        }

        // ---- small: path walk; large: the game's own stomp walk ----
        [HarmonyPatch(typeof(GiantessBehaviourStompWalking), nameof(GiantessBehaviourStompWalking.CanBeSelected)), HarmonyPostfix]
        private static void NoStompWhenSmall(GiantessAI giantessAI, ref bool __result)
        {
            // off the network (e.g. arriving from outside the walls) she keeps the straight stomp walk
            if (__result && Roams(giantessAI.giantess) && giantessAI.GetBehaviour(typeof(CW)) != null && OnNetwork(giantessAI.giantess)) __result = false;
        }

        [HarmonyPatch(typeof(CW), nameof(CW.CanBeSelected)), HarmonyPostfix]
        private static void CasualOnlyWhenSmall(GiantessAI giantessAI, ref bool __result)
        {
            if (__result && (!Roams(giantessAI.giantess) || !OnNetwork(giantessAI.giantess) || (Follow && PlayerElsewhere && CloseToPlayer(giantessAI.giantess)))) __result = false;
        }

        // The game's CasualWalking always heads for the northmost node, and its path search crashes when the target
        // lies in another (unconnected) part of the path network. Pick a random node she can actually reach.
        [HarmonyPatch(typeof(CW), nameof(CW.BehaviourStart)), HarmonyPrefix]
        private static void StartPre() => pickingTarget = true;

        [HarmonyPatch(typeof(CW), nameof(CW.BehaviourStart)), HarmonyFinalizer]
        private static System.Exception StartPost(CW __instance, System.Exception __exception)
        {
            pickingTarget = false;
            if (__exception == null && __instance.giantessPath != null)
            {
                var path = __instance.giantessPath;
                int gates = path.lines.Count(l => l is GiantessAnimationLine);
                LastPath = $"{path.length:0} long, {gates} gate(s)";
                Plugin.Log.LogInfo($"walk path: {path.lines.Count} lines, {path.length:0} long, {gates} gate(s) on the way");
                return null;
            }
            LastPath = "no path";
            Plugin.Log.LogWarning("CasualWalking could not find a path: " + (__exception?.Message ?? "no path"));
            __instance.giantessPath = null;
            __instance.State(CW.BehaviourState.Finished);
            return null;   // swallowed: she simply picks another behaviour
        }

        [HarmonyPatch(typeof(NodeTags), nameof(NodeTags.GetTransforms)), HarmonyPostfix]
        private static void RandomTarget(string tag, ref List<Transform> __result)
        {
            if (!pickingTarget || tag != "AINode") return;
            var g = GiantessManager.GetFirstGiantess;
            Vector3? target = null;
            if (g != null)
            {
                if ((ComeHere || (Follow && PlayerElsewhere)) && PlayerDriver.LocalPlayer != null)
                {
                    target = NearestReachable(g.GetPosition(), Goal ?? PlayerDriver.GetPlayerPosition());
                    Goal = null;
                    if (ComeHere) Plugin.Log.LogInfo("coming to you");
                    ComeHere = false;
                }
                else target = PickReachable(g.GetPosition(), inZone: Follow);   // with the player: free roam inside the zone
            }
            if (target == null) return;
            if (dummy == null) { dummy = new GameObject("Manabound.WalkTarget").transform; Object.DontDestroyOnLoad(dummy.gameObject); }
            dummy.position = target.Value;
            __result = new List<Transform> { dummy };
        }

        private static Transform dummy;

        private static GiantessGraphPathfinding.GraphPathfinding Graph => GiantessPathfinding.Instance != null ? GiantessPathfinding.Instance.pathfinding : null;

        /// <summary>A path segment near this position (the same 25-unit search the game uses), or null when off the network.</summary>
        private static GiantessGraphPathfinding.GraphPath NearPath(Vector3 pos)
        {
            var pf = Graph;
            if (pf == null) return null;
            pos.y = 0f;
            GiantessGraphPathfinding.GraphPath best = null; float bd = float.MaxValue;
            foreach (var gp in pf.graphPathQuadTree.GetIntersections(new Bounds(pos, Vector3.one * 25f)))
            {
                float d = Mathf.Min(Flat(gp.nodeA.position - pos), Flat(gp.nodeB.position - pos));
                if (d < bd) { bd = d; best = gp; }
            }
            return best;
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude; }

        internal static bool OnNetwork(Giantess g) => NearPath(g.GetPosition()) != null;

        /// <summary>All nodes reachable from here; zoneOnly: without crawling through a gate (the walled area).</summary>
        private static HashSet<GiantessGraphPathfinding.GraphNode> Reachable(Vector3 from, bool zoneOnly = false)
        {
            var start = NearPath(from);
            if (start == null) return null;
            var seen = new HashSet<GiantessGraphPathfinding.GraphNode> { start.nodeA, start.nodeB };
            var queue = new Queue<GiantessGraphPathfinding.GraphNode>(seen);
            while (queue.Count > 0)
                foreach (var (n, link) in queue.Dequeue().connections)
                    if (!(zoneOnly && link.HasAnimation) && seen.Add(n)) queue.Enqueue(n);
            return seen;
        }

        /// <summary>The reachable node closest to the player.</summary>
        private static Vector3? NearestReachable(Vector3 from, Vector3 player)
        {
            var seen = Reachable(from);
            if (seen == null || seen.Count == 0) return null;
            return seen.OrderBy(n => Flat(n.position - player)).First().position;
        }

        /// <summary>Is the player outside her zone? (the network node nearest the player is not in her walled area)</summary>
        internal static bool IsPlayerElsewhere(Giantess g)
        {
            if (PlayerDriver.LocalPlayer == null) return false;
            var zone = Reachable(g.GetPosition(), zoneOnly: true);
            var all = Reachable(g.GetPosition());
            if (zone == null || all == null) return false;
            Vector3 player = PlayerDriver.GetPlayerPosition();
            var nearest = all.OrderBy(n => Flat(n.position - player)).First();
            return !zone.Contains(nearest);
        }

        /// <summary>Following: close enough to the player (or to the point nearest the player) - she waits.</summary>
        internal static bool CloseToPlayer(Giantess g)
        {
            var p = PlayerDriver.LocalPlayer;
            if (p == null) return true;
            Vector3 player = PlayerDriver.GetPlayerPosition();
            float near = Plugin.FollowDistance.Value;
            if (Flat(player - g.GetPosition()) < near * near) return true;
            var t = NearestReachable(g.GetPosition(), player);
            return t == null || Flat(t.Value - g.GetPosition()) < near * near;
        }

        /// <summary>A random node in the same connected part of the network, at least 30 units away.</summary>
        private static Vector3? PickReachable(Vector3 from, bool inZone = false)
        {
            var seen = Reachable(from, inZone);
            if (seen == null) return null;
            var far = seen.Where(n => Flat(n.position - from) > 30f * 30f).ToList();
            if (far.Count == 0) return null;
            return far[Random.Range(0, far.Count)].position;
        }

        [HarmonyPatch(typeof(CW), nameof(CW.OnCustomAnimatorIK)), HarmonyPrefix]
        private static bool NoPathNoIk(CW __instance) => __instance.giantessPath != null;

        // ---- the crawl: her behaviour asks for animator states that no longer exist; play ours instead ----
        [HarmonyPatch(typeof(GiantessBehaviour), nameof(GiantessBehaviour.CrossFadeTargetNormalizedTime)), HarmonyPrefix]
        private static bool CrawlStates(GiantessIK giantessIK, string animationId)
        {
            if (animationId == "Crawl End") return false;   // our stop clip is started by the crawl itself
            if (animationId != "Crawl Start") return true;
            StartCrawl(giantessIK.giantess);
            return false;
        }

        /// <summary>On the gate segment, or close enough before it (CrawlLead metres) so she is down before the wall.</summary>
        private static bool GateAhead(GiantessPath p)
        {
            bool Gate(GiantessLine l) => l is GiantessAnimationLine al && al.animationName == "Crawl Start";
            var cur = p.GetCurrentGraphNode();
            if (Gate(cur)) return true;
            int next = p.nodeIndex + 1;
            return !p.IsFinished(next) && Gate(p.GetCurrentGraphNode(next)) && cur.length - cur.distanceTraveled < Plugin.CrawlLead.Value;
        }

        private static readonly Dictionary<Giantess, (Vector3 pos, Vector3 dir)> wallExit = new Dictionary<Giantess, (Vector3, Vector3)>();
        private static int wallMask = -1;

        /// <summary>Gates without a crawl segment: her path itself runs through a low arch. A ray at arch-top height
        /// along the path hits the wall above the opening; crawl until she is past its far side.</summary>
        private static bool WallAhead(Giantess g, GiantessPath p)
        {
            if (wallMask < 0) wallMask = LayerMask.GetMask("Walls");
            float lead = Plugin.CrawlLead.Value;
            var cur = p.GetCurrentGraphNode();
            var from = g.GetPosition();
            var dir = cur.direction; dir.y = 0f;
            float rem = cur.length - cur.distanceTraveled;
            if (!Probe(from, dir.normalized, Mathf.Min(rem, lead), out var hit))
            {
                int next = p.nodeIndex + 1;
                if (rem >= lead || p.IsFinished(next)) return false;
                var nl = p.GetCurrentGraphNode(next);
                dir = nl.direction; dir.y = 0f;
                if (!Probe(nl.startPosition, dir.normalized, lead - rem, out hit)) return false;
            }
            dir.Normalize();
            // far face of the wall: cast back from beyond it
            var beyond = hit.point + dir * 30f;
            var exit = Physics.Raycast(beyond, -dir, out var back, 30f, wallMask) ? back.point : hit.point + dir * 3f;
            exit.y = from.y;
            wallExit[g] = (exit + dir * Plugin.CrawlExit.Value, dir);
            Plugin.Log.LogInfo($"wall arch ahead ({hit.collider.name}): crawling");
            return true;
        }

        private static bool Probe(Vector3 from, Vector3 dir, float len, out RaycastHit hit)
        {
            var o = from; o.y = from.y + Plugin.ArchHeight.Value;
            if (!Physics.Raycast(o, dir, out hit, len, wallMask)) return false;
            // an arch has an opening below: a ray at knee height must pass the wall, otherwise it is a solid wall/corner
            var low = from; low.y = from.y + 1.5f;
            return !Physics.Raycast(low, dir, hit.distance + 6f, wallMask);
        }

        private static void StartCrawl(Giantess g)
        {
            if (crawls.ContainsKey(g)) return;
            g.animator.CrossFadeInFixedTime("Idle", 0.3f);   // underneath the crawl; her behaviour waits for Idle at the end
            var c = new CrawlAnim(g.animator) { StandUp = () => CrawlAnim.Reground(g) };
            c.Begin();
            crawls[g] = c;
            CrawlAnim.Limbs(g, true);
            Plugin.Log.LogInfo($"gate crawl start at {g.GetPosition()}");
        }

        [HarmonyPatch(typeof(CW), nameof(CW.BehaviourUpdate)), HarmonyPrefix]
        private static bool Update(CW __instance, GiantessAI giantessAI)
        {
            var g = giantessAI.giantess;
            if (__instance.giantessPath == null) { __instance.State(CW.BehaviourState.Finished); return false; }
            if (CrawlMode && g == modeG)
            {
                // all fours the whole way: no standing turns, no stand-up at gates; done when the path ends
                if (__instance.state <= CW.BehaviourState.TurningToAnimation) __instance.State(CW.BehaviourState.Crawling);
                if (__instance.state == CW.BehaviourState.FinishCrawling) { __instance.giantessPath.CalculateNextEndPath(); __instance.State(CW.BehaviourState.Crawling); }
                if (__instance.state == CW.BehaviourState.Crawling && __instance.giantessPath.IsFinished()) __instance.State(CW.BehaviourState.Finished);
                return true;
            }
            // The game only stops for the gate when both feet happen to be planted at that moment; while walking
            // that rarely lines up, so she walked through. Start the crawl as soon as her path enters the gate segment.
            if (!crawls.ContainsKey(g) && __instance.state == CW.BehaviourState.Walking && __instance.giantessPath != null
                && !__instance.giantessPath.IsFinished() && MustCrawl(g)
                && (GateAhead(__instance.giantessPath) || WallAhead(g, __instance.giantessPath)))
            {
                __instance.State(CW.BehaviourState.Crawling);
                StartCrawl(g);
            }
            if (!crawls.TryGetValue(g, out var c)) return true;
            bool wallDone = wallExit.TryGetValue(g, out var ex) && (Vector3.Dot(g.GetPosition() - ex.pos, ex.dir) > 0f
                || __instance.giantessPath.IsFinished() || __instance.stateTime > 20f);   // safety: never crawl forever
            if (__instance.state == CW.BehaviourState.Crawling && __instance.giantessPath != null
                && (wallExit.ContainsKey(g) ? wallDone : __instance.giantessPath.nextEndPath.Finished()))
            {
                c.WantStop = true;
                __instance.State(CW.BehaviourState.FinishCrawling);
                Plugin.Log.LogInfo("gate crawl: through, standing up");
            }
            if (__instance.state == CW.BehaviourState.FinishCrawling)
            {
                c.WantStop = true;
                if (!c.Done)
                {
                    // the loop finishes its cycle before the stop clip: keep crawling forward meanwhile, not in place
                    if (c.Current == CrawlAnim.Step.Loop && g.allowMovement && !__instance.giantessPath.IsFinished())
                    {
                        var pos = __instance.giantessPath.ProcessGraphNode(Time.deltaTime * g.GetMovementSpeed).position;
                        pos.y = g.GetPosition().y;
                        g.SetPosition(pos);
                    }
                    return false;   // she stands up in place; her behaviour continues once the stop clip is over
                }
                crawls.Remove(g);
                wallExit.Remove(g);
                CrawlAnim.Limbs(g, false);
            }
            return true;
        }

        [HarmonyPatch(typeof(CW), nameof(CW.BehaviourEnd)), HarmonyPostfix]
        private static void End(GiantessAI giantessAI)
        {
            var g = giantessAI.giantess;
            if (g == modeG) return;   // crawl mode keeps the pose between walks
            if (!crawls.TryGetValue(g, out var c)) return;
            c.End();
            crawls.Remove(g);
            wallExit.Remove(g);
            CrawlAnim.Limbs(g, false);
        }

        /// <summary>Advances the crawl clips every frame (called from the plugin's host object).</summary>
        internal static void Tick(float dt)
        {
            foreach (var c in crawls.Values) c.Update(dt);
            ModeTick();
            TurnWatchdog(dt);
        }

        private static float turning;
        /// <summary>The game only leaves Turning when the turn is done AND both feet are grounded;
        /// after an interrupted walk this can hang forever. Force the march after a few seconds.</summary>
        private static Vector3 lastPos;
        private static float still;
        private static void TurnWatchdog(float dt)
        {
            var g = GiantessManager.GetFirstGiantess;
            var cw = g != null && g.aiLogic != null ? g.aiLogic.currentBehaviour as CW : null;
            StillWatchdog(g, cw, dt);
            if (cw == null || cw.state != CW.BehaviourState.Turning || cw.giantessPath == null) { turning = 0f; return; }
            if ((turning += dt) < 3f) return;
            turning = 0f;
            var t = Traverse.Create(cw);
            cw.State(CW.BehaviourState.Walking);
            t.Field("advancedOverrideAnimationId").SetValue(t.Method("CrossFadeToRandomMarchAnimatorState", g.giantessIK).GetValue());
            t.Field("advancedOverrideBlendValueAtStart").SetValue(false);
            Plugin.Log.LogInfo("turn stuck: forcing walk");
        }

        /// <summary>Walking (not crawling) but not getting anywhere for 4 s, e.g. called back right after a crawl:
        /// log why, and if her path starts at the gate, start the crawl.</summary>
        private static void StillWatchdog(Giantess g, CW cw, float dt)
        {
            if (cw == null || cw.giantessPath == null || crawls.ContainsKey(g) || cw.giantessPath.IsFinished()
                || (g.GetPosition() - lastPos).sqrMagnitude > 0.25f || cw.state == CW.BehaviourState.Turning)
            { if (g != null) lastPos = g.GetPosition(); still = 0f; return; }
            if ((still += dt) < 4f) return;
            still = 0f;
            var cur = cw.giantessPath.GetCurrentGraphNode();
            Plugin.Log.LogInfo($"stuck in {cw.state}, line {cw.giantessPath.nodeIndex} {(cur as GiantessAnimationLine)?.animationName ?? "walk"} {cur.distanceTraveled:F1}/{cur.length:F1}, allowMovement {g.allowMovement}");
            if (MustCrawl(g) && (GateAhead(cw.giantessPath) || WallAhead(g, cw.giantessPath)))
            {
                cw.State(CW.BehaviourState.Crawling);
                StartCrawl(g);
            }
            else if (cw.state == CW.BehaviourState.Pause || !g.allowMovement)
            {   // blocked (e.g. by a statue): give up this walk, she idles and the next waypoint / follow starts fresh
                Goal = null; ComeHere = false;
                Carry.Instance?.SwitchToIdle(g);
                Plugin.Log.LogInfo("stuck: walk dropped, idling");
            }
        }

        [HarmonyPatch(typeof(Giantess), nameof(Giantess.GetMovementSpeed), MethodType.Getter), HarmonyPostfix]
        private static void CrawlFaster(Giantess __instance, ref float __result)
        {
            if (crawls.ContainsKey(__instance)) __result *= Plugin.CrawlMoveSpeed.Value;
        }
    }

    internal class GateWalkTicker : MonoBehaviour
    {
        private float check;

        /// <summary>F7: she stops what she does (unless crawling) and walks to the player.</summary>
        private static void CallHer() => CallHer(true);
        private static float lastComeLine;
        private static void CallHer(bool talk)
        {
            var g = Walker() ?? GiantessManager.GetFirstGiantess;
            var ai = g != null ? g.aiLogic : null;
            if (ai == null) return;
            if (g.scale * 30f >= 90f) { Plugin.Log.LogInfo("come here: not from 90 m on (normal play)"); return; }
            if (!GateWalk.Small(g))
            {
                // too big for the paths: she steps over walls, so straight to you
                var me = PlayerDriver.GetPlayerPosition(); var dd = me - g.GetPosition(); dd.y = 0f;
                GateWalk.WalkTo(g, me - dd.normalized * Mathf.Max(2f, Carry.HeadHeight(g)));
                if (talk && Time.time - lastComeLine > 20f) { lastComeLine = Time.time; Talk.Say(g, Talk.ComeLines); }
                Plugin.Log.LogInfo("come here: straight to you");
                return;
            }
            if (!GateWalk.OnNetwork(g))
            {
                // put down off the paths: first walk to the nearest path node, then (next walk) to you
                GateWalk.ComeHere = true;
                GateWalk.ToPath(g, "come here");
                if (talk && Time.time - lastComeLine > 20f) { lastComeLine = Time.time; Talk.Say(g, Talk.ComeLines); }
                return;
            }
            if (GateWalk.IsCrawling(g)) return;
            var cw = ai.GetBehaviour(typeof(GiantessBehaviourCasualWalking));
            if (cw == null) return;
            GateWalk.ComeHere = true;
            // let the AI do a proper transition: finish the current walk, then a fresh one plans towards the player
            if (ai.currentBehaviour == cw) ((CW)cw).State(CW.BehaviourState.Finished);
            ai.QueueBehaviour(new GiantessAI.BehaviourPayload(cw, null));
            if (talk && Time.time - lastComeLine > 20f) { lastComeLine = Time.time; Talk.Say(g, Talk.ComeLines); }
            Plugin.Log.LogInfo("come here");
        }

        private float nextFollow; private Vector3 lastGoal; private bool goalSet;

        /// <summary>Follow inside your zone: when you are a few of her heights away and nothing is in between, she walks
        /// straight after you (re-aimed as you move); blocked (house, wall) she takes the paths (come here).</summary>
        private void DirectFollow()
        {
            if (Time.time < nextFollow) return;
            nextFollow = Time.time + 0.5f;
            var g = Walker() ?? GiantessManager.GetFirstGiantess;
            if (g != followed) { followed = g; goalSet = false; }
            if (g == null || Carry.Active || g.scale * 30f >= 90f || (GateWalk.Small(g) && GateWalk.PlayerElsewhere) || GateWalk.IsCrawling(g) || PlayerLift.Active || CrawlTest.Active || (Indoors.Waiting && g == GiantessManager.GetFirstGiantess) || Feeding.Standing || (g.aiLogic.currentBehaviour is GiantessBehaviourGrow)) { goalSet = false; return; }
            Vector3 me = PlayerDriver.GetPlayerPosition(), her = g.GetPosition();
            Vector3 d = me - her; d.y = 0f;
            float near = Mathf.Max(2f, Carry.HeadHeight(g) * 1.2f);
            if (d.magnitude < near * 1.6f) { goalSet = false; return; }
            Vector3 goal = me - d.normalized * near;
            if (goalSet && Vector3.Distance(goal, lastGoal) < near * 0.5f && g.aiLogic.currentBehaviour == g.gtsBehWalkingScript) return;   // still on its way
            // a small twin has no gate paths: with a house or wall in between she stays (or wanders on her own)
            if (!GateWalk.Akipo(g) && g.scale <= Plugin.CrawlMaxScale.Value && !GateWalk.Clear(g, goal)) { goalSet = false; return; }
            if (GateWalk.Small(g) && !GateWalk.Clear(g, goal))   // bigger she steps over the walls (and houses break)
            {
                // a wall or house in between: never through it; the paths (and their gates) bring her round,
                // off the paths she first walks to the nearest path node
                if (!goalSet || Time.time > blockedRetry)
                {
                    blockedRetry = Time.time + 6f; goalSet = true; lastGoal = goal;
                    Plugin.Log.LogInfo("follow: blocked by " + GateWalk.Blocker + ", taking the paths");
                    if (GateWalk.OnNetwork(g)) CallHer(false); else { GateWalk.ComeHere = true; GateWalk.ToPath(g, "follow"); }
                }
                return;
            }
            lastGoal = goal; goalSet = true;
            GateWalk.WalkTo(g, goal);
        }
        private float blockedRetry;
        private Giantess followed;

        /// <summary>The one who follows / comes when called: below 90 m and able to walk. With the twins not always the first.</summary>
        private static Giantess Walker()
        {
            var gm = GiantessManager.Instance; if (gm == null) return null;
            foreach (var x in gm.giantesses) if (x != null && x.aiLogic != null && x.scale * 30f < 90f && !Weak.IsWeak(x) && Weak.StoryFor(x)) return x;
            return null;
        }

        private void Update()
        {
            if (Plugin.InLobby) return;   // missions only
            GateWalk.Tick(Time.deltaTime);
            if (Weak.On && Walker() == null) return;   // too weak to walk: no follow / come here
            if (Input.GetKeyDown(Plugin.ComeKey.Value)) { Indoors.Called = true; CallHer(); }
            if (Input.GetKeyDown(Plugin.FollowKey.Value))
            {
                GateWalk.Follow = !GateWalk.Follow;
                GateWalk.FollowOff = !GateWalk.Follow;
                GateWalk.PlayerElsewhere = false;
                Plugin.Log.LogInfo("follow " + (GateWalk.Follow ? "ON" : "OFF"));
            }
            // after the small-size story she follows you by default below 90 m (F6 turns it off), so her magic leaks less
            if (!GateWalk.Follow && !GateWalk.FollowOff && (Weak.StoryRun || GiantessManager.Instance != null && GiantessManager.Instance.giantesses.Any(x => x != null && !GateWalk.Akipo(x) && Weak.StoryFor(x))) && !Carry.Active)
            {
                var gf = Walker();
                if (gf != null && gf.scale * 30f < 90f) { GateWalk.Follow = true; Plugin.Log.LogInfo("follow ON (default)"); }
            }
            if (GateWalk.Follow) DirectFollow();
            // following and idling while the player has moved away: get going (don't wait out her idle)
            if (!GateWalk.Follow || (check -= Time.deltaTime) > 0f) return;
            check = 1f;
            var g = GiantessManager.GetFirstGiantess;
            bool was = GateWalk.PlayerElsewhere;
            GateWalk.PlayerElsewhere = g != null && GateWalk.Small(g) && GateWalk.IsPlayerElsewhere(g);
            if (was != GateWalk.PlayerElsewhere) Plugin.Log.LogInfo(GateWalk.PlayerElsewhere ? "player left her zone: following" : "player in her zone: free roam");
            if (!GateWalk.PlayerElsewhere) return;
            if (!was) Talk.Say(g, Talk.FollowLines);
            var ai = g != null ? g.aiLogic : null;
            if (ai == null || !GateWalk.Small(g) || GateWalk.IsCrawling(g) || ai.IsCurrentBehaviourMovementType() || ai.nextBehaviourQueue.behaviour != null) return;
            if (!(ai.currentBehaviour is GiantessBehaviourStandIdle) || GateWalk.CloseToPlayer(g) || !GateWalk.OnNetwork(g)) return;
            var cw = ai.GetBehaviour(typeof(GiantessBehaviourCasualWalking));
            if (cw != null) ai.QueueBehaviour(new GiantessAI.BehaviourPayload(cw, null));
        }
    }
}
