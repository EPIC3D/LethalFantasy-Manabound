using System;
using UnityEngine;

namespace Manabound
{
    public enum Mount { Hand, Shoulder, Neck, Back, Head, Chest, Foot, Thigh }

    /// <summary>Attaches the player to a point on the giantess using the game's own alt-camera
    /// (the same mechanism the revive uses), and drives a "selfie" camera while she walks.</summary>
    [DefaultExecutionOrder(-10000)]   // after animation, before PlayerDriver reads the anchors
    public class Carry : MonoBehaviour
    {
        internal enum Phase { Off, Approach, Grab, Hold, Carrying, PutDown }
        internal static Phase State = Phase.Off;
        internal static bool Active => State != Phase.Off;
        /// <summary>During the pickup the mod drives her animator; her own behaviour is paused.</summary>
        internal static bool Takeover => State != Phase.Off && State != Phase.Carrying;
        internal static Carry Instance;
        internal static Mount Where = Mount.Hand;
        internal static bool Selfie = false;

        private Giantess gts;
        private Transform anchor, cam;
        private float t, walkTimer, phaseTime;
        private Transform hand;          // the hand she picked the player up with
        private bool attached, inputHeld, diagnosed;

        private void Awake() => Instance = this;

        private void Update()
        {
            if (Plugin.InLobby && !Active) return;   // missions only
            // ask her for a ride: E standing at her feet (from 24 m on), R to be put down; Insert still toggles
            bool ask = false, down = false;
            if (!Plugin.InLobby && Input.GetKeyDown(PlayerLift.Key) && State == Phase.Off)
            {
                var g0 = GiantessManager.GetFirstGiantess;
                if (g0 != null && RideSize(g0) && Calm(g0) && NearFeet(g0) && PlayerLift.LookingAt(g0)) ask = true;   // hidden bonus: only after the small-size story
            }
            if ((Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(PlayerLift.Key)) && (State == Phase.Carrying || State == Phase.Hold)) down = true;
            if (ask || down || Input.GetKeyDown(Plugin.CarryKey.Value))
            {
                Log($"{Plugin.CarryKey.Value} pressed in {State}");
                if (State == Phase.Off) Begin();
                else if (State == Phase.Carrying || State == Phase.Hold) StartPutDown();
                else Stop();
            }
            if (!Active) return;
            if (gts == null || PlayerDriver.LocalPlayer == null) { Stop(); return; }
            if (State == Phase.Carrying && !RideSize(gts) && gts.scale * 30f >= 90f) { Log("carry: she outgrew 90 m, putting you down"); StartPutDown(); }
            if (attached && Input.GetKeyDown(Plugin.MountKey.Value)) { do Where = (Mount)(((int)Where + 1) % Enum.GetValues(typeof(Mount)).Length); while (Where == Mount.Foot || Where == Mount.Neck || Where == Mount.Back); Log($"mount -> {Where}"); }   // no foot ride (her steps count as hits); neck and back only for crawling
            if (attached && Input.GetKeyDown(Plugin.CamKey.Value)) { Selfie = !Selfie; Attach(); Log($"camera -> {(Selfie ? "selfie" : "free")}"); }
            if (attached) Mounts.Tune(Where, gts.scale);
            // crawling through a gate: off her head / shoulder onto her back, and back up afterwards
            if (attached)
            {
                bool crawling = GateWalk.IsCrawling(gts);
                if (crawling && crawlFrom == null && (Where == Mount.Head || Where == Mount.Shoulder || Where == Mount.Chest || Where == Mount.Thigh))
                { crawlFrom = Where; Where = Where == Mount.Chest ? Mount.Hand : Mount.Back; Log($"crawl: onto her {Where}"); }
                else if (!crawling && crawlFrom != null) { Where = crawlFrom.Value; crawlFrom = null; Log($"crawl over: back to {Where}"); }
            }
            phaseTime += Time.deltaTime;
            switch (State)
            {
                case Phase.Approach: UpdateApproach(); break;
                case Phase.Grab: UpdateGrab(); break;
                case Phase.Hold: if (phaseTime > Plugin.HoldSeconds.Value) StartCarrying(); break;
                case Phase.Carrying: if (Plugin.ForceWalk.Value) KeepWalking(); break;
                case Phase.PutDown: UpdatePutDown(); break;
            }
        }

