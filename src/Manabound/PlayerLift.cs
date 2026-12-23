using HarmonyLib;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>When Akipo is tiny the player can lift her into their arms and carry her (our own cradle pose). Her AI and IK are off meanwhile; every frame she is placed in front of the camera.</summary>
    internal class PlayerLift : MonoBehaviour
    {
        internal static bool Active;
        internal static void ResetState() { Active = false; itemsOffOn = null; Held = Second = null; untouched.Clear(); ShrinkAlong.ResetState(); }
        private static ConfigEntry<KeyCode> key;
        private static ConfigEntry<float> maxHeight, reach, yaw;
        private static ConfigEntry<string> offset, ownMuscles, ownTurn, ownOffset, ownOffsetBig;
        private static ConfigEntry<KeyCode> reloadKey;
        private static ConfigEntry<bool> ownAsClip;
        private static ConfigEntry<float> carryLightest, carryStamina, normalMax, plainMax, brawnyStamina, brawnySlow;
        private static ConfigEntry<string> heavyLine;
        private static ConfigEntry<float> heavyCooldown;
        private static float lastHeavy = -999f;
        private static float weight;
        private static Vector3 lastPos;
        private static float liftScale;
        private static float liftYou = 1f;   // how small something had made you when you lifted her (1 = normal)
        private static ConfigEntry<float> lookAt, swingPush, headPush, leanScale, shinPhysics, lookExtra, lookFaceDown, lookPitch, jumpNod, carrySlowest;
        internal static float CarrySpeed = 1f;
        internal static bool Exhausted;
        private static ConfigEntry<bool> gameLookOnly;
        private static ConfigFile file;
        private HumanPoseHandler poser;
        private HumanPose pose;
        private (int index, float value)[] muscles;
        private Giantess g;
        private CrawlAnim c, c2;
        private Giantess g2; private CrawlAnim.Stance stance2;
        internal static Giantess Second;   // the duo: the other one in your other arm (Brawny only, both small)
        private static ConfigEntry<float> twoMax, twoSpread, twoLeftTurn, twoRightTurn, twoPairTurn, twoNear, twoRightUp;
        internal static Giantess Held;     // the one in your arms
        internal static bool Holds(Giantess x) => Active && x != null && (x == Held || x == Second);
        private CrawlAnim.Stance stance;

        internal static void Bind(ConfigFile cfg)
        {
            key = cfg.Bind("Lift", "Key", KeyCode.G, "Lift tiny Akipo into your arms / put her down.");
            carryLightest = cfg.Bind("Lift", "CarryLightest", 0.9f, "Your speed while carrying her when she is small (at most half your height).");
            carryStamina = cfg.Bind("Lift", "CarryStamina2", 0.25f, "Share of your stamina used per second walking with her at the largest liftable size (less when she is smaller, none at half your height). Empty: you put her down.");
            heavyLine = cfg.Bind("Lift", "HeavyLine6", "AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEPHARDER_END_16:EmbarrasedMin:MouthU|AKIPO_DIALOGUE_ENDGAME_PERFECT_RESULT_5_4:Smug:MouthSmile|AKIPO_DIALOGUE_TITLE_RANDOM_27:EmbarrasedMax:MouthE|AKIPO_DIALOGUE_SETTINGS_MAXGROWTH_3_1:Smug:MouthI", "Line:eyes:mouth (ExpressionEnum names; face optional). What she says when you run out of stamina carrying her (game line ids or text, | between, one at random; empty = nothing). At most once per HeavyCooldown.");
            heavyRed = cfg.Bind("Lift", "HeavyLineRed", "GROW_END_15_2:Smug:MouthSmile|ATTACK_STOMP_SURVIVE_4_2:EmbarrasedMin:MouthU", "As HeavyLine6, Red's own lines.");
            heavyBlue = cfg.Bind("Lift", "HeavyLineBlue", "WALKING_ACCIDENT_STOMP_4:EmbarrasedMax:MouthU|GROW_END_21_1:EmbarrasedMin:MouthE", "As HeavyLine6, Blue's own lines.");
            heavyCooldown = cfg.Bind("Lift", "HeavyCooldown", 180f, "Seconds before she may say a HeavyLine again.");
            twoMax = cfg.Bind("Lift", "TwoMaxMetres", 4f, "Brawny: largest size (game metres) of each when you carry two of them (the twins).");
            twoSpread = cfg.Bind("Lift", "TwoDepth", 0f, "Carrying two: how much further out in front the second one is held (m).");
            twoRightUp = cfg.Bind("Lift", "TwoRightUp", 0.12f, "Carrying two: the one whose head is on your right is held this much higher, as if on the other's lap (m).");
            twoNear = cfg.Bind("Lift", "TwoNearer", 0.15f, "Carrying two: both pulled this much closer to you (m).");
            twoPairTurn = cfg.Bind("Lift", "TwoPairTurn", -8f, "Carrying two: both turned together round you (+ = clockwise seen from above, deg).");
            twoLeftTurn = cfg.Bind("Lift", "TwoLeftTurn", 45f, "Carrying two: the one whose head is on your left is turned this much clockwise (seen from above, deg).");
            twoRightTurn = cfg.Bind("Lift", "TwoRightTurn", 45f, "Carrying two: the one whose head is on your right is turned this much counter-clockwise (seen from above, deg).");
            plainMax = cfg.Bind("Lift", "MaxMetresNotBrawny", 6f, "Largest size (game metres) you can lift her at without the Brawny class (Brawny: MaxMetres2).");
            normalMax = cfg.Bind("Lift", "MaxMetres2", 8.5f, "Largest size (game metres) a Brawny player can lift her at.");
            brawnyStamina = cfg.Bind("Lift", "BrawnyStamina", 0.4f, "Brawny: share of the normal stamina use while carrying her.");
            brawnySlow = cfg.Bind("Lift", "BrawnySlowdown", 0.5f, "Brawny: share of the normal slowdown while carrying her.");
            carrySlowest = cfg.Bind("Lift", "CarrySlowest2", 0.35f, "Your speed while carrying her at the largest liftable size (full speed while she is at most half your height).");
            maxHeight = cfg.Bind("Lift", "MaxSize3", 10f, "She can be lifted while her head is at most this times your eye height.");
            reach = cfg.Bind("Lift", "Reach", 1.5f, "How close you must be to lift her (m).");
            offset = cfg.Bind("Lift", "Offset2", "0.55,-0.9,0", "Where she is held: forward,up,right of the camera (m).");
            file = cfg;
            reloadKey = cfg.Bind("Lift", "ReloadKey", KeyCode.J, "While she is in your arms: reload the config file (tune OwnMuscles live).");
            // cradle carry: her back on your one arm, your other arm under her knees; she lies back like sitting in the air
            // (torso reclined, thighs slightly rising, shins hanging), arms folded on her chest (forearms on the belly,
            // upper arms and hands towards her neck), neck bent forward so her head stays upright
            ownMuscles = cfg.Bind("Lift", "OwnMuscles17",
                "Spine Front-Back=-1; Chest Front-Back=-1.1; UpperChest Front-Back=-0.3; Neck Nod Down-Up=-0.1; Head Nod Down-Up=-0.3; " +
                "Left Upper Leg Front-Back=0.15; Right Upper Leg Front-Back=0.15; Left Lower Leg Stretch=-0.35; Right Lower Leg Stretch=-0.35; " +
                "Left Shoulder Down-Up=0.85; Right Shoulder Down-Up=0.85; Left Arm Down-Up=-0.78; Right Arm Down-Up=-0.78; Left Arm Front-Back=0; Right Arm Front-Back=0; " +
                "Left Arm Twist In-Out=0.4; Right Arm Twist In-Out=0.4; Left Forearm Stretch=-0.75; Right Forearm Stretch=-0.75; Left Forearm Twist In-Out=0.2; Right Forearm Twist In-Out=0.2; " +
                "Left Hand Down-Up=-0.7; Right Hand Down-Up=-0.7; Left Hand In-Out=0.1; Right Hand In-Out=0.1; " +
                "Left Thumb 1 Stretched=-1.5; Right Thumb 1 Stretched=-1.5; Left Thumb 2 Stretched=-0.7; Right Thumb 2 Stretched=-0.7; Left Thumb 3 Stretched=-1.2; Right Thumb 3 Stretched=-1.2; " +
                "Left Index 1 Stretched=0.5; Left Index 2 Stretched=-1.2; Left Index 3 Stretched=-1.2; Left Middle 1 Stretched=0.5; Left Middle 2 Stretched=-1.2; Left Middle 3 Stretched=-1.2; Left Ring 1 Stretched=0.5; Left Ring 2 Stretched=-1.2; Left Ring 3 Stretched=-1.2; Left Little 1 Stretched=0.5; Left Little 2 Stretched=-1.2; Left Little 3 Stretched=-1.2; Right Index 1 Stretched=0.5; Right Index 2 Stretched=-1.2; Right Index 3 Stretched=-1.2; Right Middle 1 Stretched=0.5; Right Middle 2 Stretched=-1.2; Right Middle 3 Stretched=-1.2; Right Ring 1 Stretched=0.5; Right Ring 2 Stretched=-1.2; Right Ring 3 Stretched=-1.2; Right Little 1 Stretched=0.5; Right Little 2 Stretched=-1.2; Right Little 3 Stretched=-1.2;",
                "Our own held pose: Unity humanoid muscle=value (-1..1) pairs; muscles not listed are 0. Tune live: edit, save, press ReloadKey.");
            ownTurn = cfg.Bind("Lift", "OwnRotation10", "-42,0,-5", "Our own pose: extra turn of her body (degrees x,y,z) after Yaw; x = leaning back, z = leaning sideways (towards you or away).");
            ownOffsetBig = cfg.Bind("Lift", "OwnOffsetBigger", "0,0,0.08", "Our own pose: extra hip shift (forward,up,right m) per start size she is bigger than at the start (StartScale).");
            ownOffset = cfg.Bind("Lift", "OwnOffset9", "0.34,-0.34,0.05", "Our own pose: where her hips are held, forward,up,right of the camera (m).");
            lookAt = cfg.Bind("Lift", "LookAtYou3", 1f, "Our own pose: how much she follows the game's look target (you while talking; it lags when you turn). 0 = not.");
            swingPush = cfg.Bind("Lift", "TurnSwing3", 0.45f, "Our own pose: how much your turning twists her whole upper body from the waist (0 = not; negative if it swings the wrong way).");
            headPush = cfg.Bind("Lift", "TurnHeadSwing", 0.85f, "Our own pose: how much your turning makes her head lag (it comes back slower than the body).");
            leanScale = cfg.Bind("Lift", "TurnLean", 1f, "Our own pose: how much she leans sideways and forwards while twisted by your turning (0 = not, -1 = other way).");
            shinPhysics = cfg.Bind("Lift", "ShinPhysics", 1f, "Our own pose: how much her lower legs swing loose when you move (0 = not).");
            ownAsClip = cfg.Bind("Lift", "OwnPoseAsClip", true, "Our own pose played as a clip (manabound_cradle in the bundle, built from OwnMuscles) so the game's head look works on it; false = live muscles (tune with ReloadKey).");
            jumpNod = cfg.Bind("Lift", "JumpNod", 0.6f, "How much her head nods (lags behind) when you jump or land (0 = not).");
            gameLookOnly = cfg.Bind("Lift", "GameLookOnly", true, "Our own pose: her looking is left fully to the game (as in normal play); no extra head turn and no held glances.");
            lookExtra = cfg.Bind("Lift", "LookExtra2", 1f, "Our own pose: how much of the turn still missing after the game's look is added, so her face ends on you (0 = game only, -0.5 if she turns away).");
            lookPitch = cfg.Bind("Lift", "LookPitch2", 0f, "Our own pose: share of the up/down angle to you that her head turns (the eyes do the rest), at most 15 deg.");
            lookFaceDown = cfg.Bind("Lift", "LookFaceDown2", 0f, "Our own pose: how far below level her face points when she looks straight ahead (degrees); raise it if her eyes land below the camera, lower it if above.");
            yaw = cfg.Bind("Lift", "Yaw3", 104f, "Her turn relative to your view (degrees).");
        }

        private static Vector3 Offset()
        {
            var p = offset.Value.Split(','); var v = Vector3.zero;
            for (int i = 0; i < 3 && i < p.Length; i++) if (float.TryParse(p[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) v[i] = f;
            return v;
        }

        /// <summary>From you to her: her root or her hips, whichever is nearer.</summary>
        private static float Dist(Giantess x)
        {
            Vector3 me = PlayerDriver.GetPlayerPosition();
            float d = Vector3.Distance(me, x.transform.position);
            var hips = x.animator != null && x.animator.isHuman ? x.animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            return hips != null ? Mathf.Min(d, Vector3.Distance(me, hips.position)) : d;
        }

        /// <summary>For the prompt: you could lift her now.</summary>
        internal static bool CanLift()
        {
            if (Active || Plugin.InLobby || GiantessManager.Instance == null || PlayerDriver.LocalPlayer == null || Camera.main == null || Carry.Active) return false;
            var gg = Aimed();
            if (gg == null || gg.animator == null || GateWalk.IsCrawling(gg)) return false;   // a pose (sit, feeding kneel) is ended when you lift her
            if (Dist(gg) > Mathf.Max(reach.Value, gg.scale * 30f * 0.25f)) return false;   // a bigger her: her middle is further from her feet
            if (Weak.InLap) return false;   // not before the wake-up talk is over
            // only while you look at her
            if (!LookingAt(gg)) return false;
            var c = Camera.main.transform;
            float you = c.position.y - PlayerDriver.GetPlayerPosition().y;
            return Carry.HeadHeight(gg) <= you * maxHeight.Value && gg.scale * 30f <= MaxMetres;
        }
        internal static KeyCode Key => key.Value;
        private static ConfigEntry<string> heavyRed, heavyBlue;
        private static string HeavyFor(Giantess x)
        {
            var who = x.dialogue != null ? x.dialogue.character : CharacterType.None;
            return who == CharacterType.RedTwin ? heavyRed.Value : who == CharacterType.BlueTwin ? heavyBlue.Value : heavyLine.Value;
        }

        /// <summary>The second one into your other arm: Brawny only, both at most TwoMaxMetres; same pose, further out.</summary>
        private bool TryLiftSecond(Giantess o)
        {
            if (ShrinkAlong.Tiny(o) != ShrinkAlong.Tiny(g)) return false;   // only one of them shrank with you
            if (ShrinkAlong.Real(o) * 30f > twoMax.Value || ShrinkAlong.Real(g) * 30f > twoMax.Value) { Plugin.Log.LogInfo($"lift: two only up to {twoMax.Value:0.0} m each"); return false; }
            if (Dist(o) > Mathf.Max(reach.Value, o.scale * 30f * 0.25f) || GateWalk.IsCrawling(o)) return false;
            Weak.EndOther(o);
            if (CrawlTest.Active && CrawlTest.Instance.Target == o) CrawlTest.Instance.Kill();
            stance2 = CrawlAnim.Snapshot(o);
            Carry.Instance.SwitchToIdle(o);
            CrawlAnim.Limbs(o, true);
            var clip = CrawlAnim.BundleClip("manabound_cradle");
            if (clip == null) { CrawlAnim.Limbs(o, false); return false; }
            c2 = new CrawlAnim(o.animator, clip, clip, clip) { Floating = true }; c2.Begin();
            g2 = Second = o;
            IgnoreEachOther(g, o, true);
            NoContact(o, true);
            weight = Mathf.Max(weight, Mathf.InverseLerp(2.6f, 8f, (ShrinkAlong.Real(g) + ShrinkAlong.Real(o)) * 30f));   // both of them weigh on you
            CarrySpeed *= 0.85f;
            Plugin.Log.LogInfo($"lift: {o.name} in your other arm");
            return true;
        }

        /// <summary>In your arms her body touches nothing solid: between boxes or in a narrow spot it shoved them and you about.</summary>
        private static readonly System.Collections.Generic.Dictionary<Collider, LayerMask> untouched = new System.Collections.Generic.Dictionary<Collider, LayerMask>();
        private static void NoContact(Giantess a, bool on)
        {
            if (a == null) return;
            IgnorePlayer(a, on);
            foreach (var x in a.GetComponentsInChildren<Collider>(true))
            {
                if (x == null) continue;
                if (on) { if (!x.isTrigger && !untouched.ContainsKey(x)) { untouched[x] = x.excludeLayers; x.excludeLayers = ~0; } }
                else if (untouched.TryGetValue(x, out var was)) { x.excludeLayers = was; untouched.Remove(x); }
            }
        }

        private static void IgnorePlayer(Giantess a, bool ignore)
        {
            var pl = PlayerDriver.LocalPlayer; if (a == null || pl == null) return;
            var cp = pl.GetComponentsInChildren<Collider>(true);
            foreach (var x in a.GetComponentsInChildren<Collider>(true)) foreach (var y in cp) if (x != null && y != null) Physics.IgnoreCollision(x, y, ignore);
        }

        /// <summary>Carrying two: their colliders do not push each other apart (they overlap in your arms).</summary>
        private static void IgnoreEachOther(Giantess a, Giantess b, bool ignore)
        {
            var ca = a.GetComponentsInChildren<Collider>(true); var cb = b.GetComponentsInChildren<Collider>(true);
            foreach (var x in ca) foreach (var y in cb) if (x != null && y != null) Physics.IgnoreCollision(x, y, ignore);
            Plugin.Log.LogInfo($"lift: collisions between them {(ignore ? "off" : "on")} ({ca.Length}x{cb.Length})");
        }

        /// <summary>The second one: the first one turned round 180 degrees, a little further out in front.</summary>
        private void PlaceSecond(Transform cam)
        {
            if (g2 == null) return;
            Vector3 f = Vector3.ProjectOnPlane(cam.forward, Vector3.up); if (f.sqrMagnitude < 1e-4f) f = cam.up;
            var frame = Quaternion.LookRotation(f.normalized, Vector3.up); var inv = Quaternion.Inverse(frame);
            // the same pose turned round (180 deg: her head on the other side), her hips on the first one's, a little further out
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            g2.transform.SetPositionAndRotation(g.transform.position, Quaternion.AngleAxis(180f, Vector3.up) * g.transform.rotation);
            var hips2 = g2.animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null && hips2 != null) g2.transform.position += hips.position + frame * Vector3.forward * twoSpread.Value * ShrinkAlong.Factor - hips2.position;
            // the same height: her head as high as the first one's (the first one's pose leans with your turns, the copy does not)
            Transform h1 = g.animator.GetBoneTransform(HumanBodyBones.Head), h2 = g2.animator.GetBoneTransform(HumanBodyBones.Head);
            if (h1 != null && h2 != null) g2.transform.position += Vector3.up * (h1.position.y - h2.position.y);
            // both turned a little (seen from above): the one whose head is on your left clockwise, the other one counter-clockwise
            if (h1 == null || h2 == null) return;
            Vector3 r = frame * Vector3.right;
            bool firstLeft = Vector3.Dot(h1.position - h2.position, r) < 0f;
            Turn(g, firstLeft ? twoLeftTurn.Value : -twoRightTurn.Value);
            Turn(g2, firstLeft ? -twoRightTurn.Value : twoLeftTurn.Value);
            (firstLeft ? g2 : g).transform.position += Vector3.up * twoRightUp.Value * ShrinkAlong.Factor;   // the right one a little higher, as if on the other's lap
            // the pair together round you (+ = clockwise seen from above), so they sit evenly on screen
            var q = Quaternion.AngleAxis(twoPairTurn.Value, Vector3.up);
            foreach (var x in new[] { g, g2 })
                x.transform.SetPositionAndRotation(cam.position + q * (x.transform.position - cam.position) - f.normalized * twoNear.Value * ShrinkAlong.Factor, q * x.transform.rotation);
        }

        /// <summary>Turns her round the vertical axis through her hips (+ = clockwise seen from above).</summary>
        private static void Turn(Giantess x, float deg)
        {
            var hp = x.animator.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 pivot = hp != null ? hp.position : x.transform.position;
            var q = Quaternion.AngleAxis(deg, Vector3.up);
            x.transform.SetPositionAndRotation(pivot + q * (x.transform.position - pivot), q * x.transform.rotation);
        }

        /// <summary>The one you look at (the duo: the nearer of those in view), else the nearest.</summary>
        internal static Giantess Aimed(Giantess except = null)
        {
            var gm = GiantessManager.Instance;
            if (gm == null) return null;
            Vector3 me = PlayerDriver.GetPlayerPosition();
            var all = gm.giantesses.Where(x => x != null && x != except && x.animator != null).OrderBy(x => (x.transform.position - me).sqrMagnitude).ToList();
            return all.FirstOrDefault(LookingAt) ?? all.FirstOrDefault();
        }

        /// <summary>The Brawny class: slower stamina use and less slowdown while carrying her.</summary>
        internal static bool Brawny => PlayerDriver.LocalPlayer != null && PlayerDriver.LocalPlayer.playerClass is LevelPlayerClassBrawny;
        internal static float MaxMetres => Brawny ? normalMax.Value : Mathf.Min(plainMax.Value, normalMax.Value);   // 6-8.5 m, the heaviest carry, is Brawny's

        /// <summary>Somewhere in front of you, up or down does not matter: the one in your arms hides the second one, so you cannot aim at her.</summary>
        private static bool InFront(Giantess x)
        {
            if (Camera.main == null) return false;
            var c = Camera.main.transform;
            Vector3 f = Vector3.ProjectOnPlane(c.forward, Vector3.up); if (f.sqrMagnitude < 0.01f) f = c.up;
            var hips = x.animator != null && x.animator.isHuman ? x.animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            Vector3 to = Vector3.ProjectOnPlane((hips != null ? hips.position : x.transform.position) - c.position, Vector3.up);
            return to.magnitude < 0.5f || Vector3.Angle(f, to) <= 80f;
        }

        /// <summary>The camera points at her body (roughly).</summary>
        internal static bool LookingAt(Giantess gg)
        {
            if (gg == null || Camera.main == null) return false;
            var c = Camera.main.transform;
            float hh = Mathf.Max(0.3f, Carry.HeadHeight(gg));
            Vector3 to = gg.transform.position + Vector3.up * hh * 0.5f - c.position;
            float allow = Mathf.Max(15f, Mathf.Atan2(hh * 0.6f, Mathf.Max(0.1f, to.magnitude)) * Mathf.Rad2Deg);
            return Vector3.Angle(c.forward, to) <= allow;
        }

        private static bool heavySaid;
        private static float lastLiftLine = -999f;

        private void Update()
        {
            if (Plugin.InLobby || PlayerDriver.LocalPlayer == null || GiantessManager.Instance == null) { if (Active) Drop(); return; }
            ShrinkAlong.Tick();
            if (Active && !ShrinkAlong.Tiny(g)) { ShrinkAlong.Join(liftYou, g, g2); ShrinkAlong.Tick(); }
            if (Active && !ShrinkAlong.Tiny(g) && PlayerDriver.LocalPlayer.playerScale != null && liftScale > 0f && Mathf.Abs(PlayerDriver.LocalPlayer.playerScale.GetModifiedValue / liftScale - 1f) > 0.1f)
            { Plugin.Log.LogInfo("lift: your size changed (shrink house?), you put her down"); Drop(); return; }
            if (Active)
            {
                bool empty = Strain();
                var ps = PlayerDriver.LocalPlayer.sprint;
                if (empty && !Exhausted)
                {
                    Exhausted = true;
                    Plugin.Log.LogInfo("lift: out of stamina, you can barely walk");
                }
                // while your stamina drains (below half, carrying a heavy her): her weight joke and the blush, together
                if (!heavySaid && weight > 0f && ps != null && ps.charge < ps.GetMaxCharge * 0.5f)
                {
                    heavySaid = true;
                    if (g != null && !string.IsNullOrEmpty(HeavyFor(g)) && Time.time - lastHeavy > heavyCooldown.Value)
                    {
                        lastHeavy = Time.time;
                        var all = HeavyFor(g).Split('|');
                        var part = all[Random.Range(0, all.Length)].Trim().Split(':');
                        var eye = ExpressionEnum.EmbarrasedMax; var mouth = ExpressionEnum.MouthE;
                        if (part.Length > 1) System.Enum.TryParse(part[1].Trim(), out eye);
                        if (part.Length > 2) System.Enum.TryParse(part[2].Trim(), out mouth);
                        var ex = g.expressionManager;
                        if (ex != null) { ex.eyeOverride.SetEvent(eye); ex.mouthOverride.SetEvent(mouth); StartCoroutine(Unblush(ex)); }
                        Talk.Line(g, part[0].Trim(), eye == ExpressionEnum.Smug ? DialogueExpression.Smile : DialogueExpression.Sad);
                        Plugin.Log.LogInfo("lift: heavy line " + part[0].Trim());
                    }
                }
                else if (Exhausted && ps != null && ps.charge >= ps.GetMaxCharge * 0.25f) { Exhausted = false; Plugin.Log.LogInfo("lift: got your breath back"); }
            }
            else { Exhausted = false; heavySaid = false; }
            if (!Input.GetKeyDown(key.Value) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.RightShift)) return;
            if (Active)
            {
                var other = g2 == null && Brawny ? Aimed(g) : null;
                if (other != null && InFront(other) && TryLiftSecond(other)) return;
                Drop(); return;
            }
            if (Weak.InLap) return;   // not during the wake-up scene
            g = Aimed();
            if (g == null || g.animator == null || GateWalk.IsCrawling(g) || Carry.Active) return;
            // compare what you see: her head bone vs your eyes, both above the feet (the game's metres do not match the player's size)
            float her = Carry.HeadHeight(g), you = Camera.main != null ? Camera.main.transform.position.y - PlayerDriver.GetPlayerPosition().y : 1.6f;
            Plugin.Log.LogInfo($"lift: her head {her:0.00} m, your eyes {you:0.00} m above the ground (game size {g.scale * 30f:0.0} m)");
            if (her > you * maxHeight.Value || g.scale * 30f > MaxMetres) { Plugin.Log.LogInfo($"lift: she is too big (limit {MaxMetres:0.0} m{(Brawny ? ", Brawny" : "")})"); return; }
            if (Dist(g) > Mathf.Max(reach.Value, g.scale * 30f * 0.25f)) { Plugin.Log.LogInfo("lift: too far from her"); return; }
            Weak.EndOther(g);
            if (CrawlTest.Active && CrawlTest.Instance.Target == g) CrawlTest.Instance.Kill();   // sitting or kneeling: straight up into your arms
            // the bigger she is the slower you carry her: full speed up to half your height, CarrySlowest at the limit
            // her weight by her real size (sitting, her head height says little): none at 1 m, full at 4.5 m
            weight = Mathf.InverseLerp(2.6f, 8f, ShrinkAlong.Real(g) * 30f);   // stamina: free up to 2.6 m, slowly more, the current full rate at 8 m
            liftScale = PlayerDriver.LocalPlayer.playerScale != null ? PlayerDriver.LocalPlayer.playerScale.GetModifiedValue : 0f;
            if (ShrinkAlong.Tiny(g)) liftScale /= ShrinkAlong.Ratio(g);   // both small: compare with your normal size
            liftYou = ShrinkAlong.Base(g);
            CarrySpeed = Mathf.Lerp(carryLightest.Value, carrySlowest.Value, Mathf.InverseLerp(1f, 8f, ShrinkAlong.Real(g) * 30f));
            if (Brawny) CarrySpeed = 1f - (1f - CarrySpeed) * brawnySlow.Value;
            Plugin.Log.LogInfo($"lift: you carry her at {CarrySpeed * 100f:0}% speed");
            if (Dist(g) > Mathf.Max(reach.Value, g.scale * 30f * 0.25f)) { Plugin.Log.LogInfo("lift: too far from her"); return; }
            stance = CrawlAnim.Snapshot(g);
            Carry.Instance.SwitchToIdle(g);
            CrawlAnim.Limbs(g, true);
            Active = true; Held = g;
            NoContact(g, true);
            ItemsOff(true);
            SetStyle(true);
            Plugin.Log.LogInfo("lift: she is in your arms");
            if (her > you) Talk.Say(g, Talk.LiftBigLines, Talk.LiftBigText.Value, true);
            else if (lastLiftLine < -900f || (Time.time - lastLiftLine > 30f && Random.value < 0.1f)) { lastLiftLine = Time.time; Talk.Lifted(g); }   // first lift always, then 10% (at least 30 s apart)
        }

        /// <summary>Our own cradle pose (the bundle clip, else live muscles).</summary>
        private void SetStyle(bool own)
        {
            c?.End(); c = null;
            clipOwn = false;
            if (own && ownAsClip.Value)
            {
                // our pose as a real clip (built from the muscles into the bundle): the game's head rig then works on top
                var clip = CrawlAnim.BundleClip("manabound_cradle");
                if (clip != null) { c = new CrawlAnim(g.animator, clip, clip, clip) { Floating = true }; c.Begin(); clipOwn = true; }
                else Plugin.Log.LogWarning("lift: manabound_cradle missing from manabound.bundle, using live muscles");
            }
            if (own) { ParseMuscles(); if (poser == null || poserOf != g.animator) { poser = new HumanPoseHandler(g.animator.avatar, g.animator.transform); poserOf = g.animator; } }
            ownActive = own;
            extraRot = Quaternion.identity; faceAxisKnown = false; camYPrev = 0f; bob = bobVel = 0f; headFaceKnown = false; kneePrev = Vector3.zero; kneeVel = Vector3.zero; shinAng = shinVel = shinSide = shinSideVel = 0f; bodyKept = false; swing = swingVel = headSwing = headSwingVel = 0f; if (Camera.main != null) lastCamYaw = Camera.main.transform.eulerAngles.y;
            LearnFaceAxis();
            Plugin.Log.LogInfo("lift: pose our own");
        }
        private bool ownActive;
        private Animator poserOf;

        /// <summary>Which way her face points in the head bone: put her in the humanoid rest pose for a moment (all muscles 0:
        /// standing straight, face along her root's forward), read the head, put the pose back. The animator overwrites it next frame anyway.</summary>
        private void LearnFaceAxis()
        {
            faceAxisKnown = false;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            if (poser == null || poserOf != g.animator) { poser = new HumanPoseHandler(g.animator.avatar, g.animator.transform); poserOf = g.animator; }
            var keep = new HumanPose(); poser.GetHumanPose(ref keep);
            var rest = new HumanPose { bodyPosition = keep.bodyPosition, bodyRotation = Quaternion.identity, muscles = new float[keep.muscles.Length] };
            poser.SetHumanPose(ref rest);
            faceAxisLocal = Quaternion.Inverse(head.rotation) * g.transform.forward;
            faceAxisKnown = true;
            poser.SetHumanPose(ref keep);
        }

        private void ParseMuscles()
        {
            var names = HumanTrait.MuscleName;
            var list = new System.Collections.Generic.List<(int, float)>();
            foreach (var part in ownMuscles.Value.Split(';'))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) continue;
                int i = System.Array.IndexOf(names, kv[0].Trim());
                if (i < 0) { Plugin.Log.LogWarning("lift: unknown muscle '" + kv[0].Trim() + "'"); continue; }
                if (float.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) list.Add((i, v));
            }
            muscles = list.ToArray();
        }

        /// <summary>After the animator: her muscles set to our pose, with slow breathing and a little sway of the legs.</summary>
        private bool bodyKept; private Quaternion bodyRot; private Vector3 bodyPos;
        private float headSwing, headSwingVel;
        private float swingLog, lookYaw, lastCamYaw, swing, swingVel; private Vector3 legFwd;
        private bool clipOwn;
        private void ApplyOwnPose()
        {
            if (clipOwn) { ShinPhysics(); GazeCatch(); return; }   // the clip + the game's head rig do the rest (look, turn lag, talking)
            if (poser == null || muscles == null) return;
            poser.GetHumanPose(ref pose);
            // the body frame Unity reads back follows the spine we turned last frame: fix it, or her hips drift with every look
            // (a value captured once went wrong after switching from the comparison clip: she ended up on her back) – upright, facing her root
            pose.bodyRotation = Quaternion.identity;
            for (int i = 0; i < pose.muscles.Length; i++) pose.muscles[i] = 0f;
            float t = Time.time;
            foreach (var (i, v) in muscles) pose.muscles[i] = v;
            var names = HumanTrait.MuscleName;
            void Add(string n, float d) { int i = System.Array.IndexOf(names, n); if (i >= 0) pose.muscles[i] += d; }
            // slow, unsynced idle: she looks around, nods, leans side to side a little, breathes
            poser.SetHumanPose(ref pose);
            if (!headFaceKnown)
            {
                var hb = g.animator.GetBoneTransform(HumanBodyBones.Head);
                if (hb != null) { headFaceLocal = Quaternion.Inverse(hb.rotation) * Vector3.ProjectOnPlane(g.transform.forward, Vector3.up).normalized; headFaceKnown = true; }
            }
            // turning inertia on the spine-to-head bones, each about its own length (hips and legs stay with you)
            if (Mathf.Abs(swing) > 0.1f || Mathf.Abs(headSwing) > 0.1f)
            {
                var an = g.animator;
                void Twist(HumanBodyBones b, Transform from, Transform to, float share)
                {
                    var t0 = an.GetBoneTransform(b);
                    if (t0 == null || from == null || to == null) return;
                    t0.rotation = Quaternion.AngleAxis(swing * share, (to.position - from.position).normalized) * t0.rotation;
                }
                Transform sp = an.GetBoneTransform(HumanBodyBones.Spine), ch = an.GetBoneTransform(HumanBodyBones.Chest), nk = an.GetBoneTransform(HumanBodyBones.Neck), hd = an.GetBoneTransform(HumanBodyBones.Head);
                // like the comparison clip: the whole upper body turns from the waist as one block, the head adds its own lag
                Twist(HumanBodyBones.Spine, sp, nk, 1f);
                // ...and leans with it (measured: sideways about -0.55 x the twist up to 30 deg, forwards 0.35 x |twist|)
                if (sp != null)
                {
                    float side = Mathf.Clamp(-0.55f * swing, -30f, 30f) * leanScale.Value, fwdLean = Mathf.Min(0.35f * Mathf.Abs(swing), 40f) * leanScale.Value;
                    var r = Quaternion.AngleAxis(-side, g.transform.forward) * Quaternion.AngleAxis(fwdLean, g.transform.right);
                    sp.rotation = r * sp.rotation;
                }
                if (hd != null && nk != null) hd.rotation = Quaternion.AngleAxis(headSwing - swing, (hd.position - nk.position).normalized) * hd.rotation;
            }
            // breathing and a slow sway on the chest bones only (as muscles they moved her whole body, hips included)
            {
                var an2 = g.animator;
                Transform ch2 = an2.GetBoneTransform(HumanBodyBones.Chest), up2 = an2.GetBoneTransform(HumanBodyBones.UpperChest), sp2 = an2.GetBoneTransform(HumanBodyBones.Spine);
                float breath = Mathf.Sin(t * 1.6f) * 2.5f;
                if (ch2 != null) ch2.rotation = Quaternion.AngleAxis(-breath, g.transform.right) * ch2.rotation;
                if (up2 != null) up2.rotation = Quaternion.AngleAxis(breath * 0.6f, g.transform.right) * up2.rotation;
                if (sp2 != null) sp2.rotation = Quaternion.AngleAxis(Mathf.Sin(t * 0.23f + 0.5f) * 4f, g.transform.forward) * sp2.rotation;
            }
            ShinPhysics();
            AimAtAttention();
        }

        /// <summary>The game's head attention rig (what makes her look at you while talking, and lag behind when you turn:
        /// its target is a world direction from her head that moves smoothly) is overwritten by our pose: aim the spine, chest,
        /// neck and head at the same target again, the head taking the most.</summary>
        // when the game's look wanders onto you, hold it there a few seconds and show a small reaction on her face
        private float catchUntil, catchCooldown, faceClear;
        private void GazeCatch()
        {
            var am = g.attentionManager;
            var cam = Camera.main != null ? Camera.main.transform : null;
            if (am == null || cam == null || g.headTransform == null) return;
            var ex = g.expressionManager;
            if (faceClear > 0f && Time.time > faceClear) { faceClear = 0f; ex?.eyeOverride.ClearEvent(); ex?.mouthOverride.ClearEvent(); }
            var here = new GiantessAttentionManager.LookTransform(g, cam.position);
            JumpReaction(cam);
            if (gameLookOnly.Value) return;
            ExtraTurn(am, here, cam);
            if (Time.time < catchUntil)
            {
                am.previousLookTransform = am.nextLookTransform = am.currentLookTransform = here;
                am.nextFaceUpdateTime = Mathf.Max(am.nextFaceUpdateTime, catchUntil);
                return;
            }
            if (Time.time < catchCooldown) return;
            if (Vector3.Angle(am.currentLookTransform.direction, here.direction) > 12f) return;
            catchUntil = Time.time + Random.Range(2f, 3.5f);
            catchCooldown = catchUntil + Random.Range(3f, 6f);
            if (ex != null && Random.value < 0.7f)
            {
                var pick = Random.Range(0, 4);
                ex.eyeOverride.SetEvent(pick == 1 ? ExpressionEnum.Smug : ExpressionEnum.Happy);
                ex.mouthOverride.SetEvent(pick == 2 ? ExpressionEnum.MouthI : pick == 3 ? ExpressionEnum.MouthA : ExpressionEnum.MouthSmile);
                faceClear = Time.time + Random.Range(1.2f, 2.2f);
            }
            Plugin.Log.LogInfo("lift: she caught your eye");
        }

        // the game's head rig turns her face only part of the way (its limits): while she looks at you, turn the neck and
        // head the rest of the way, up to about 90 deg from straight ahead
        private float extraW, extraYaw; private Quaternion extraRot = Quaternion.identity; private bool faceAxisKnown; private Vector3 faceAxisLocal;
        private void ExtraTurn(GiantessAttentionManager am, GiantessAttentionManager.LookTransform here, Transform cam)
        {
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;
            // her face axis in the head bone, taken once while she faces straight ahead (lift start, before any look)
            if (!faceAxisKnown) return;
            bool onYou = Time.time < catchUntil || (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress)
                || Vector3.Angle(am.currentLookTransform.direction, here.direction) < 20f;
            extraW = Mathf.MoveTowards(extraW, onYou ? 1f : 0f, Time.deltaTime * 3f);
            // eyes straight on the camera too (the game lets them wander a little around the face target)
            if (onYou) { am.eyeAttentionLocalPosition = Vector3.zero; am.nextEyeAttentionLocalPosition = Vector3.zero; }
            // what is still missing after the game's own turn (measured on the bones this frame), up/down too, so her eyes
            // end on the camera, never overshoot, and keep working when you hold her closer or further away
            Vector3 face = head.rotation * faceAxisLocal;
            Vector3 toYou = (cam.position - head.position).normalized;
            // sideways fully; up/down only a little (people look up with the eyes, the head follows just a bit) and limited
            float yawMiss = Vector3.SignedAngle(Vector3.ProjectOnPlane(face, Vector3.up), Vector3.ProjectOnPlane(toYou, Vector3.up), Vector3.up);
            float pitchMiss = (Mathf.Asin(Mathf.Clamp(toYou.y, -1f, 1f)) - Mathf.Asin(Mathf.Clamp(face.normalized.y, -1f, 1f))) * Mathf.Rad2Deg;
            yawMiss = Mathf.Clamp(yawMiss, -90f, 90f) * lookExtra.Value;
            pitchMiss = Mathf.Clamp(pitchMiss * lookPitch.Value, -15f, 15f);
            Vector3 side = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(toYou, Vector3.up)).normalized;
            var target = Quaternion.AngleAxis(yawMiss, Vector3.up) * Quaternion.AngleAxis(-pitchMiss, side);
            extraRot = Quaternion.Slerp(extraRot, target, Time.deltaTime * 6f);
            if (extraW <= 0.01f) return;
            var a = g.animator;
            foreach (var (bone, share) in new[] { (HumanBodyBones.Neck, 0.4f), (HumanBodyBones.Head, 0.6f) })
            {
                var t = a.GetBoneTransform(bone);
                if (t != null) t.rotation = Quaternion.Slerp(Quaternion.identity, extraRot, share * extraW) * t.rotation;
            }
        }

        // you jump: her head bobs with a little lag, and she grins with her mouth open
        private float camYPrev, camVy, bob, bobVel, jumpFaceUntil;
        private void JumpReaction(Transform cam)
        {
            if (Time.deltaTime <= 0f) return;
            float vy = camYPrev == 0f ? 0f : (cam.position.y - camYPrev) / Time.deltaTime / ShrinkAlong.Factor;
            float acc = (vy - camVy) / Time.deltaTime;
            camYPrev = cam.position.y; camVy = vy;
            bobVel += (-acc * jumpNod.Value - bob * 60f - bobVel * 5f) * Time.deltaTime;
            bob = Mathf.Clamp(bob + bobVel * Time.deltaTime, -15f, 15f);
            var a = g.animator;
            foreach (var (bone, share) in new[] { (HumanBodyBones.Neck, 0.4f), (HumanBodyBones.Head, 0.6f) })
            {
                var t = a.GetBoneTransform(bone);
                if (t != null) t.rotation = Quaternion.AngleAxis(bob * share, g.transform.right) * t.rotation;
            }
            var ex = g.expressionManager;
            if (Mathf.Abs(vy) > 2.5f && ex != null)
            {
                if (Time.time > jumpFaceUntil && FaceFree(ex)) { ex.eyeOverride.SetEvent(ExpressionEnum.Happy); ex.mouthOverride.SetEvent(ExpressionEnum.MouthA); }
                jumpFaceUntil = Time.time + 1.2f; faceClear = jumpFaceUntil;
            }
        }

        // nothing else on her face (no talking, no game event, no reaction of ours)
        private bool FaceFree(GiantessExpressionManager ex)
        {
            foreach (var o in new object[] { ex.eyeOverride, ex.mouthOverride })
                foreach (var f in new[] { "event", "behaviour", "dialogueBase", "dialogueMovement" })
                    if (!string.IsNullOrEmpty(Traverse.Create(o).Field(f).GetValue<string>())) return false;
            return true;
        }

        // the shins hang loose from the knees: a damped pendulum pushed by how the knees move (your walking and turning)
        private Vector3 kneeVel, kneePrev; private float shinAng, shinVel, shinSide, shinSideVel;
        private void ShinPhysics()
        {
            var a = g.animator;
            Transform lk = a.GetBoneTransform(HumanBodyBones.LeftLowerLeg), rk = a.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            if (lk == null || rk == null || Time.deltaTime <= 0f) return;
            Vector3 k = (lk.position + rk.position) * 0.5f;
            Vector3 v = kneePrev == Vector3.zero ? Vector3.zero : (k - kneePrev) / Time.deltaTime;
            Vector3 acc = (v - kneeVel) / Time.deltaTime / ShrinkAlong.Factor;
            kneePrev = k; kneeVel = v;
            // forward/back acceleration along her facing swings the shins the other way
            float push = Vector3.Dot(acc, g.transform.forward);
            shinVel += (-push * 8f * shinPhysics.Value - shinAng * 30f - shinVel * 4f) * Time.deltaTime;
            shinAng = Mathf.Clamp(shinAng + shinVel * Time.deltaTime, -12f, 12f);   // your arm under her knees limits the swing
            // a little sideways too: the knee is held, so only a few degrees (left turn swings them out one way, right the other)
            float side = Vector3.Dot(acc, g.transform.right);
            shinSideVel += (-side * 4f * shinPhysics.Value - shinSide * 30f - shinSideVel * 4f) * Time.deltaTime;
            shinSide = Mathf.Clamp(shinSide + shinSideVel * Time.deltaTime, -5f, 5f);
            float idle = Mathf.Sin(Time.time * 1.1f) * 2f, idleSide = Mathf.Sin(Time.time * 0.7f + 1f) * 1f;
            foreach (var t in new[] { lk, rk })
                t.rotation = Quaternion.AngleAxis(shinSide + idleSide, g.transform.forward) * Quaternion.AngleAxis(shinAng + idle, g.transform.right) * t.rotation;
        }

        // gaze: mostly on you (always while she talks), now and then a short glance elsewhere; smoothed so the eyes "stick"
        private float gazeLog, gazeYaw; private bool headFaceKnown; private Vector3 headFaceLocal; private Vector3 gazeDir, glance; private float nextGlance, glanceEnd;
        private void AimAtAttention()
        {
            var cam = Camera.main != null ? Camera.main.transform : null;
            var a = g.animator;
            Transform head = a.GetBoneTransform(HumanBodyBones.Head), neck = a.GetBoneTransform(HumanBodyBones.Neck);
            Transform le = a.GetBoneTransform(HumanBodyBones.LeftEye), re = a.GetBoneTransform(HumanBodyBones.RightEye);
            Transform mouth = null;   // her rig has no eye bones and no mouth here: use her face axis taken on the first frame
            bool logNow = Time.time > gazeLog; if (logNow) { gazeLog = Time.time + 2f; Plugin.Log.LogInfo($"lift: gaze cam {cam != null} head {head != null} neck {neck != null} mouth {mouth != null} eyes {le != null} weight {lookAt.Value}"); }
            if (cam == null || head == null || neck == null || lookAt.Value <= 0f) return;
            bool talking = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            if (Time.time > nextGlance && !talking)
            {
                // 1 in 3: look somewhere else for a moment
                glance = Random.value < 0.35f ? Random.insideUnitSphere * 1.2f + Vector3.down * 0.3f : Vector3.zero;
                glanceEnd = Time.time + Random.Range(0.8f, 2f);
                nextGlance = Time.time + Random.Range(2.5f, 6f);
            }
            if (talking || Time.time > glanceEnd) glance = Vector3.zero;
            // her face points along her root's forward (flattened); turn the chain about the neck line by the yaw to you
            Vector3 flatFwd = Vector3.ProjectOnPlane(g.transform.forward, Vector3.up).normalized;
            Vector3 toYou = Vector3.ProjectOnPlane(cam.position + cam.TransformVector(glance) - head.position, Vector3.up).normalized;
            float wantYaw = Mathf.Clamp(Vector3.SignedAngle(flatFwd, toYou, Vector3.up), -110f, 110f);
            gazeYaw = Mathf.LerpAngle(gazeYaw, wantYaw, Time.deltaTime * (talking ? 4f : 2.5f));
            if (logNow) Plugin.Log.LogInfo($"lift: gaze yaw want {wantYaw:0} now {gazeYaw:0}");
            foreach (var (bone, share) in new[] { (HumanBodyBones.Chest, 0.1f), (HumanBodyBones.Neck, 0.35f), (HumanBodyBones.Head, 0.55f) })
            {
                var t = a.GetBoneTransform(bone);
                if (t == null) continue;
                t.rotation = Quaternion.AngleAxis(gazeYaw * share * lookAt.Value, Vector3.up) * t.rotation;
            }
        }

        private void LateUpdate()
        {
            if (!Active) return;
            if (g == null) { Active = false; ItemsOff(false); return; }
            c?.Update(Time.deltaTime);
            c2?.Update(Time.deltaTime);
        }

        private void OnEnable() => Application.onBeforeRender += Place;
        private void OnDisable() => Application.onBeforeRender -= Place;

        /// <summary>Placed right before rendering, after the camera has moved this frame: otherwise she trails one frame
        /// behind your view and the whole body seems to turn when you turn.</summary>
        private void Place()
        {
            if (!Active || g == null) return;
            var cam = Camera.main != null ? Camera.main.transform : null;
            if (cam == null) return;
            if (ShrinkAlong.Tiny(g)) ShrinkAlong.Clip(ShrinkAlong.Factor);
            PlaceInner(cam);
            PlaceSecond(cam);
            Trace(cam);
        }

        // L: 8 s trace of how far each bone from hips to head has twisted about her body axis since the start (degrees,
        // relative to her root, so turning with you is 0), next to how far you turned: compares both poses
        private float traceEnd, traceNext, traceCam0; private Quaternion[] trace0; private Vector3 traceAxis, traceNeck0;
        private static readonly HumanBodyBones[] traceBones = { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head };
        private void Trace(Transform cam)
        {
            var a = g.animator; var inv = Quaternion.Inverse(g.transform.rotation);
            if (false && traceEnd <= 0f)
            {
                traceEnd = Time.time + 8f; traceCam0 = cam.eulerAngles.y; trace0 = new Quaternion[traceBones.Length];
                for (int i = 0; i < traceBones.Length; i++) { var t = a.GetBoneTransform(traceBones[i]); trace0[i] = t != null ? inv * t.rotation : Quaternion.identity; }
                Transform h = a.GetBoneTransform(HumanBodyBones.Hips), n = a.GetBoneTransform(HumanBodyBones.Neck);
                traceAxis = h != null && n != null ? (inv * (n.position - h.position)).normalized : Vector3.up;
                traceNeck0 = h != null && n != null ? inv * (n.position - h.position) : Vector3.up;
                Plugin.Log.LogInfo("lift: trace2 (" + (ownActive ? "own" : "none") + ") t turned | twist: hips spine chest upperchest neck head");
            }
            if (traceEnd <= 0f) return;
            if (Time.time > traceEnd) { traceEnd = 0f; Plugin.Log.LogInfo("lift: trace end"); return; }
            if (Time.time < traceNext) return;
            traceNext = Time.time + 0.1f;
            var sb = new System.Text.StringBuilder($"lift: trace2 {Time.time % 100f:0.0} turned {Mathf.DeltaAngle(traceCam0, cam.eulerAngles.y):0} |");
            for (int i = 0; i < traceBones.Length; i++)
            {
                var t = a.GetBoneTransform(traceBones[i]);
                if (t == null) { sb.Append(" -"); continue; }
                var d = (inv * t.rotation) * Quaternion.Inverse(trace0[i]);
                var v = new Vector3(d.x, d.y, d.z);
                float ang = 2f * Mathf.Atan2(Vector3.Dot(v, traceAxis), d.w) * Mathf.Rad2Deg;
                sb.Append($" {Mathf.DeltaAngle(0f, ang):0}");
            }
            // lean of the upper body: where her neck went from the hips, sideways (her x) and forwards (her z), degrees
            Transform hh = a.GetBoneTransform(HumanBodyBones.Hips), nn = a.GetBoneTransform(HumanBodyBones.Neck);
            if (hh != null && nn != null)
            {
                var n1 = inv * (nn.position - hh.position);
                float side = (Mathf.Atan2(n1.x, n1.y) - Mathf.Atan2(traceNeck0.x, traceNeck0.y)) * Mathf.Rad2Deg;
                float fwdL = (Mathf.Atan2(n1.z, n1.y) - Mathf.Atan2(traceNeck0.z, traceNeck0.y)) * Mathf.Rad2Deg;
                sb.Append($" | lean side {side:0} fwd {fwdL:0}");
            }
            Plugin.Log.LogInfo(sb.ToString());
        }

        private void PlaceInner(Transform cam)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = cam.up;
            Vector3 right = Vector3.Cross(Vector3.up, fwd), o = Offset() * ShrinkAlong.Factor;
            // upper body inertia: a spring that your turning pushes (her legs stay with you, torso and head lag and swing back)
            if (ownActive)
            {
                float camYaw = cam.eulerAngles.y;
                float delta = Mathf.DeltaAngle(lastCamYaw, camYaw);
                lastCamYaw = camYaw;
                // her upper body keeps most of its old facing when you turn, then a spring brings it back
                swing = Mathf.Clamp(swing - delta * swingPush.Value, -105f, 105f);
                swingVel += (-swing * 40f - swingVel * 9f) * Time.deltaTime;
                swing = Mathf.Clamp(swing + swingVel * Time.deltaTime, -105f, 105f);
                // her head lags more and comes back slower (measured on the comparison clip: about 0.8 of your turn, up to ~110 deg)
                headSwing = Mathf.Clamp(headSwing - delta * headPush.Value, -110f, 110f);
                headSwingVel += (-headSwing * 12f - headSwingVel * 5f) * Time.deltaTime;
                headSwing = Mathf.Clamp(headSwing + headSwingVel * Time.deltaTime, -110f, 110f);
            }
            legFwd = fwd;
            g.transform.SetPositionAndRotation(cam.position + fwd * o.x + Vector3.up * o.y + right * o.z,
                Quaternion.LookRotation(legFwd) * Quaternion.Euler(0f, yaw.Value, 0f) * (ownActive ? Quaternion.Euler(Offset3(ownTurn.Value)) : Quaternion.identity));
            if (ownActive)
            {
                ApplyOwnPose();
                // leaning back turned her about her feet: put her hips (the seat on your arms) on the hold point instead
                var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
                var oo = Offset3(ownOffset.Value) + Offset3(ownOffsetBig.Value) * Mathf.Max(0f, ShrinkAlong.Real(g) / TrueSize.StartFor(g) - 1f); oo *= ShrinkAlong.Factor;   // a bigger her: a little more to the right
                if (hips != null) g.transform.position += cam.position + fwd * oo.x + Vector3.up * oo.y + right * oo.z - hips.position;
            }
        }


        private static Vector3 Offset3(string text)
        {
            var p = text.Split(','); var v = Vector3.zero;
            for (int i = 0; i < 3 && i < p.Length; i++) if (float.TryParse(p[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) v[i] = f;
            return v;
        }

        /// <summary>Walking with her costs stamina (more the bigger she is); true when it has run out.</summary>
        private static bool Strain()
        {
            var p = PlayerDriver.LocalPlayer;
            if (p == null || p.sprint == null || weight <= 0f) return false;
            Vector3 now = PlayerDriver.GetPlayerPosition(), d = now - lastPos; d.y = 0f; lastPos = now;
            if (Time.deltaTime <= 0f || d.magnitude / Time.deltaTime < 0.5f * ShrinkAlong.Factor) return false;   // standing still: no cost
            float max = p.sprint.GetMaxCharge;
            p.sprint.Offset(-max * carryStamina.Value * weight * (Brawny ? brawnyStamina.Value : 1f) * Time.deltaTime, updateChargeTime: true);   // like sprinting: also holds back the refill
            return p.sprint.charge <= 0.01f;
        }

        private static System.Collections.IEnumerator Unblush(GiantessExpressionManager ex)
        {
            yield return new WaitForSeconds(4f);
            if (ex != null) { ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent(); }
        }


        /// <summary>Both arms are full with her: the held item is put away, no throwing or using items (the game's own switch).</summary>
        private static InventoryDriver itemsOffOn;
        private static void ItemsOff(bool off)
        {
            var inv = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.inventoryDriver : null;
            if (off && itemsOffOn == null && inv != null) { inv.DisableActiveItemUsage(false, true); itemsOffOn = inv; }
            else if (!off && itemsOffOn != null) { if (itemsOffOn == inv) itemsOffOn.RenableActiveItemUsage(false, true); itemsOffOn = null; }
            if (!off && inv != null) Plugin.Log.LogInfo($"lift: hands free again (game locks left on your hands: {inv.disableActiveInventoryUsage}, free slot {inv.GetAvailableInventoryItemSlot()})");
        }

        private void Drop()
        {
            Active = false;
            ItemsOff(false);
            c?.End(); c = null;
            c2?.End(); c2 = null;
            var second = g2; g2 = null; Second = null;
            if (second != null && g != null) { IgnoreEachOther(g, second, false); }
            if (second != null) NoContact(second, false);
            if (g == null) return;
            NoContact(g, false);
            Vector3 side = Camera.main != null ? Camera.main.transform.right : Vector3.right; side.y = 0f;
            PutDown(g, stance, second != null ? side.normalized * 0.6f : Vector3.zero);
            if (second != null) PutDown(second, stance2, -side.normalized * 0.6f);
        }

        private void PutDown(Giantess g, CrawlAnim.Stance stance, Vector3 offset)
        {
            var p = PlayerDriver.LocalPlayer;
            Vector3 fwd = Camera.main != null ? Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized : g.transform.forward;
            Vector3 pos = (p != null ? PlayerDriver.GetPlayerPosition() : g.transform.position) + (fwd * 1f + offset) * ShrinkAlong.Factor;
            if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var hit, 10f, g.giantessIK != null ? (int)g.giantessIK.floorLayerMask : ~0)) pos = hit.point;
            // indoors the ground layer is the terrain under the house: put her on the floor you stand on
            float fl = IndoorFloor.FloorAt(pos, PlayerDriver.GetPlayerPosition().y + ShrinkAlong.Factor, pos.y);
            if (!float.IsNaN(fl) && IndoorFloor.Inside(g, pos)) { pos.y = fl; IndoorFloor.SetFloor(g, fl); }   // known now: her feet are planted right below (on the floor, not the terrain)
            // no roof (taken off, or a leyline outdoors): still on what you stand on, not on the terrain under it
            else if (!float.IsNaN(fl) && fl > pos.y + 0.02f && Mathf.Abs(fl - PlayerDriver.GetPlayerPosition().y) < 0.5f) { pos.y = fl; IndoorFloor.Place(g, pos); }
            Plugin.Log.LogInfo($"lift: put down at {pos.y:0.00} (floor {(float.IsNaN(fl) ? "none" : fl.ToString("0.00"))}, you at {PlayerDriver.GetPlayerPosition().y:0.00})");
            g.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-fwd));
            CrawlAnim.Limbs(g, false);
            QuietFeet.For(g, 0.7f);
            CrawlAnim.RegroundStance(g, stance);   // her feet are still in the held pose up in the air: plant them as she stood
            Carry.Instance.SwitchToIdle(g);
            Plugin.Log.LogInfo("lift: put down");
            // put down outside, away from the paths: she walks back to them (indoors she waits)
            if (!ShrinkAlong.Tiny(g) && !Physics.Raycast(pos + Vector3.up * 0.3f, Vector3.up, float.MaxValue, 4096, QueryTriggerInteraction.Collide) && GateWalk.Small(g) && !GateWalk.OnNetwork(g))
                GateWalk.ToPath(g, "put down");
        }
    }
}

