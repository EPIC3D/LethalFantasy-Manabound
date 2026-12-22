using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>Throw food into Akipo's mouth: while you aim a throw (right click held, trajectory shown) near her she
    /// opens her mouth; a thrown food item that reaches her mouth is eaten: growth bar charge + food (nutrition).</summary>
    internal class Feeding : MonoBehaviour
    {
        private static ConfigEntry<bool> enabled;
        private static ConfigEntry<string> pose;
        private static ConfigEntry<float> standUpAfter, maxHeight;
        private static ConfigEntry<float> mouthDown, crawlHeadDown;
        private static ConfigEntry<bool> showMouth;
        private GameObject marker;
        private static Vector3 lastMouth; private static float lastU;
        private static Vector3 lastHead, lastFwd;
        private float turnedAt = -1f;
        private bool turning;
        private CrawlAnim.Stance stance;
        private static ConfigEntry<float> nutrition, growth, mouthRadius, openDistance;
        private static readonly List<(GrabbableItem item, float time, Vector3 last, float best)> flying = new List<(GrabbableItem, float, Vector3, float)>();
        private Giantess open;
        private bool posed;
        private Giantess fed;   // the one the feeding pose was started on (the turn can pass to her twin meanwhile)
        internal static bool Inviting;   // feeding pose on or mouth open for a throw: the wish icon shows at any distance
        private float lastAim, lastOpen = -99f;
        internal static float GrowthPerFood => growth.Value;
        private static ConfigEntry<float> bothSmall;
        /// <summary>Several small ones to feed at once: each food counts this many times (2 = half the food is enough).</summary>
        private static float Bonus
        {
            get
            {
                var gm = GiantessManager.Instance; if (gm == null) return 1f;
                int n = 0; foreach (var x in gm.giantesses) if (Allowed(x)) n++;
                return n > 1 ? Mathf.Max(1f, bothSmall.Value) : 1f;
            }
        }
        internal static bool Allowed(Giantess g) => enabled.Value && g != null && g.scale * 30f < maxHeight.Value;
        internal static bool Standing;   // standing still for feeding (small sizes): her AI is paused
        private string skipped;

        internal static void Bind(ConfigFile cfg)
        {
            enabled = cfg.Bind("Feeding", "Enabled", true, "Throw food into her mouth to feed her.");
            nutrition = cfg.Bind("Feeding", "Nutrition5", 0.2f, "Hand feeding gives this share of what the item would give through the crucible (a full crucible = 100 food; each item fills it by its value). 0 = no food.");
            growth = cfg.Bind("Feeding", "Growth", 10f, "Growth bar charge per item eaten (small-size bar max = SmallGrowthBar).");
            bothSmall = cfg.Bind("Feeding", "BothSmallBonus", 2f, "While both twins are small (below MaxHeight) each food counts this many times: 2 = half the food is enough. 1 = off.");
            mouthRadius = cfg.Bind("Feeding", "MouthRadius2", 0.22f, "Hit radius around her mouth, as a fraction of her hips-to-head size (at least 0.15 m).");
            pose = cfg.Bind("Feeding", "Poses2", "5:Crouch,18:Sit,36:Crawl", "Pose by her height when you get ready to throw: from N m on this pose (Crouch, Lap, Sit, Crawl); below the first she stands.");
            standUpAfter = cfg.Bind("Feeding", "StandUpAfter2", 12f, "She gets up this many seconds after you stop aiming.");
            maxHeight = cfg.Bind("Feeding", "MaxHeight", 90f, "From this height on (m) the game works as usual: no throw feeding.");
            mouthDown = cfg.Bind("Feeding", "MouthBelowEyes", 0.10f, "Mouth this far below her eyes (fraction of her hips-to-head size).");
            crawlHeadDown = cfg.Bind("Feeding", "CrawlHeadDown", 25f, "On all fours for feeding her head tilts down this much (degrees).");
            showMouth = cfg.Bind("Feeding", "ShowMouth2", false, "Debug: a see-through ball shows the mouth hit zone while her mouth is open.");
            openDistance = cfg.Bind("Feeding", "OpenDistance", 40f, "She opens her mouth when you aim within this many of her heights.");
        }

        /// <summary>Her collision shapes that are not part of her hierarchy (the game's static colliders that follow her
        /// knees, arms...) are found around the flying food each frame and ignored too, so it reaches her mouth.</summary>
        private static void PassThrough(GrabbableItem item, Vector3 at, float radius)
        {
            var mine = item.GetComponentsInChildren<Collider>();
            if (mine.Length == 0) return;
            foreach (var c in Physics.OverlapSphere(at, radius, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c.GetComponentInParent<GiantessStaticCollider>() == null && c.GetComponentInParent<Giantess>() == null) continue;
                foreach (var ic in mine) if (ic != null && ic != c) Physics.IgnoreCollision(ic, c, true);
            }
        }

        internal static void Thrown(GrabbableItem item)
        {
            if (!enabled.Value || item == null || item.properties == null || !(item.properties.isFoodItem || Potions.Is(item))) return;
            flying.Add((item, Time.time, item.transform.position, float.MaxValue));
            // her head/body colliders would bounce it off before it reaches the mouth zone: let it pass through her
            var g = GiantessManager.Instance != null ? Weak.Turn : null;
            if (g == null) return;
            var mine = item.GetComponentsInChildren<Collider>();
            foreach (var hc in g.GetComponentsInChildren<Collider>())
                foreach (var ic in mine)
                    if (hc != null && ic != null) Physics.IgnoreCollision(ic, hc, true);
        }

        internal static bool MouthPos(Giantess g, out Vector3 pos) => Mouth(g, out pos, out _);

        private static bool Mouth(Giantess g, out Vector3 pos, out float u)
        {
            pos = Vector3.zero; u = 0f;
            var a = g.animator;
            if (a == null || !a.isHuman) return false;
            Transform head = a.GetBoneTransform(HumanBodyBones.Head), hips = a.GetBoneTransform(HumanBodyBones.Hips), neck = a.GetBoneTransform(HumanBodyBones.Neck);
            if (head == null || hips == null) return false;
            u = Vector3.Distance(head.position, hips.position);
            // the head's own up (neck -> head) and face direction, so the point follows the head when she bends
            Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
            Transform le = a.GetBoneTransform(HumanBodyBones.LeftEye), re = a.GetBoneTransform(HumanBodyBones.RightEye), jaw = a.GetBoneTransform(HumanBodyBones.Jaw);
            Vector3 eyes = le != null && re != null ? (le.position + re.position) * 0.5f : Vector3.zero;
            Vector3 fwd = eyes != Vector3.zero ? Vector3.ProjectOnPlane(eyes - head.position, up).normalized : g.transform.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = g.transform.forward;
            if (g.mouthTransform != null) pos = g.mouthTransform.position;   // the game's own mouth point (crucible orbs fly here)
            else if (jaw != null) pos = jaw.position + fwd * 0.04f * u;
            else if (eyes != Vector3.zero) pos = eyes - up * mouthDown.Value * u + fwd * 0.03f * u;
            else pos = head.position + up * 0.05f * u + fwd * 0.15f * u;
            lastMouth = pos; lastU = u; lastHead = head.position + up * 0.06f * u; lastFwd = fwd;
            return true;
        }

        private static Giantess turnOf;
        private static float turnScale, lastScale, stillSince;
        /// <summary>She grew a step while it was her turn (on food she had not asked for, a potion...): the other one's turn, or one of
        /// them could be fed all the way up alone. True when the turn has passed on.</summary>
        private static bool GrewOnTurn(Giantess g)
        {
            if (g == null || ShrinkAlong.Tiny(g)) return false;
            if (g != turnOf || g.scale < turnScale) { turnOf = g; turnScale = lastScale = g.scale; stillSince = Time.time; return false; }   // a new turn, or shrunk by a revive
            if (!Mathf.Approximately(g.scale, lastScale)) { lastScale = g.scale; stillSince = Time.time; }
            if (g.scale < turnScale * 1.1f || Time.time - stillSince < 0.5f || (g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourGrow)) return false;   // let her finish
            turnScale = g.scale;
            bool other = false;
            foreach (var x in GiantessManager.Instance.giantesses) if (x != null && x != g && Allowed(x)) other = true;
            if (!other) return false;   // nobody else to feed
            Plugin.Log.LogInfo($"feeding: {g.name} grew to {g.scale * 30f:0.0} m on her turn");
            FoodWish.Ate(); Weak.NextTurn(); FoodWish.Pick();
            return true;
        }

        private void Update()
        {
            if (!enabled.Value || Plugin.InLobby || GiantessManager.Instance == null) { SetOpen(null); flying.Clear(); Standing = posed = Inviting = false; return; }
            var g = Weak.Turn;
            if (GrewOnTurn(g)) g = Weak.Turn;
            if (posed && fed != g) EndPose("the turn passed on");
            var p = PlayerDriver.LocalPlayer;
            if (g == null || p == null || g.scale * 30f >= maxHeight.Value || !Mouth(g, out var mouth, out float u)) { SetOpen(null); flying.Clear(); Standing = Inviting = false; return; }

            // aiming a throw near her: open mouth
            var inv = p.inventoryDriver;
            bool aiming = inv != null && inv.throwTrajectorLineRenderer != null && inv.throwTrajectorLineRenderer.enabled && !PlayerLift.Active;
            float height = Mathf.Max(1f, g.scale * 30f);
            bool near = aiming && Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.transform.position) < openDistance.Value * height;
            if (near || flying.Count > 0) lastOpen = Time.time;   // stays open while the food flies
            SetOpen(Time.time - lastOpen < 1.5f ? g : null);
            // the feeding pose only when you are close and aim at her (not from anywhere on the map)
            bool close = near && PlayerLift.LookingAt(g) && Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.transform.position) < Mathf.Max(8f, height * 1.5f);
            FeedPose(g, close);
            Inviting = posed || Time.time - lastOpen < 1.5f;

            // thrown food reaching her mouth
            float r = Mathf.Max(0.15f, mouthRadius.Value * u);
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var (item, t, last, best) = flying[i];
                bool gone = item == null || item.owner != null || Time.time - t > 4f;
                if (gone)
                {
                    if (best < float.MaxValue) Plugin.Log.LogInfo($"feeding: miss, closest {best:0.00} m from her mouth (hit radius {r:0.00} m, she is {g.scale * 30f:0.0} m)");
                    flying.RemoveAt(i); continue;
                }
                Vector3 now = item.transform.position;
                PassThrough(item, now, Mathf.Max(1.5f, u * 0.6f));
                float d = DistToSegment(mouth, last, now);
                flying[i] = (item, t, now, Mathf.Min(best, d));
                // the item's own size counts: its pivot may stay just outside while the food itself is in the mouth
                var rend = item.GetComponentInChildren<Renderer>();
                float itemR = rend != null ? Mathf.Min(rend.bounds.extents.magnitude, r) : 0f;
                // her face counts too: with her head bowed (sitting, crawling) food hits the face / forehead before the mouth
                float dh = DistToSegment(lastHead, last, now);
                bool face = dh < 0.32f * u + itemR && Vector3.Dot(now - lastHead, lastFwd) > -0.1f * u;
                if (d > r + itemR && !face) continue;   // swept: a fast item may pass the mouth between frames
                flying.RemoveAt(i);
                if (Potions.Is(item)) { Potions.Drink(g, item); continue; }   // no meal: wish and turn stay
                if (!FoodWish.Accepts(item)) { FoodWish.Spit(g, item, mouth, u); continue; }
                bool sulk = FoodWish.GivesIn(item);
                Eat(g, item, FoodWish.Portions(item), sulk);
                if (sulk) { FoodWish.Sulk(g); continue; }   // the wish stays
                FoodWish.Ate(); Weak.NextTurn(); FoodWish.Pick();
            }
        }

        /// <summary>Getting ready to throw: she stops, takes the feeding pose and turns to you; up again after a while.</summary>
        private void FeedPose(Giantess g, bool near)
        {
            var ct = CrawlTest.Instance;
            if (ct == null) return;
            if (near) lastAim = Time.time;
            if (posed && !Standing && !CrawlTest.Active) posed = false;   // ended elsewhere (key)
            string want = PoseFor(g.scale * 30f);
            if (near && !posed)
            {
                string why = Weak.OtherSits(g) ? "she sits already" : CrawlTest.Active ? "another pose is on" : Carry.Active ? "carrying" : PlayerLift.Active ? "in your arms"
                     : GateWalk.IsCrawling(g) ? "crawling through a gate" : null;
                bool cross = FoodWish.Cross(g);
                if (why == null && string.IsNullOrEmpty(want))
                {
                    fed = g;
                    stance = CrawlAnim.Snapshot(g);
                    Carry.Instance.SwitchToIdle(g);   // small: she just stands still
                    Standing = posed = turning = true;
                    Plugin.Log.LogInfo("feeding: she stands still for you");
                    if (cross) FoodWish.Forgive(g); else Talk.Say(g, Talk.FeedReady);
                }
                else if (why == null)
                {
                    fed = g; posed = turning = ct.StartPose(want, g);
                    if (!posed) why = "pose " + want + " could not start";
                    else { Plugin.Log.LogInfo("feeding: pose " + want); if (cross) FoodWish.Forgive(g); else Talk.Say(g, Talk.FeedReady); }
                }
                if (why != null && why != skipped) Plugin.Log.LogInfo("feeding: no pose, " + why);
                skipped = why;
            }
            if (!posed) return;
            Vector3 to = Vector3.ProjectOnPlane(PlayerDriver.GetPlayerPosition() - g.transform.position, Vector3.up);
            if (to.sqrMagnitude > 0.01f)
            {
                var want2 = Quaternion.LookRotation(to);
                if (turning && Quaternion.Angle(g.transform.rotation, want2) > 3f)
                {
                    g.transform.rotation = Quaternion.RotateTowards(g.transform.rotation, want2, 60f * Time.deltaTime);
                    turnedAt = Time.time;
                }
                else if (turning)
                {
                    turning = false;   // turned to you once: then she stays put
                    if (turnedAt > 0f && Standing) CrawlAnim.RegroundStance(g, stance);   // feet stayed while she turned: turn them with her
                    turnedAt = -1f;
                }   // feet stayed where they were: plant them anew
            }
            bool full = g.growth != null && g.growth.growthCharge >= g.growth.growthMaxCharge;   // growth bar full: up at once, she grows
            if (full || Time.time - lastAim > standUpAfter.Value)
                EndPose("done");
        }

        private void EndPose(string why)
        {
            var ct = CrawlTest.Instance;
            if (Standing) { if (turnedAt > 0f && fed != null) CrawlAnim.RegroundStance(fed, stance); }
            else if (ct != null && CrawlTest.Active && ct.Target == fed) ct.Stop();
            Standing = posed = turning = false; turnedAt = -1f; fed = null;
            Plugin.Log.LogInfo($"feeding: {why}, she goes on");
        }

        private void LateUpdate()
        {
            ShowMarker();
            if (!posed || Standing || !CrawlTest.Active || CrawlTest.Instance?.Pose != "Crawl") return;
            var g = fed;
            var head = g != null && g.animator != null && g.animator.isHuman ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head != null) head.rotation = Quaternion.AngleAxis(crawlHeadDown.Value, g.transform.right) * head.rotation;
        }

        private void ShowMarker()
        {
            bool on = showMouth.Value && open != null && lastU > 0f;
            if (!on) { if (marker != null) marker.SetActive(false); return; }
            if (marker == null)
            {
                marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(marker.GetComponent<Collider>());
                var mat = new Material(Shader.Find("Hidden/Internal-Colored")) { color = new Color(1f, 0.2f, 0.6f, 0.35f), renderQueue = 4000 };
                mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always); mat.SetInt("_ZWrite", 0);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                marker.GetComponent<Renderer>().sharedMaterial = mat;
                DontDestroyOnLoad(marker);
            }
            marker.SetActive(true);
            marker.transform.position = lastMouth;
            marker.transform.localScale = Vector3.one * 2f * Mathf.Max(0.15f, mouthRadius.Value * lastU);
        }

        private static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a; float l = ab.sqrMagnitude;
            float t = l < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / l);
            return Vector3.Distance(p, a + ab * t);
        }

        private static string PoseFor(float height)
        {
            string best = null; float bestFrom = float.MinValue;
            foreach (var e in pose.Value.Split(','))
            {
                var kv = e.Split(':');
                if (kv.Length == 2 && float.TryParse(kv[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float from)
                    && height >= from && from > bestFrom) { bestFrom = from; best = kv[1].Trim(); }
            }
            return best;
        }

        /// <summary>The food this item would give through the crucible: 100 per goldRequired of item value.</summary>
        private static float CrucibleFood(GrabbableItem item)
        {
            var c = Object.FindObjectOfType<Crucible>();
            int need = c != null && c.goldRequired > 0 ? c.goldRequired : 380;
            return 100f * item.GetModifiedValue() / need;
        }

        private static void Eat(Giantess g, GrabbableItem item, float portions, bool sulk)
        {
            float bonus = Bonus * portions * Potions.FoodTimes, food = nutrition.Value * CrucibleFood(item) * bonus; int worth = item.GetModifiedValue();
            item.DestroyInteractable();
            var gr = g.growth;
            if (gr != null)
            {
                // straight to her: the game's own way gives a quarter to the bigger twin (its catch-up rule, 75% / 25%)
                // a full food bar (kept through a revive) must not leave a small one small for good
                if (!gr.disableGrowth || (!gr.reachedScaleCap && g.scale * 30f < 89.9f)) gr.UpdateScaleGrowthHelper(growth.Value * bonus * gr.growthSpeed, bypassMax: true);   // before the food: a full food bar disables growth
                bool full = gr.AddNutrition(food);
                if (full || !sulk) Talk.Say(g, full ? Talk.FeedFull : gr.currentNutrition >= 0.8f * gr.targetNutrition ? Talk.FeedNearlyFull : Talk.FeedEat, null, force: full);
            }
            g.PlayFresnelSmall();
            Plugin.Log.LogInfo($"feeding: she ate {item.name} worth {worth} (+{food:0.0} food, x{bonus:0.#}) (growth {gr?.growthCharge:0.0}/{gr?.growthMaxCharge:0.0}, food {gr?.currentNutrition:0.0}/{gr?.targetNutrition:0.0})");
        }

        private void SetOpen(Giantess g)
        {
            if (g == open) return;
            if (open != null && open.expressionManager != null) open.expressionManager.mouthOverride.ClearBehaviour();
            open = g;
            if (g != null && g.expressionManager != null) g.expressionManager.mouthOverride.SetBehaviour(ExpressionEnum.MouthA);
        }
    }

    [HarmonyPatch(typeof(GrabbableItem), nameof(GrabbableItem.Throw))]
    internal static class FeedingThrow
    {
        [HarmonyPostfix] private static void Postfix(GrabbableItem __instance) => Feeding.Thrown(__instance);
    }
}