        /// <summary>The player stands by one of her feet (within about a foot length of it).</summary>
        /// <summary>Where she puts you when she picks you up, by the major blessing of the run: her charm (Maiden, Mommy,
        /// Caretaker, Goddess) between her breasts, warmth on her shoulder, well rested on her head, blessed steps on her thigh.</summary>
        internal static Mount BlessingMount()
        {
            LevelBlessing b = null;
            try { b = SceneLoader.InstanceData.GetLoadedMajorBlessing; } catch { }
            var m = b is LevelBlessingOmori ? Mount.Chest : b is LevelBlessingShield ? Mount.Shoulder : b is LevelBlessingRested ? Mount.Head
                : b is LevelBlessingSteppies ? Mount.Thigh : Mount.Chest;
            Plugin.Log.LogInfo($"carry: major blessing {(b != null ? b.GetType().Name : "none")} -> {m}");
            return m;
        }

        /// <summary>Ride sizes: 24-90 m after the small-size story; above 90 m only with the foot climber minor perk.</summary>
        internal static bool RideSize(Giantess g)
        {
            float m = g.scale * 30f;
            if (m < 24f) return false;
            if (m < 90f) return Weak.StoryRun;
            try { return SceneLoader.InstanceData.GetLoadedMinorBlessing is LevelBlessingFootGrab; } catch { return false; }
        }

        /// <summary>Only while she just stands or walks: never in the middle of a stomp (e.g. a shield house), growth, event...</summary>
        internal static bool Calm(Giantess g)
        {
            var b = g.aiLogic != null ? g.aiLogic.currentBehaviour : null;
            return b is GiantessBehaviourStandIdle || b is GiantessBehaviourStompWalking || b is GiantessBehaviourLargeModeStandIdle
                || b is GiantessBehaviourLargeModeStompWalking || b is GiantessBehaviourCasualWalking;
        }