namespace Manabound
{
    /// <summary>Her limbs destroy what they move through (ArmatureCollider movement capsule). Not while she is in your arms, nor while small.</summary>
    [HarmonyLib.HarmonyPatch(typeof(ArmatureCollider), "FixedUpdate")]
    internal static class LiftNoDestruction
    {
        private static readonly HarmonyLib.AccessTools.FieldRef<ArmatureCollider, UnityEngine.Vector3> last =
            HarmonyLib.AccessTools.FieldRefAccess<ArmatureCollider, UnityEngine.Vector3>("lastPosition");

        [HarmonyLib.HarmonyPrefix]
        private static bool Prefix(ArmatureCollider __instance)
        {
            if (Plugin.InLobby && !PlayerLift.Active) return true;   // missions only: the lobby keeps the game's own behaviour
            var g = __instance.GetComponentInParent<Giantess>() ?? GiantessManager.GetFirstGiantess;
            if (!PlayerLift.Holds(g) && (Indoors.Breaking || !(g != null && g.scale * 30f < Plugin.NoDestroyBelow.Value))) return true;
            last(__instance) = __instance.transform.position;
            return false;
        }
    }
}

namespace Manabound
{
    /// <summary>Carrying her slows you down by her size (PlayerLift.CarrySpeed).</summary>
    [HarmonyLib.HarmonyPatch(typeof(PlayerDriver), nameof(PlayerDriver.GetSpeedScale))]
    internal static class LiftSlowsYou
    {
        [HarmonyLib.HarmonyPostfix]
        private static void Postfix(ref float __result) { if (PlayerLift.Active) __result *= Mathf.Max(0.4f, PlayerLift.CarrySpeed * (PlayerLift.Exhausted ? 0.6f : 1f)); }   // below ~0.2 the controller barely moves at all
    }
}
