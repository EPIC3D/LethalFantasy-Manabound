using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>Story start / revive: below WeakBelow (m) she is too weak to walk. She sits and waits; the player carries
    /// her (lift key) until she has grown past it. Dying can take her below the mission minimum (down to StartScale);
    /// she then wakes up sitting next to the player instead of somewhere far away. The mission start is the same scene.</summary>
    internal class Weak : MonoBehaviour
    {
        private static ConfigEntry<float> below;
        private static ConfigEntry<string> spot;
        private static ConfigEntry<bool> wakeScene, sceneOnce, sceneSeen;
        private static ConfigEntry<float> lapHold;
        private static ConfigEntry<float> lapDark;
        private static ConfigEntry<string> lapCam;
        private static ConfigEntry<bool> freeLook;
        private static ConfigEntry<string> sayNotice, askWhat, sayWhat, askReady, askRest, sayIdle, askOk, sayWeak, askWhy, sayWhy, askCarry, sayCarry;
        private static ConfigEntry<float> restSec, idleSec, aloneDist, aloneSec;
        private static ConfigEntry<string> sayAlone;
        private static float restUntil, nextIdle;
        // the wake-up talk: 0 regaining strength, 1 she notices you, 2 "what happened", 3 her answer, 4 "yes",
        // 5 getting up, 6 she explains (sad, crying), 7 "carry you?", 8 her answer, then you are free
        private static int stage;
        private static readonly System.Collections.Generic.Queue<(string, DialogueExpression)> lines = new System.Collections.Generic.Queue<(string, DialogueExpression)>();
        private static bool asked;

        private static void Queue(string items, DialogueExpression face = DialogueExpression.OpenSmile)
        { foreach (var it in items.Split('|')) if (!string.IsNullOrWhiteSpace(it)) lines.Enqueue((it, face)); }

        /// <summary>Feeds the queued lines one by one; true when all are said.</summary>
        private static bool Pump(Giantess g)
        {
            var dm = DialogueManager.Instance;
            if (dm == null) return true;
            if (dm.IsInProgress) return false;
            if (lines.Count == 0) return true;
            var (it, face) = lines.Dequeue();
            Talk.Line(g, it, face);
            return false;
        }

        /// <summary>Your answer bubbles (the game's dialogue choices, up to 3); a click moves the talk to that stage.</summary>
        private static void Ask(Giantess g, params (string text, int next)[] opts)
        {
            var p = DialoguePromptManager.Instance;
            if (p == null) { stage = opts[0].next; return; }
            asked = true;
            p.RestartDialogue();
            foreach (var o in opts)
            {
                var (text, next) = o;
                p.AddDialogue(text, () => { p.DisableDialogue(); asked = false; stage = next; nextIdle = Time.time + idleSec.Value; Plugin.Log.LogInfo("weak: you: " + text); });
            }
            p.ShowDialogue(g);
        }

        /// <summary>While you take your time she says something now and then (no answer needed).</summary>
        private static void Idle(Giantess g)
        {
            if (Time.time < nextIdle || lines.Count > 0 || DialogueManager.Instance == null || DialogueManager.Instance.IsInProgress) return;
            nextIdle = Time.time + idleSec.Value;
            var all = sayIdle.Value.Split('|');
            if (all.Length > 0) lines.Enqueue((all[Random.Range(0, all.Length)], DialogueExpression.OpenSmile));
        }
        private static ConfigEntry<string> lapTilt;
        private static bool onHand, gameCam;
        private static float eyeH = 1.6f;
        private static Vector3 palm, riseFromPos, riseFeet, viewPos;
        private static Quaternion riseFromRot, riseLevel, viewRot;
        private static float rise = -1f;
        private static bool standing, armsWere = true;
        private static float growTo;
        private static Transform camT;
        private static Vector3 camLocalPos;
        private static Quaternion camLocalRot;
        private const float RiseTime = 3f;
        private static bool palmSet;
        private static float black;
        internal static bool WakePending;
        internal static bool StoryRun;   // the wake-up scene ran on this mission: the hidden bonus (rides on her) is open
        private static float lapT = -1f;
        private static Transform anchor, cam;
        internal static bool InLap => lapT >= 0f;
        internal static void Bind(ConfigFile cfg)
        {
            twins = cfg.Bind("Weak", "TwinsToo", true, "The small-size story also for the twins (the one who killed you shrinks). false = Akipo only.");
            below = cfg.Bind("Weak", "WeakBelow", 4f, "Below this height (m) she cannot walk: she sits and waits to be carried.");
            spot = cfg.Bind("Weak", "WakeSpot", "0.9,1.3", "Where she sits when you wake up: right,forward of you (m).");
            wakeScene = cfg.Bind("Weak", "WakeScene", true, "Mission start and revive while small: you wake up with your head in her lap, looking up at her.");
            sceneOnce = cfg.Bind("Weak", "WakeSceneOnce", true, "Once you have played the wake-up scene to its end it is skipped from then on: she just sits next to you (as the twins do). false = every time.");
            sceneSeen = cfg.Bind("Weak", "WakeSceneSeen", false, "Set by the mod when you have played the wake-up scene to its end. false = play it once more.");
            lapHold = cfg.Bind("Weak", "LapSeconds", 20f, "Seconds of her caressing until your stamina and health are full again: then Space / W gets you up (by yourself 3 s later).");
            lapDark = cfg.Bind("Weak", "LapDark", 2.5f, "Seconds the screen stays black while she picks you up into her lap.");
            lapTilt = cfg.Bind("Weak", "LapTilt4", "80,5", "Lap view: percent from the sky towards her face (0-100), then degrees back (over your head).");
            sayNotice = cfg.Bind("Weak", "TalkNotice3", "", "Empty: the game's own revive line does it. She notices you are awake (game line ids or English text, | between lines).");
            askWhat = cfg.Bind("Weak", "AskWhat", "What happened?", "Your question in her lap.");
            sayWhat = cfg.Bind("Weak", "TalkWhat3", "ENDGAME_TERRIBLE_RESULT_4_2|ENDGAME_TERRIBLE_RESULT_4_1|EVENT_LAP_WAKEUP_END_4", "Her answer in the lap.");
            askReady = cfg.Bind("Weak", "AskReady", "I'm ready", "Your answer: you get up.");
            askRest = cfg.Bind("Weak", "AskRest", "Need more rest", "Your answer: more caressing (offered again after RestSeconds, then only AskReady).");
            restSec = cfg.Bind("Weak", "RestSeconds", 30f, "Seconds of more rest before only AskReady is offered.");
            sayIdle = cfg.Bind("Weak", "TalkIdle", "EVENT_LAP_FEEL_CALM_2|EVENT_LAP_INTRO_I_2|EVENT_LAP_RAMBLE_1", "Now and then while you wait in her lap (one at random).");
            idleSec = cfg.Bind("Weak", "IdleSeconds", 25f, "Seconds between her idle lines while you wait.");
            askOk = cfg.Bind("Weak", "AskOk", "Are you ok? What happened to you?", "You ask when you are up and she stays down.");
            sayWeak = cfg.Bind("Weak", "TalkWeak", "I didn't have much magic left... bringing you back took all of it, and it hurt so much...|Now I'm too weak to even move. You'll have to go on without me...", "Her answer (crying).");
            askWhy = cfg.Bind("Weak", "AskWhy", "Why did you do this?", "Your question.");
            sayWhy = cfg.Bind("Weak", "TalkWhy", "I didn't want to lose you! So I had to risk it!", "Her answer (crying).");
            askCarry = cfg.Bind("Weak", "AskCarry", "Want me to carry you?", "Your offer.");
            sayCarry = cfg.Bind("Weak", "TalkCarry2", "Y-you would do that for me...? Yes... please, little one", "Her answer (sad but happy); then you are free to move.");
            aloneDist = cfg.Bind("Weak", "AloneDistance", 25f, "Further than this (m) from her while she sits weak: she is alone.");
            aloneSec = cfg.Bind("Weak", "AloneSeconds", 60f, "Alone longer than this: she cries when you come back.");
            sayAlone = cfg.Bind("Weak", "TalkAlone", "I noticed I was alone after a few minutes, then I got really scared", "Said crying when you come back.");
            freeLook = cfg.Bind("Weak", "LapFreeLook2", false, "In her lap you can look around with the mouse (else the camera looks at her face).");
            lapCam = cfg.Bind("Weak", "LapCamera8", "0,0.24,0.06", "Your eyes from the middle between her thighs: right,up,forward (m at the start size, scaled with her).");
        }

        private static bool ours, sceneDone;
        private static string pose = "Sit";
        private float next;
        internal static void ResetState() { WeakShrink.ResetTurns(); StoryRun = false; aloneSince = -1f; liftedOnce = wasLifted = moodSet = wasCarried = faceOn = false; growTo = 0f; standing = false; stage = 0; lines.Clear(); asked = false; rise = -1f; pose = "Sit"; black = 0f; onHand = false; ours = false; sceneDone = false; WakePending = false; lapT = -1f; }

        internal static bool On
        {
            get
            {
                if (Plugin.InLobby || !Plugin.SmallStart.Value) return false;
                var g = GiantessManager.Instance != null ? GiantessManager.GetFirstGiantess : null;
                return g != null && ShrinkAlong.Strength(g) * 30f < below.Value;   // too weak to walk; above it she walks, but you can still carry her (6 m, Brawny 8.5 m)
            }
        }
        /// <summary>This one is too weak to walk (On looks at the first one only; with the twins one may be small, the other big).</summary>
        internal static bool IsWeak(Giantess g) => g != null && !Plugin.InLobby && Plugin.SmallStart.Value && ShrinkAlong.Strength(g) * 30f < below.Value;
        internal static bool AnyWeak { get { var gm = GiantessManager.Instance; if (gm == null) return false; foreach (var x in gm.giantesses) if (IsWeak(x)) return true; return false; } }
        internal static bool Sitting => ours && CrawlTest.Active;

        /// <summary>Sitting / lap poses (with heels her bones end up lower): keep hips and feet out of the ground.</summary>
        private void LateUpdate()
        {
            if (!CrawlTest.Active || Plugin.InLobby || GiantessManager.Instance == null) return;
            var g = CrawlTest.Instance != null ? CrawlTest.Instance.Target : null;   // the posed one, not simply the first
            var an = g != null ? g.animator : null;
            if (an == null || !an.isHuman || g.scale * 30f >= 90f) return;
            var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            var gy = GroundY(g.transform.position);
            if (hips == null || gy == null) return;
            float low = float.MaxValue;
            foreach (var b in new[] { HumanBodyBones.Hips, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg })
            { var t = an.GetBoneTransform(b); if (t != null) low = Mathf.Min(low, t.position.y); }
            float need = gy.Value + g.scale * 30f * 0.03f - low;   // bone centres a little above the surface
            if (need > 0f) hips.position += Vector3.up * need;
        }

        // ---- the others (duo): each one too weak to walk sits as well (our pose system runs one pose; these are their own) ----
        private static readonly Dictionary<Giantess, CrawlAnim> others = new Dictionary<Giantess, CrawlAnim>();
        private static float nextOthers;
        internal static bool OtherSits(Giantess g) => g != null && others.ContainsKey(g);
        internal static void EndOther(Giantess g)
        {
            if (g == null || !others.TryGetValue(g, out var c)) return;
            c.End(); CrawlAnim.Limbs(g, false); others.Remove(g);
        }

        private static readonly Dictionary<Giantess, float> otherGrowTo = new Dictionary<Giantess, float>();

        /// <summary>As GrowSitting, for the ones sitting through Others: full growth bar = she grows right there to the next step.</summary>
        private static void GrowOthers()
        {
            foreach (var x in others.Keys)
            {
                var gr = x != null ? x.growth : null;
                if (gr == null || ShrinkAlong.Tiny(x) || otherGrowTo.ContainsKey(x) || gr.growthMaxCharge <= 0f || gr.growthCharge < gr.growthMaxCharge) continue;
                gr.growthCharge -= gr.growthMaxCharge;
                gr.wantsToGrowTrigger = false;
                otherGrowTo[x] = Indoors.NextStep(x.scale);
                Plugin.Log.LogInfo($"weak: {x.name} full growth bar while sitting: growing to {otherGrowTo[x] * 30f:0.0} m");
            }
            if (otherGrowTo.Count == 0) return;
            foreach (var kv in otherGrowTo.ToList())
            {
                var x = kv.Key;
                if (x == null) { otherGrowTo.Remove(x); continue; }
                if (ShrinkAlong.Tiny(x)) continue;
                x.scale = Mathf.MoveTowards(x.scale, kv.Value, Mathf.Max(0.01f, kv.Value * 0.25f) * Time.deltaTime);
                x.UpdateScale();
                if (x.scale >= kv.Value) { otherGrowTo.Remove(x); Plugin.Log.LogInfo($"weak: {x.name} grown to {x.scale * 30f:0.0} m"); }
            }
        }

        private static void Others()
        {
            if (!Plugin.InLobby) GrowOthers();
            var gm = GiantessManager.Instance;
            if (others.Count > 0) foreach (var kv in others.ToList())
            {
                var x = kv.Key;
                if (x == null) { kv.Value.End(); others.Remove(x); continue; }   // gone with a revive
                if (ShrinkAlong.Strength(x) * 30f >= below.Value) kv.Value.WantStop = true;   // strong enough: she gets up
                if (kv.Value.Update(Time.deltaTime)) continue;
                CrawlAnim.Limbs(x, false); Carry.Instance.SwitchToIdle(x); others.Remove(x);
                Plugin.Log.LogInfo($"weak: {x.name} gets up");
            }
            if (gm == null || Plugin.InLobby || Time.time < nextOthers || gm.giantesses.Count < 2) return;
            nextOthers = Time.time + 0.3f;
            foreach (var x in gm.giantesses)
            {
                if (x == null || x.animator == null || !StoryFor(x)) continue;
                if (others.ContainsKey(x)) { Reground(x); continue; }
                if (ShrinkAlong.Strength(x) * 30f >= below.Value || PlayerLift.Holds(x) || (CrawlTest.Active && CrawlTest.Instance != null && CrawlTest.Instance.Target == x)) continue;
                if (x == gm.giantesses[0]) continue;   // the first one sits through the main weak logic
                if (x.aiLogic != null && x.aiLogic.currentBehaviour is GiantessBehaviourGrow) continue;
                var a = x.animator;
                AnimationClip i = CrawlTest.Clip(a, "Sit Intro"), l = CrawlTest.Clip(a, "Sit Loop"), o = CrawlTest.Clip(a, "Sit Outro");
                if (i == null || l == null || o == null) continue;
                var c = new CrawlAnim(a, i, l, o);
                var xx = x; c.StandUp = () => CrawlAnim.Reground(xx);
                Carry.Instance.SwitchToIdle(x);
                CrawlAnim.Limbs(x, true);
                c.Begin();
                others[x] = c;
                Plugin.Log.LogInfo($"weak: {x.name} sits too, too tired to walk");
            }
        }

        private void Update()
        {
            Others();
            if (InLap) { if (Time.time > next) { next = Time.time + 0.3f; var gl = GiantessManager.Instance != null ? GiantessManager.GetFirstGiantess : null; if (gl != null) Reground(gl); } LapUpdate(); return; }
            var g0 = GiantessManager.Instance != null ? GiantessManager.GetFirstGiantess : null;
            if (g0 != null && !Plugin.InLobby) { GrowSitting(g0); Mood(g0); }   // every frame: smooth growth; also finishes one past WeakBelow
            if (Time.time < next) return;
            next = Time.time + 0.3f;
            var g = GiantessManager.Instance != null ? GiantessManager.GetFirstGiantess : null;
            if (g == null || g.animator == null || PlayerDriver.LocalPlayer == null) return;
            if (ours && !CrawlTest.Active) ours = false;
            if (!On)
            {
                if (ours) { CrawlTest.Instance?.Stop(); ours = false; Plugin.Log.LogInfo($"weak: {g.scale * 30f:0.0} m, strong enough: she gets up"); }
                return;
            }
            if (!GateWalk.Akipo(g) && (!sceneDone || WakePending)) { sceneDone = true; WakePending = false; }   // the wake-up (lap) scene is Akipo's only
            if (wakeScene.Value && ((!sceneDone && !Giantess.isRespawning) || WakePending)) { sceneDone = true; WakePending = false; if (sceneOnce.Value && sceneSeen.Value) SkipScene(g); else { WakeScene(g); return; } }
            if (ours && CrawlTest.Active) Reground(g);
            if (ours || CrawlTest.Active || PlayerLift.Active || Carry.Active) return;
            if (g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourGrow) return;
            if (CrawlTest.Instance != null && CrawlTest.Instance.StartPose(pose)) { ours = true; Plugin.Log.LogInfo("weak: she sits, too tired to walk"); }
        }

        private static float aloneSince = -1f, blushUntil;
        private static bool liftedOnce, wasLifted, moodSet, wasCarried, faceOn;
        private static float liftT, nextFace, faceUntil;

        private static void Face(GiantessExpressionManager ex, ExpressionEnum eye, ExpressionEnum mouth, float secs)
        {
            ex.eyeOverride.SetEvent(eye); ex.mouthOverride.SetEvent(mouth);
            faceOn = true; faceUntil = Time.time + secs;
        }

        /// <summary>Weak: sad while she sits on her own; she smiles at you while you carry her or hold food (a blush the
        /// first time you lift her). Left alone a long time, she cries when you come back.</summary>
        private static void Mood(Giantess g)
        {
            var ex = g.expressionManager;
            if (ex == null) return;
            if (!On) { if (faceOn) { ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent(); faceOn = false; } if (moodSet) { ex.eyeOverride.ClearBehaviour(); ex.mouthOverride.ClearBehaviour(); moodSet = false; } aloneSince = -1f; return; }
            var pl = PlayerDriver.LocalPlayer;
            if (pl == null) return;
            if (PlayerLift.Holds(g) && !wasLifted && !liftedOnce) { liftedOnce = true; blushUntil = Time.time + 2.5f; }
            wasLifted = PlayerLift.Holds(g);
            var held = pl.inventoryDriver != null ? pl.inventoryDriver.heldItem : null;
            bool food = held != null && held.properties != null && held.properties.isFoodItem;
            float dist = Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.GetPosition());
            // alone: you went away while she sat here
            if (!PlayerLift.Holds(g) && dist > aloneDist.Value) { if (aloneSince < 0f) aloneSince = Time.time; }
            else if (aloneSince >= 0f)
            {
                if (dist < 4f || PlayerLift.Holds(g))
                {
                    if (Time.time - aloneSince > aloneSec.Value) { Talk.Line(g, sayAlone.Value, DialogueExpression.Cry); Plugin.Log.LogInfo($"weak: alone {Time.time - aloneSince:0} s, she cries"); }
                    aloneSince = -1f;
                }
            }
            if (PlayerLift.Holds(g))
            {
                // in your arms: happy for a moment (a blush the first time), then calm with a passing face now and then;
                // the jump grin of the lift works in between (it needs the face free)
                if (!wasCarried) { wasCarried = true; liftT = Time.time; ex.eyeOverride.ClearBehaviour(); ex.mouthOverride.ClearBehaviour(); nextFace = Time.time + Random.Range(10f, 20f); }
                if (Time.time < blushUntil) Face(ex, ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, 0.3f);
                else if (Time.time - liftT < 4f) Face(ex, ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 0.3f);
                else if (Time.time >= nextFace)
                {
                    nextFace = Time.time + Random.Range(12f, 25f);
                    if (MagicLeak.Empty(g)) Face(ex, ExpressionEnum.Hurt, ExpressionEnum.MouthA, 2f);
                    else
                    {
                        var pick = new[] { (ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile), (ExpressionEnum.Smug, ExpressionEnum.MouthSmile), (ExpressionEnum.Serious, ExpressionEnum.MouthU), (ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile), (ExpressionEnum.Sad, ExpressionEnum.MouthE) };
                        var (e, m) = pick[Random.Range(0, pick.Length)];
                        Face(ex, e, m, 2.2f);
                    }
                }
                else if (faceOn && Time.time > faceUntil) { ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent(); faceOn = false; }
                moodSet = true;
                return;
            }
            if (wasCarried) { wasCarried = false; if (faceOn) { ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent(); faceOn = false; } }
            if (food && dist < 8f) { ex.eyeOverride.SetBehaviour(ExpressionEnum.NeutralAlt); ex.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile); }
            else { ex.eyeOverride.SetBehaviour(ExpressionEnum.Sad); ex.mouthOverride.ClearBehaviour(); }
            moodSet = true;
        }

        /// <summary>In our sitting pose the game never starts a growth spurt: a full growth bar makes her grow right there,
        /// up to the next size step, still sitting.</summary>
        private static void GrowSitting(Giantess g)
        {
            if (ShrinkAlong.Tiny(g)) return;   // small with you in a shrink house: she grows when you are out again
            var gr = g.growth;
            if (growTo > 0f)
            {
                g.scale = Mathf.MoveTowards(g.scale, growTo, Mathf.Max(0.01f, growTo * 0.25f) * Time.deltaTime);
                g.UpdateScale();
                if (g.scale >= growTo) { growTo = 0f; Plugin.Log.LogInfo($"weak: grown sitting to {g.scale * 30f:0.0} m"); }
                return;
            }
            if (!Sitting || gr == null || gr.growthMaxCharge <= 0f || gr.growthCharge < gr.growthMaxCharge) return;
            gr.growthCharge -= gr.growthMaxCharge;
            gr.wantsToGrowTrigger = false;
            growTo = Indoors.NextStep(g.scale);
            Plugin.Log.LogInfo($"weak: full growth bar while sitting: growing to {growTo * 30f:0.0} m");
        }

        /// <summary>She sits right next to the player, turned towards them.</summary>
        internal static void PlaceNextToPlayer(Giantess g)
        {
            Vector3 me = PlayerDriver.GetPlayerPosition();
            Vector3 fwd = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            var p = spot.Value.Split(',');
            float r = 0.9f, f = 1.3f;
            if (p.Length == 2) { float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r); float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f); }
            Vector3 pos = AttachToGroundBase.GetGroundOrMapPosition(me + right * r + fwd * f);
            foreach (var (sr, sf) in new[] { (r, f), (-r, f), (r, -f), (-r, -f), (r * 2f, f * 2f), (-r * 2f, f * 2f) })
            {
                Vector3 c = AttachToGroundBase.GetGroundOrMapPosition(me + right * sr + fwd * sf);
                if (Roomy(c) && !GiantessManager.Instance.giantesses.Any(x => x != null && x != g && (x.transform.position - c).sqrMagnitude < 1f)) { pos = c; break; }   // two placed at once: not into each other
            }
            Vector3 look = me - pos; look.y = 0f;
            g.SetPosition(pos);
            if (look.sqrMagnitude > 0.01f) g.SetRotation(Quaternion.LookRotation(look));
            g.ImmeidateUpdateYPosition();
            Reground(g);
            {
                var gy = GroundY(g.transform.position);
                string hits = "";
                foreach (var h in Physics.RaycastAll(g.transform.position + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Collide))
                    hits += $" [{h.collider.name} L{h.collider.gameObject.layer} y{h.point.y:0.00}{(h.collider.isTrigger ? " trig" : "")}]";
                Plugin.Log.LogInfo($"weak: ground check: her y {g.transform.position.y:0.00}, you y {me.y:0.00}, solid {(gy.HasValue ? gy.Value.ToString("0.00") : "-")}, hits:{hits}");
            }
            Plugin.Log.LogInfo($"weak: placed {Vector3.Distance(me, pos):0.0} m from you ({g.scale * 30f:0.0} m)");
        }

        /// <summary>Wake-up: your head in her lap (she kneels), you look up at her face while the screen brightens.</summary>
        /// <summary>Sitting on dented ground she can sink in: keep her hips on the surface under her.</summary>
        private static float? GroundY(Vector3 at)
        {
            float best = float.MinValue;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 60f, Vector3.down, 120f, 512, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<Giantess>() != null || hit.collider.GetComponentInParent<PlayerDriver>() != null || hit.normal.y < 0.5f) continue;
                if (hit.point.y > best) best = hit.point.y;
            }
            return best > float.MinValue ? best : (float?)null;
        }

        /// <summary>You died under her heel: the ground there is pressed in (a crater, the grass floats above it).
        /// Wake up beside the print instead, where the ground is as high as around it.</summary>
        private static Vector3 OutOfCrater(Vector3 pos)
        {
            var ring = new System.Collections.Generic.List<float>();
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                var y = GroundY(pos + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 20f);
                if (y != null) ring.Add(y.Value);
            }
            var here = GroundY(pos);
            if (ring.Count < 4 || here == null) return pos;
            ring.Sort();
            float level = ring[ring.Count / 2];
            if (here.Value > level - 0.4f) return pos;
            for (float rad = 2f; rad <= 25f; rad += 1f)
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI / 8f;
                    Vector3 c = pos + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rad;
                    var y = GroundY(c);
                    if (y == null || y.Value < level - 0.3f) continue;
                    Plugin.Log.LogInfo($"weak: ground pressed in {level - here.Value:0.0} m here, waking {rad:0} m away beside it");
                    return new Vector3(c.x, y.Value, c.z);
                }
            return pos;
        }

        /// <summary>Nothing solid (a house wall, a fence) where she would sit.</summary>
        private static bool Roomy(Vector3 at)
        {
            foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.4f, at + Vector3.up * 2.2f, 1.1f, ~(512 | LayerMask.GetMask("Item", "ItemColliders")), QueryTriggerInteraction.Ignore))
                if (c.GetComponentInParent<Giantess>() == null && c.GetComponentInParent<PlayerDriver>() == null && c.GetComponentInParent<CharacterController>() == null) return false;
            return true;
        }

        private static bool Solid(Collider c) => c.GetComponentInParent<Giantess>() == null && c.GetComponentInParent<PlayerDriver>() == null && c.GetComponentInParent<CharacterController>() == null;

        /// <summary>Near the start point: open ground (nothing within 5 m), best with trees around, for the wake-up scene.</summary>
        internal static Vector3 Clearing(Vector3 from)
        {
            int mask = ~(512 | LayerMask.GetMask("Item", "ItemColliders"));
            Vector3 best = from; int bestTrees = -1; float bestDist = float.MaxValue;
            for (float rad = 0f; rad <= 45f; rad += 5f)
                for (int i = 0; i < (rad == 0f ? 1 : 12); i++)
                {
                    float a = i * Mathf.PI / 6f;
                    Vector3 c = AttachToGroundBase.GetGroundOrMapPosition(from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rad);
                    bool open = true;
                    foreach (var col in Physics.OverlapSphere(c + Vector3.up * 2f, 5f, mask, QueryTriggerInteraction.Ignore)) if (Solid(col)) { open = false; break; }
                    if (!open) continue;
                    int trees = 0;
                    foreach (var col in Physics.OverlapSphere(c, 14f, ~0, QueryTriggerInteraction.Collide))
                        if (col.name.IndexOf("tree", System.StringComparison.OrdinalIgnoreCase) >= 0) trees++;
                    trees = Mathf.Min(trees, 4);
                    // grass, not the cobbled road: away from her path nodes (they run along the roads)
                    var node = NodeTags.GetClosestTransform("AINode", c);
                    if (node != null && Vector3.Distance(node.position, c) > 8f) trees += 5;
                    if (trees > bestTrees || (trees == bestTrees && rad < bestDist)) { best = c; bestTrees = trees; bestDist = rad; }
                }
            Plugin.Log.LogInfo($"weak: clearing {bestDist:0} m from the start point, score {bestTrees} (5+ = off the road)");
            return best;
        }

        internal static float WeakBelow => below.Value;

        // several of them (the twins): feeding goes in turns; the one whose turn it is wants food and leaks magic
        private static int turn;
        internal static void ResetTurn() { turn = 0; growTo = 0f; otherGrowTo.Clear(); }   // also: no growth step left over from before the revive
        internal static Giantess Turn
        {
            get
            {
                var gm = GiantessManager.Instance;
                if (gm == null || gm.giantesses.Count == 0) return null;
                int n = gm.giantesses.Count;
                if (turn >= n || turn < 0) turn = 0;
                // a big one (90 m on) is not fed: the turn goes to the next one who still needs it
                for (int i = 0; i < n; i++) { int k = (turn + i) % n; if (Feeding.Allowed(gm.giantesses[k])) { turn = k; break; } }
                return gm.giantesses[turn];
            }
        }
        internal static void NextTurn()
        {
            var gm = GiantessManager.Instance;
            if (gm == null || gm.giantesses.Count < 2) return;
            turn = (turn + 1) % gm.giantesses.Count;
            Plugin.Log.LogInfo($"feeding: now {Turn?.name}'s turn");
        }
        private static ConfigEntry<bool> twins;
        /// <summary>The small-size story: Akipo, and the twins unless turned off (only one of them shrinks).</summary>
        internal static bool StoryFor(Giantess g) => g != null && (GateWalk.Akipo(g) || twins.Value);

        internal static void Reground(Giantess g)
        {
            Vector3 p = g.transform.position;
            // the highest surface right above her, at most 5 m (not a roof)
            float best = float.MinValue;
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 5f, Vector3.down, 6f, 512, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<Giantess>() != null || hit.collider.GetComponentInParent<PlayerDriver>() != null || hit.normal.y < 0.5f) continue;
                if (hit.point.y > best) best = hit.point.y;
            }
            if (best > float.MinValue) best -= IndoorFloor.YOff(g);   // the game rests her root there; higher would be pulled down again (a hop every 0.3 s)
            if (best > p.y + 0.05f) { g.transform.position = new Vector3(p.x, best, p.z); Plugin.Log.LogInfo($"weak: sunk {best - p.y:0.00} m, back on the ground"); }
        }

        /// <summary>You know the scene already: she sits next to you right away, everything it unlocks is open.</summary>
        private static void SkipScene(Giantess g)
        {
            if (Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.GetPosition()) > 4f) PlaceNextToPlayer(g);   // after a revive she is already here
            CrawlAnim.Reground(g);   // her feet were planted where she spawned
            GroundAlign.ResetHips(g);
            pose = "Sit";
            StoryRun = true;
            Plugin.Log.LogInfo("weak: wake-up scene seen before, skipped");
        }

        private static void WakeScene(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer;
            PlaceNextToPlayer(g);
            if (CrawlTest.Active) CrawlTest.Instance.Kill();
            if (CrawlTest.Instance == null || !CrawlTest.Instance.StartPose("LapCaress")) { Plugin.Log.LogWarning("weak: no lap pose"); return; }
            ours = true; pose = "Lap";
            if (anchor == null) { anchor = new GameObject("Manabound.Lap").transform; cam = new GameObject("Manabound.LapCam").transform; DontDestroyOnLoad(anchor.gameObject); DontDestroyOnLoad(cam.gameObject); }
            if (Camera.main != null) { eyeH = Camera.main.transform.position.y - PlayerDriver.GetPlayerPosition().y; if (eyeH < 1f || eyeH > 2f) eyeH = 1.5f; }   // the start camera can be anywhere
            Plugin.Log.LogInfo($"weak: your eyes {eyeH:0.00} m above your feet");
            // black while she picks you up: the camera waits at her head
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            anchor.position = cam.position = head != null ? head.position : g.GetPosition();
            pl.SetAltCamStatic(anchor, cam, new PlayerDriver.CameraTransformParameters(1f, 1f));
            if (pl.armsRenderer != null) { armsWere = pl.armsRenderer.enabled; pl.armsRenderer.enabled = false; }   // your first-person arms would hang in our view
            black = 1f; open = 0f; onHand = false; palmSet = false; stage = 0; lines.Clear(); asked = false; standing = false;
            if (Camera.main != null) { camT = Camera.main.transform; camLocalPos = camT.localPosition; camLocalRot = camT.localRotation; }
            lapT = 0f;
            StoryRun = true;
            Plugin.Log.LogInfo("weak: you wake up in her lap");
        }

        /// <summary>After the dark part: your head on her left thigh, looking up at her face.</summary>
        private static void ToHand(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer;
            // the game's own lap scene camera (lobby EventLapAkipo: free look from handTransformDialogue), if she has it
            var ev = g.GetComponentInChildren<GiantessBehaviourEventLapAkipo>(true);
            gameCam = ev != null && ev.handTransformDialogue.playerTransform != null;
            if (gameCam)
            {
                var t = ev.handTransformDialogue.playerTransform;
                Plugin.Log.LogInfo($"weak: game lap camera {t.name} under {(t.parent != null ? t.parent.name : "-")} local {t.localPosition} {t.localEulerAngles}");
                pl.SetAltCamFree(ev.handTransformDialogue, new PlayerDriver.CameraTransformParameters(0.01f, 0.01f));
                pl.ClampXRotation(-80f, 80f);
            }
            else
            {
                Plugin.Log.LogInfo("weak: no game lap camera on this giantess, own camera" + (freeLook.Value ? " (free look)" : ""));
                PlaceCam(g);
                if (freeLook.Value) pl.SetAltCamFree(anchor, null, new PlayerDriver.CameraTransformParameters(0.01f, 0.01f, resetRealRotation: true));
            }
            onHand = true;
            try { pl.deathAnimator.PlayReviveAnimation(pl); } catch (System.Exception e) { Plugin.Log.LogWarning("weak: brighten: " + e.Message); }
            Plugin.Log.LogInfo("weak: head on her left thigh");
            var an = g.animator; var hips = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
            var lf = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            Plugin.Log.LogInfo($"weak: lap heights: root {g.transform.position.y:0.00}, hips {(hips != null ? hips.position.y.ToString("0.00") : "-")}, foot {(lf != null ? lf.position.y.ToString("0.00") : "-")}, terrain {(GroundY(g.transform.position)?.ToString("0.00") ?? "-")}, cam {(Camera.main != null ? Camera.main.transform.position.y.ToString("0.00") : "-")}");
        }

        private static void PlaceCam(Giantess g)
        {
            var a = g.animator;
            Transform lu = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg), ll = a.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
                      ru = a.GetBoneTransform(HumanBodyBones.RightUpperLeg), rl = a.GetBoneTransform(HumanBodyBones.RightLowerLeg), head = a.GetBoneTransform(HumanBodyBones.Head);
            if (lu == null || ll == null || ru == null || rl == null || head == null) return;
            float k = g.scale / TrueSize.StartFor(g);   // offsets are for the start size
            Vector3 off = Vector3.zero;
            var o = lapCam.Value.Split(',');
            if (o.Length == 3) { var c = System.Globalization.CultureInfo.InvariantCulture; var n = System.Globalization.NumberStyles.Float; float.TryParse(o[0], n, c, out off.x); float.TryParse(o[1], n, c, out off.y); float.TryParse(o[2], n, c, out off.z); }
            // between her thighs, halfway along them, raised about a head (about her belly height)
            Vector3 target = (lu.position + ll.position + ru.position + rl.position) * 0.25f + g.transform.rotation * off * k;
            palm = palmSet ? Vector3.Lerp(palm, target, 1f - Mathf.Exp(-4f * Time.deltaTime)) : target;
            palmSet = true;
            Vector3 eye = palm;
            Vector3 look = head.position - eye;
            // the game puts your body on the anchor and your eyes above it: lower the body by your eye height
            anchor.position = eye - Vector3.up * eyeH;
            cam.position = eye;
            // lying on your back: her face is above and behind your head, so "up" on screen points towards her
            // lying across her lap, face up: she is on your right; the view leans 5 degrees from the sky towards her
            Vector3 toHer = look; toHer.y = 0f;
            if (toHer.sqrMagnitude < 0.0001f) toHer = -g.transform.forward;
            toHer.y = 0f; toHer.Normalize();
            Vector3 screenUp = Vector3.Cross(Vector3.up, toHer);   // screen right = towards her
            var tl = lapTilt.Value.Split(',');
            float right = 15f, back = 5f;
            if (tl.Length == 2) { float.TryParse(tl[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out right); float.TryParse(tl[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out back); }
            // "right" = how far from the sky towards her face (0 = straight up, 100 = right at her face)
            Vector3 fwd = Vector3.Slerp(Vector3.up, look.normalized, Mathf.Clamp01(right / 100f)) + screenUp * Mathf.Tan(back * Mathf.Deg2Rad);
            cam.rotation = Quaternion.LookRotation(fwd, screenUp);
            // the player body (anchor) stays upright and only turns: a tilted body tilts the camera a second time
            Vector3 flat = look; flat.y = 0f;   // body turned towards her face
            if (flat.sqrMagnitude < 0.0001f) flat = -g.transform.forward;
            if (flat.sqrMagnitude > 0.0001f) anchor.rotation = Quaternion.LookRotation(flat, Vector3.up);
        }

        // the game blends its static camera from where you were looking before (left / right / elsewhere at random):
        // our lap view is put straight onto the rendering camera, after the game, every frame
        private void OnEnable() => Application.onBeforeRender += ForceView;
        private void OnDisable() => Application.onBeforeRender -= ForceView;
        private static void ForceView()
        {
            if (!onHand || gameCam || cam == null || lapT < 0f) return;
            var c = Camera.main;
            if (c == null) return;
            if (rise >= 0f && !standing) c.transform.SetPositionAndRotation(viewPos, viewRot);
            else c.transform.SetPositionAndRotation(cam.position, cam.rotation);
        }

        private static Texture2D lidEdge;
        private static float open;   // 0 eyes shut .. 1 fully open: grows with your stamina
        private static float nextBlink, blinkT = -1f;

        /// <summary>Waking eyes: two lids open from a narrow slit as your stamina comes back, blinking now and then.</summary>
        private void OnGUI()
        {
            if (lapT < 0f || (black <= 0f && open >= 1f && blinkT < 0f)) return;
            if (lidEdge == null)
            {
                lidEdge = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) lidEdge.SetPixel(0, y, new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, y / 63f)));   // clear at the bottom, black at the top
                lidEdge.Apply();
            }
            float W = Screen.width, H = Screen.height;
            GUI.color = Color.black;
            if (black >= 1f) { GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); GUI.color = Color.white; return; }
            // a blink: shut and open again in 0.35 s
            float b = 1f;
            if (blinkT >= 0f) b = Mathf.Abs(blinkT / 0.175f - 1f);
            float gap = Mathf.Lerp(0.05f, 1.25f, Mathf.SmoothStep(0f, 1f, open)) * b;   // share of the screen height that is open
            float lid = Mathf.Max(0f, H * (1f - gap) * 0.5f);
            float edge = H * 0.12f;
            GUI.color = Color.white;
            // top lid: black, its soft edge below
            if (lid > 0f) { GUI.color = Color.black; GUI.DrawTexture(new Rect(0, 0, W, lid), Texture2D.whiteTexture); GUI.color = Color.white; }
            GUI.DrawTexture(new Rect(0, lid, W, edge), lidEdge, ScaleMode.StretchToFill);   // texture row 0 = bottom: black at the top of this rect
            // bottom lid: mirrored
            if (lid > 0f) { GUI.color = Color.black; GUI.DrawTexture(new Rect(0, H - lid, W, lid), Texture2D.whiteTexture); GUI.color = Color.white; }
            GUI.DrawTextureWithTexCoords(new Rect(0, H - lid - edge, W, edge), lidEdge, new Rect(0, 1, 1, -1));
        }

        private static void Blinks()
        {
            if (blinkT >= 0f) { blinkT += Time.deltaTime; if (blinkT >= 0.35f) blinkT = -1f; return; }
            if (open <= 0.02f || open >= 1f) return;
            if (Time.time >= nextBlink) { blinkT = 0f; nextBlink = Time.time + Mathf.Lerp(1.5f, 5f, open) * Random.Range(0.7f, 1.3f); }   // tired: blinks often
        }

        /// <summary>In her lap until the time is up (or Space / W): you get up and stand in front of her; she stays down.</summary>
        private static void LapUpdate()
        {
            var g = GiantessManager.Instance != null ? GiantessManager.GetFirstGiantess : null;
            var pl = PlayerDriver.LocalPlayer;
            if (g == null || pl == null) { lapT = -1f; rise = -1f; black = 0f; onHand = false; return; }
            lapT += Time.deltaTime;
            if (!onHand && lapT >= lapDark.Value) ToHand(g);
            if (onHand && !gameCam && rise < 0f && !standing) PlaceCam(g);
            if (onHand) black = 0f;
            // you wake up empty: no stamina, health nearly gone; her caressing brings both back slowly
            float k = onHand ? Mathf.Clamp01((lapT - lapDark.Value) / Mathf.Max(1f, lapHold.Value)) : 0f;
            open = rise >= 0f || standing ? 1f : k;   // your sight comes back as your stamina does
            Blinks();
            pl.sprint.charge = pl.sprint.GetMaxCharge * k;
            pl.shield.charge = pl.shield.GetMaxCharge * Mathf.Lerp(0.05f, 1f, k);
            if (!onHand) return;
            var exw = g.expressionManager;
            if (exw != null && stage == 0) { exw.eyeOverride.SetBehaviour(ExpressionEnum.Sad); exw.mouthOverride.SetBehaviour(ExpressionEnum.MouthU); }   // worried until you wake
            if (exw != null && stage == 1 && !asked && lines.Count > 0) { exw.eyeOverride.ClearBehaviour(); exw.mouthOverride.ClearBehaviour(); }
            if (standing) { StandTalk(g, pl); return; }
            if (rise < 0f)
            {
                if (k < 1f) return;
                if (stage == 0) { stage = 1; if (!string.IsNullOrEmpty(sayNotice.Value)) Queue(sayNotice.Value); }
                if ((asked && stage == 3) || stage == 41) Idle(g);   // you take your time (bubbles out, or resting)
                if (!Pump(g) || asked) return;
                if (stage == 1) { Ask(g, (askWhat.Value, 2)); return; }
                if (stage == 2) { stage = 3; Queue(sayWhat.Value); nextIdle = Time.time + idleSec.Value; return; }
                if (stage == 3) { Ask(g, (askReady.Value, 5), (askRest.Value, 4)); return; }
                if (stage == 4) { stage = 41; restUntil = Time.time + restSec.Value; return; }
                if (stage == 41) { if (Time.time >= restUntil) Ask(g, (askReady.Value, 5)); return; }
                if (stage != 5) return;
                // getting up: the view rises from her lap to standing in front of her
                rise = 0f;
                riseFromPos = cam.position; riseFromRot = cam.rotation;
                riseFeet = AttachToGroundBase.GetGroundOrMapPosition(g.GetPosition() + g.transform.forward * Mathf.Max(1.2f, Carry.HeadHeight(g) * 0.6f));
                Vector3 lk = g.GetPosition() - riseFeet; lk.y = 0f;
                riseLevel = Quaternion.LookRotation(lk.sqrMagnitude > 0.01f ? lk : Vector3.forward);
                CrawlTest.Instance?.Stop();   // her put-down (Lap outro); afterwards she sits (plain Sit from now on)
                pose = "Sit";
                Plugin.Log.LogInfo("weak: getting up");
            }
            rise += Time.deltaTime / RiseTime;
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rise));
            Vector3 to = riseFeet + Vector3.up * eyeH;
            viewPos = Vector3.Lerp(riseFromPos, to, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.15f;   // a small arc
            viewRot = Quaternion.Slerp(riseFromRot, riseLevel, e);
            if (rise < 1f) return;
            rise = -1f;
            standing = true; stage = 6;
            cam.position = riseFeet + Vector3.up * eyeH;
            anchor.position = riseFeet; anchor.rotation = riseLevel;
            Plugin.Log.LogInfo("weak: you are up; she stays down (too tired)");
        }

        /// <summary>Standing in front of her, the view on her: she explains (sad, crying), you offer to carry her, she answers;
        /// then the camera is yours again.</summary>
        private static void StandTalk(Giantess g, PlayerDriver pl)
        {
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null) { var lk = head.position - cam.position; if (lk.sqrMagnitude > 0.0001f) cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(lk), 1f - Mathf.Exp(-4f * Time.deltaTime)); }
            if (!CrawlTest.Active && CrawlTest.Instance != null && CrawlTest.Instance.StartPose("Sit")) ours = true;   // after her put-down she sits
            var ex = g.expressionManager;
            if (!Pump(g) || asked) return;
            if (stage == 6) { Ask(g, (askOk.Value, 7)); return; }
            if (stage == 7) { stage = 8; if (ex != null) ex.eyeOverride.SetBehaviour(ExpressionEnum.Sad); Queue(sayWeak.Value, DialogueExpression.Cry); return; }
            if (stage == 8) { Ask(g, (askWhy.Value, 9)); return; }
            if (stage == 9) { stage = 10; Queue(sayWhy.Value, DialogueExpression.Cry); return; }
            if (stage == 10) { Ask(g, (askCarry.Value, 11)); return; }
            if (stage == 11) { stage = 12; if (ex != null) ex.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile); Queue(sayCarry.Value, DialogueExpression.Smile); return; }
            if (stage != 12) return;
            if (ex != null) { ex.eyeOverride.ClearBehaviour(); ex.mouthOverride.ClearBehaviour(); }
            standing = false;
            riseLevel = Quaternion.LookRotation(new Vector3(cam.forward.x, 0f, cam.forward.z).sqrMagnitude > 0.01f ? new Vector3(cam.forward.x, 0f, cam.forward.z) : Vector3.forward);
            rise = -1f;
            lapT = -1f; black = 0f; onHand = false;
            pl.DisableAltCamFree(0.01f);
            pl.Warp(riseFeet + Vector3.up, riseLevel);
            // our view was written onto the rendering camera: give it back its own place (else the game drifts it back later)
            if (camT != null && camT != pl.cameraTransform) { camT.localPosition = camLocalPos; camT.localRotation = camLocalRot; }
            if (pl.cameraTransform != null) pl.cameraTransform.rotation = riseLevel;
            Plugin.Log.LogInfo($"weak: camera given back (render camera {(camT == pl.cameraTransform ? "is" : "is not")} the player camera, local {camLocalPos})");
            if (pl.armsRenderer != null) pl.armsRenderer.enabled = armsWere;
            sceneSeen.Value = true;   // saved: next time without the scene
            Plugin.Log.LogInfo("weak: you get up, she stays down (too tired)");
        }
    }

    /// <summary>Death can take her below the mission minimum (our small sizes), down to StartScale.</summary>
    [HarmonyPatch]
    internal static class WeakShrink
    {
        private static float min;
        // the duo: only one of them shrinks per accident, in turn; the others keep their size and growth bar
        private static readonly Dictionary<CharacterType, (float scale, float charge)> kept = new Dictionary<CharacterType, (float, float)>();
        private static int accidents;
        internal static void ResetTurns() => accidents = 0;
        private static CharacterType? victim;

        private static bool shrinking;
        /// <summary>The one who keeps her size: undo the game's size loss before it is stored, so she respawns at her full size at once.</summary>
        [HarmonyPatch(typeof(GiantessManager), nameof(GiantessManager.UpdateGrowthCache)), HarmonyPrefix]
        private static void Keep(Giantess giantess)
        {
            if (!shrinking || giantess == null || giantess.dialogue == null || !kept.TryGetValue(giantess.dialogue.character, out var k)) return;
            giantess.scale = k.scale;
            if (giantess.growth != null) giantess.growth.growthCharge = k.charge;
        }

        [HarmonyPatch(typeof(SetupManager), nameof(SetupManager.RestartAndShrinkGiantess)), HarmonyFinalizer]
        private static void Done() => shrinking = false;

        [HarmonyPatch(typeof(SetupManager), nameof(SetupManager.RestartAndShrinkGiantess)), HarmonyPrefix]
        private static void Pre(SetupManager __instance)
        {
            ShrinkAlong.RestoreNow();
            shrinking = true;
            kept.Clear(); victim = null;
            var gm0 = GiantessManager.Instance;
            var duo = gm0 != null ? gm0.giantesses.Where(x => x != null && x.dialogue != null && Weak.StoryFor(x)).OrderBy(x => x.dialogue.character.ToString()).ToList() : new List<Giantess>();
            if (duo.Count > 1)
            {
                // the one who killed you shrinks; no giantess to blame (a trap...): they take turns
                if (Killer.Last.HasValue && duo.Any(x => x.dialogue.character == Killer.Last.Value)) victim = Killer.Last.Value;
                else victim = duo[accidents++ % duo.Count].dialogue.character;
                foreach (var x in duo) if (x.dialogue.character != victim) kept[x.dialogue.character] = (x.scale, x.growth != null ? x.growth.growthCharge : 0f);
                Plugin.Log.LogInfo($"revive: this time only {victim} shrinks");
                Killer.Last = null;
            }
            min = __instance.gts_MinScale;
            if (Plugin.SmallStart.Value && GiantessManager.Instance != null && GiantessManager.Instance.giantesses.Any(Weak.StoryFor)) __instance.gts_MinScale = Mathf.Min(min, GiantessManager.Instance.giantesses.Where(Weak.StoryFor).Min(TrueSize.StartFor));   // Akipo only: the twins keep the game's minimum
        }
        [HarmonyPatch(typeof(SetupManager), nameof(SetupManager.RestartAndShrinkGiantess)), HarmonyPostfix]
        private static void Post(SetupManager __instance)
        {
            shrinking = false;
            __instance.gts_MinScale = min;
            var all = GiantessManager.Instance != null ? GiantessManager.Instance.giantesses.Where(x => x != null).ToList() : new List<Giantess>();
            var g = all.Count > 0 ? all[0] : null;
            Weak.ResetTurn(); Indoors.Revived();
            foreach (var x in all) Plugin.Log.LogInfo($"revive: {x.name} is {x.scale * 30f:0.0} m now");
            // one of them below 90 m (the game's mission minimum) after the size loss: all of them (the duo too) to our small start size
            var story = all.Where(Weak.StoryFor).ToList();
            // the duo: the ones not shrinking this time get their size and growth bar back as they were
            foreach (var x in story)
            {
                if (x.dialogue == null || !kept.TryGetValue(x.dialogue.character, out var k)) continue;
                x.scale = k.scale;
                if (x.growth != null) { x.growth.growthCharge = k.charge; x.growth.reachedScaleCap = false; }
                x.UpdateScale();
                x.ImmeidateUpdateYPosition();
                GiantessManager.Instance.UpdateGrowthCache(x);
                Plugin.Log.LogInfo($"revive: {x.name} keeps her size, {x.scale * 30f:0.0} m");
            }
            var shrunk = story.Where(x => x.dialogue == null || !kept.ContainsKey(x.dialogue.character)).ToList();
            if (Plugin.SmallStart.Value && shrunk.Any(x => x.scale < 3f - 0.001f))
                foreach (var x in shrunk)
                {
                    x.scale = TrueSize.StartFor(x);
                    if (x.growth != null) x.growth.reachedScaleCap = false;
                    x.UpdateScale();
                    x.ImmeidateUpdateYPosition();
                    Barefoot.Check(x);
                    GiantessManager.Instance.UpdateGrowthCache(x);
                    Plugin.Log.LogInfo($"revive: below 90 m, {x.name} is back to {x.scale * 30f:0.0} m");
                }
            g = all.FirstOrDefault(Weak.IsWeak) ?? g;   // the small one may not be the first in the list
            if (Weak.IsWeak(g))
            {
                // wake up at the mission's start point: always open ground (not in the print, not in a house wall)
                var spawn = NodeTags.GetFirstTransform("PlayerSpawn");
                if (spawn != null && PlayerDriver.LocalPlayer != null) { PlayerDriver.LocalPlayer.Warp(Weak.Clearing(spawn.position)); Plugin.Log.LogInfo("weak: you wake up at the start point"); }
                if (all.Count(Weak.StoryFor) <= 1) Weak.PlaceNextToPlayer(g);
                Weak.WakePending = true;
            }
            // the duo (after you were moved to the start point): in front of you, side by side, on the ground (no wake-up scene for them)
            var small = story.Where(x => x.scale * 30f < Plugin.NoDestroyBelow.Value).ToList();   // a bigger one (kept her size, 12 m and up) stays at the game's spawn
            if (g != null && story.Count > 1 && small.Count > 0)
            {
                story = small;
                Vector3 me = PlayerDriver.GetPlayerPosition();
                Vector3 fwd = Camera.main != null ? Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, fwd.sqrMagnitude > 0.01f ? fwd : Vector3.forward);
                for (int i = 0; i < story.Count; i++)
                {
                    var pos = AttachToGroundBase.GetGroundOrMapPosition(me + fwd * 1.5f + right * ((i - (story.Count - 1) * 0.5f) * 1.4f));
                    story[i].transform.position = pos;
                    story[i].ImmeidateUpdateYPosition();
                    CrawlAnim.Reground(story[i]);   // her feet were planted where she spawned: plant them here, or the game pulls her hips down to the old spot
                    GroundAlign.ResetHips(story[i]);
                    Weak.Reground(story[i]);
                }
            }
        }
    }
}