        internal static bool NearFeet(Giantess g)
        {
            var a = g.animator;
            if (a == null) return false;
            Vector3 me = PlayerDriver.GetPlayerPosition();
            float reach = Mathf.Max(2f, g.scale * 24f * 0.15f);
            foreach (var b in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
            {
                var t = a.GetBoneTransform(b);
                if (t != null && Vector3.Distance(new Vector3(t.position.x, me.y, t.position.z), me) < reach) return true;
            }
            return false;
        }

        private Mount? crawlFrom;

        private void SetPhase(Phase p) { State = p; phaseTime = 0f; Log($"phase -> {p}"); }

        private Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        /// <summary>She turns to the player; the player is walked to a spot in front of her feet (as the lobby call does).</summary>
        private void UpdateApproach()
        {
            var p = PlayerDriver.LocalPlayer;
            p.controller.m_OverrideInput_TargetLocation = p.GetPlayerPositionLocal();   // the player stays put
            Vector3 dir = Flat(p.GetPlayerPositionLocal() - gts.GetPosition());
            var want = Quaternion.LookRotation(dir, Vector3.up);
            gts.SetRotation(Quaternion.RotateTowards(gts.GetRotation(), want, 60f * Time.deltaTime));
            if (Quaternion.Angle(gts.GetRotation(), want) < 5f || phaseTime > 4f)
            {
                gts.animator.CrossFadeInFixedTime("GrabPlayer", 0.3f);
                SetPhase(Phase.Grab);
            }
        }

        /// <summary>Her own grab animation; its "grab" event (or a fallback time) puts the player in her hand.</summary>
        private void UpdateGrab()
        {
            var info = gts.animator.GetCurrentAnimatorStateInfo(0);
            bool inGrab = info.IsName("GrabPlayer");
            if (!attached && ((inGrab && info.normalizedTime > 0.6f) || phaseTime > 5f)) { Log("grab event not seen, using fallback"); OnGrab(); }
            if ((inGrab && info.normalizedTime > 0.95f) || phaseTime > 8f)
            {
                if (!attached) OnGrab();
                gts.animator.CrossFadeInFixedTime("HoldPlayer", 0.4f);
                SetPhase(Phase.Hold);
            }
        }

        /// <summary>Called on the grab animation event.</summary>
        internal void OnGrab()
        {
            if (attached || gts == null) return;
            var p = PlayerDriver.LocalPlayer;
            Transform l = HandT(gts.giantessIK?.leftHandIK), r = HandT(gts.giantessIK?.rightHandIK);
            Vector3 pp = p.GetPlayerPositionLocal();
            hand = l == null ? r : r == null ? l : (Vector3.Distance(l.position, pp) <= Vector3.Distance(r.position, pp) ? l : r);
            attached = true;
            Where = BlessingMount();   // where she puts you depends on your major blessing
            Place();
            p.Uncrouch();
            Attach(1f);
            Log($"grabbed into {(hand == l ? "left" : "right")} hand");
        }

        private static Transform HandT(GiantessHandIK h) => h != null && h.hand != null ? h.hand.centerTransform.playerTransform : null;

        private void StartCarrying()
        {
            ReleaseInput();
            gts.animator.CrossFadeInFixedTime("Idle", 0.6f);   // her idle waits for the Idle state before it can finish
            SwitchTo(typeof(GiantessBehaviourStandIdle));   // a clean state, her walk starts from here
            SetPhase(Phase.Carrying);
        }

        /// <summary>Puts any giantess cleanly into her idle (used by the crawl test).</summary>
        /// <summary>Measured: head bone above her root (feet), in world units (1 unit = 1 m).</summary>
        internal static float HeadHeight(Giantess g)
        {
            var h = g.animator != null && g.animator.isHuman ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return h == null ? 0f : h.position.y - g.transform.position.y;
        }

        internal void SwitchToIdle(Giantess g)
        {
            var keep = gts; gts = g;
            try { g.animator.CrossFadeInFixedTime("Idle", 0.4f); SwitchTo(typeof(GiantessBehaviourStandIdle)); } finally { gts = keep; }
        }

        /// <summary>Ends her current behaviour properly and starts another one from its beginning.</summary>
        private void SwitchTo(Type t)
        {
            var ai = gts.aiLogic;
            var b = ai?.GetBehaviour(t);
            if (b == null) return;
            Jobs.GiveBack(ai);
            try { ai.currentBehaviour?.BehaviourEnd(ai); } catch (Exception e) { Log("BehaviourEnd: " + e.Message); }
            ai.previousBehaviour = ai.currentBehaviour;
            ai.nextBehaviourQueue = default;
            ai.nextMovementPath = null;
            // a growth spurt queued meanwhile (e.g. during a pose) was just dropped: let the game queue it again
            if (gts.growth != null && !(b is GiantessBehaviourGrow)) gts.growth.wantsToGrowTrigger = false;
            ai.currentBehaviour = b;
            b.BehaviourStart(ai);
        }

        private void LockInput()
        {
            if (inputHeld) return;
            var p = PlayerDriver.LocalPlayer;
            p.controller.m_OverrideInput++;
            p.immuneToStun++;
            p.controller.m_OverrideInput_TargetLocation = p.GetPlayerPositionLocal();
            inputHeld = true;
        }

        /// <summary>She stops, crouches and sets the player down on the ground under her hand.</summary>
        private void StartPutDown()
        {
            SwitchTo(typeof(GiantessBehaviourStandIdle));
            gts.animator.CrossFadeInFixedTime("PetCrouchIntro", 0.4f);
            SetPhase(Phase.PutDown);
        }

        private void UpdatePutDown()
        {
            var info = gts.animator.GetCurrentAnimatorStateInfo(0);
            if (attached && ((info.IsName("PetCrouchIntro") && info.normalizedTime > 0.85f) || phaseTime > 3f))
            {
                var p = PlayerDriver.LocalPlayer;
                Vector3 at = hand != null ? hand.position : anchor.position;
                Vector3 ground = AttachToGroundBase.GetGroundPosition(at);
                p.DisableAltCamFree(0.8f);
                p.Warp(ground);
                attached = false;
                gts.animator.CrossFadeInFixedTime("Idle", 0.6f);
                Log("put down");
            }
            if (!attached && phaseTime > 4f)
            {
                SwitchTo(typeof(GiantessBehaviourStandIdle));
                State = Phase.Off;
                Log("carry OFF");
            }
        }

        private void ReleaseInput()
        {
            if (!inputHeld) return;
            var p = PlayerDriver.LocalPlayer;
            if (p != null) { p.controller.m_OverrideInput--; p.immuneToStun--; }
            inputHeld = false;
        }

        private void Begin()
        {
            gts = GiantessManager.GetFirstGiantess;
            if (gts == null || PlayerDriver.LocalPlayer == null) { Log("no giantess or player here"); return; }
            if (anchor == null)
            {
                anchor = new GameObject("Manabound.Mount").transform;
                cam = new GameObject("Manabound.Cam").transform;
                cam.SetParent(anchor, false);
                DontDestroyOnLoad(anchor.gameObject);
            }
            if (!diagnosed) { Diagnose(); diagnosed = true; }
            t = 0f;
            attached = false;
            hand = null;
            Where = BlessingMount();   // where she puts you depends on your major blessing
            LockInput();
            SwitchTo(typeof(GiantessBehaviourStandIdle));
            SetPhase(Phase.Approach);
            Log($"pickup start, gts scale {gts.scale:0.00}");
        }

        private static readonly string[] States = { "GrabPlayer", "HoldPlayer", "PetCrouch", "PetCrouchIntro", "Idle", "IdleAlt", "Crouch", "Kneel", "Sit", "PickUp", "GrabFood", "Revive" };

        /// <summary>One-off report: which behaviours this giantess has and which animator states exist.</summary>
        private void Diagnose()
        {
            try
            {
                var ai = gts.aiLogic;
                if (ai != null && ai.behaviours != null)
                    Log("behaviours: " + string.Join(", ", Array.ConvertAll(ai.behaviours, b => b == null ? "null" : b.GetType().Name)));
                var a = gts.animator;
                if (a == null) return;
                var found = new System.Collections.Generic.List<string>();
                foreach (var st in States)
                    for (int l = 0; l < a.layerCount; l++)
                        if (a.HasState(l, Animator.StringToHash(st))) { found.Add($"{st}@{a.GetLayerName(l)}"); break; }
                Log($"animator states found: {string.Join(", ", found)}");
                if (a.runtimeAnimatorController != null)
                    Log("clips: " + string.Join(", ", Array.ConvertAll(a.runtimeAnimatorController.animationClips, c => c.name)));
            }
            catch (Exception e) { Log("diagnose failed: " + e.Message); }
        }

        private void Attach(float lerp = 1f)
        {
            var p = PlayerDriver.LocalPlayer;
            if (Selfie) p.SetAltCamStatic(anchor, cam, new PlayerDriver.CameraTransformParameters(lerp, lerp));
            else p.SetAltCamFree(anchor, null, new PlayerDriver.CameraTransformParameters(lerp, lerp, resetRealRotation: true));
        }

        /// <summary>Scene change: forget everything (her and the player objects are gone).</summary>
        internal void ResetState() { State = Phase.Off; attached = false; gts = null; }

        private void Stop()
        {
            bool wasAttached = attached;
            ReleaseInput();
            if (gts != null) { gts.animator.CrossFadeInFixedTime("Idle", 0.5f); SwitchTo(typeof(GiantessBehaviourStandIdle)); }
            State = Phase.Off;
            attached = false;
            var p = PlayerDriver.LocalPlayer;
            if (p != null && wasAttached)
            {
                p.DisableAltCamFree(0.5f);
                p.Warp(AttachToGroundBase.GetGroundPosition(anchor.position));
            }
            Log("carry OFF");
        }

        private void KeepWalking()
        {
            if ((walkTimer -= Time.deltaTime) > 0f) return;
            walkTimer = 1f;
            var ai = gts.aiLogic;
            if (ai == null || ai.nextBehaviourQueue.behaviour != null || ai.IsCurrentBehaviourMovementType()) return;
            var b = ai.GetBehaviour(typeof(GiantessBehaviourCasualWalking)) ?? ai.GetBehaviour(typeof(GiantessBehaviourStompWalking));
            if (b != null) ai.QueueBehaviour(new GiantessAI.BehaviourPayload(b, null));
        }

        private void LateUpdate()
        {
            if (!Active || gts == null || !attached) return;
            t += Time.deltaTime;
            Place();
        }

        private Transform Bone(HumanBodyBones b) => gts.animator != null ? gts.animator.GetBoneTransform(b) : null;

        /// <summary>World position of the mount point and the size unit (hips-to-head distance).</summary>
        private void Place()
        {
            var head = Bone(HumanBodyBones.Head);
            var hips = Bone(HumanBodyBones.Hips);
            if (head == null || hips == null) return;
            float u = Vector3.Distance(head.position, hips.position);
            Vector3 up = Vector3.up;
            // facing of her body, not of her root: turn animations rotate the body ahead of the root
            Vector3 fwd = Vector3.ProjectOnPlane(gts.transform.forward, up).normalized;
            var lu = Bone(HumanBodyBones.LeftUpperArm); var ru = Bone(HumanBodyBones.RightUpperArm);
            if (lu != null && ru != null)
            {
                var bf = Vector3.Cross(Vector3.ProjectOnPlane(ru.position - lu.position, up), up);
                if (bf.sqrMagnitude > 1e-6f) fwd = bf.normalized;
            }

            Transform baseT;
            switch (Where)
            {
                case Mount.Shoulder: baseT = Bone(HumanBodyBones.LeftUpperArm) ?? head; break;
                case Mount.Neck: baseT = Bone(HumanBodyBones.Neck) ?? head; break;
                case Mount.Back: baseT = Bone(HumanBodyBones.UpperChest) ?? Bone(HumanBodyBones.Chest) ?? hips; break;
                case Mount.Head: baseT = head; break;
                case Mount.Chest: baseT = Bone(HumanBodyBones.UpperChest) ?? Bone(HumanBodyBones.Chest) ?? head; break;
                case Mount.Foot: baseT = Bone(HumanBodyBones.LeftToes) ?? Bone(HumanBodyBones.LeftFoot) ?? hips; break;
                case Mount.Thigh: baseT = Bone(HumanBodyBones.LeftUpperLeg) ?? hips; break;
                default: baseT = hand != null ? hand : (Bone(HumanBodyBones.LeftHand) ?? hips); break;
            }
            // Offset: a part that grows with her (fraction of her hips-to-head size) and a part in plain metres
            // (the player's own size does not change: at 24 m the same fraction is 4x too small).
            Vector3 o = Mounts.Get(Where, gts.scale);
            Vector3 right = Vector3.Cross(up, fwd);
            Vector3 basePos = baseT.position;
            if (Where == Mount.Thigh) { var knee = Bone(HumanBodyBones.LeftLowerLeg); if (knee != null) basePos = (baseT.position + knee.position) * 0.5f; }   // the middle of her left thigh
            Vector3 pos = basePos + (fwd * o.x + up * o.y + right * o.z) * u + up * Mounts.Lift(Where, gts.scale);
            anchor.position = pos;
            anchor.rotation = Quaternion.LookRotation(fwd, up);

            // Selfie camera: slowly turns from her face to the view ahead and back, with a little handheld sway.
            Vector3 face = head.position + fwd * 0.08f * u;
            Vector3 ahead = pos + fwd * 4f * u - up * 0.6f * u;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(t * 2f / Plugin.SelfieCycle.Value, 1f));
            Vector3 toFace = face - pos, toView = ahead - pos;
            Vector3 look = Vector3.Slerp(toFace.normalized, toView.normalized, k);
            float s = Plugin.Sway.Value;
            var sway = Quaternion.Euler((Mathf.PerlinNoise(t * 0.35f, 0f) - 0.5f) * 3f * s, (Mathf.PerlinNoise(0f, t * 0.3f) - 0.5f) * 4f * s, (Mathf.PerlinNoise(t * 0.25f, 7f) - 0.5f) * 2f * s);
            cam.rotation = Quaternion.LookRotation(look, up) * sway;
        }

        private GUIStyle style;

        /// <summary>Debug overlay, top right (nothing of the game's HUD is there).</summary>

        private void OnGUI()
        {
            if (!Plugin.ShowOverlay.Value) return;
            var g = gts != null ? gts : GiantessManager.GetFirstGiantess;
            if (g == null) return;
            if (style == null)
                style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontSize = 16, normal = { textColor = Color.white } };
            var beh = g.aiLogic?.currentBehaviour;
            string behName = beh == null ? "-" : beh.GetType().Name.Replace("GiantessBehaviour", "");
            if (beh is GiantessBehaviourCasualWalking cw) behName += $" ({cw.state})";
            string text = $"Manabound | {behName} | scale {g.scale:0.000} ({g.scale * 30f:0.0} m, head {HeadHeight(g):0.0} m)"
                + $"\nwalk: {GateWalk.LastPath}{(GateWalk.IsCrawling(g) ? " | CRAWLING" : "")}{(GateWalk.ComeHere ? " | CALLED" : "")}{(GateWalk.Follow ? (GateWalk.PlayerElsewhere ? " | FOLLOW: coming to you" : " | FOLLOW: roaming your zone") : "")}"
                + (g.growth != null ? $"\ngrowth {g.growth.growthCharge:0.0}/{g.growth.growthMaxCharge:0.0} passive {g.growth.growthPassiveSpeed:0.00} x{g.growth.growthSpeed:0.00}{(g.growth.reachedScaleCap ? " CAP" : "")}{(g.growth.completedNutrition ? " FED" : "")} | food {g.growth.currentNutrition:0.0}/{g.growth.targetNutrition:0.0}" : "")
                + (Active ? $"\ncarry {State}: {Where} | {(Selfie ? "selfie" : "free")}" : "");
            var r = new Rect(Screen.width - 712, 12, 700, 100);
            var shadow = new Rect(r.x + 1, r.y + 1, r.width, r.height);
            var c = style.normal.textColor;
            style.normal.textColor = Color.black; GUI.Label(shadow, text, style);
            style.normal.textColor = c; GUI.Label(r, text, style);
        }

        private static void Log(string m) => Plugin.Log.LogInfo(m);
    }
}

namespace Manabound
{
    /// <summary>At her feet (from 24 m): the game's own interaction prompt offers the ride (E).</summary>
    [HarmonyLib.HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
    internal static class RidePrompt
    {
        internal static bool Offered()
        {
            if (Plugin.InLobby || Carry.State != Carry.Phase.Off || GiantessManager.Instance == null) return false;
            var g = GiantessManager.GetFirstGiantess;
            return g != null && Carry.RideSize(g) && Carry.Calm(g) && Carry.NearFeet(g) && PlayerLift.LookingAt(g);
        }

        private static void Postfix(ref string __result)
        {
            if (!string.IsNullOrEmpty(__result)) return;
            if (PlayerLift.CanLift()) { __result = Localization.CreateButtonPromptText(PlayerLift.Key.ToString(), "Carry"); return; }
            if (!Offered()) return;
            __result = Localization.CreateButtonPromptText(PlayerLift.Key.ToString(), "Ask for a ride");
        }
    }

    /// <summary>The pointing hand over the prompt, like the lobby's "Press E: Call".</summary>
    [HarmonyLib.HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetInteractableType))]
    internal static class RideHand
    {
        private static void Postfix(ref InteractableType __result)
        {
            if (__result == InteractableType.None && (RidePrompt.Offered() || PlayerLift.CanLift())) __result = InteractableType.Interact;
        }
    }
}

namespace Manabound
{
    /// <summary>No grabbing onto her body (E) while you carry her or ride her: you would carry each other and fly off.</summary>
    [HarmonyLib.HarmonyPatch(typeof(GrabFoot), nameof(GrabFoot.CanMainInteract))]
    internal static class NoGrabWhileCarrying
    {
        private static void Postfix(GrabFoot __instance, ref bool __result)
        {
            if (!__result) return;
            var g = __instance.giantess != null ? __instance.giantess : GiantessManager.Instance != null ? GiantessManager.GetFirstGiantess : null;   // the one whose foot it is
            bool lobby = SetupManager.Instance != null && SetupManager.Instance.isLobby;
            if (PlayerLift.Active || Carry.Active || (!lobby && g != null && g.scale * 30f < 90f && (!(CrawlTest.Active && CrawlTest.Instance != null && CrawlTest.Instance.Target == g) || g.scale * 30f < 24f))) __result = false;   // no foot climbing while carried / carrying, nor below 90 m unless she kneels / crawls (feeding) – the size limit is not for the lobby
        }
    }
}
