using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>Like the leyline: she picks one food she wants (its icon over her head) and eats only that; anything else
    /// she makes a face at and spits back out. After each meal she picks again (a short shuffle of icons first).</summary>
    internal class FoodWish : MonoBehaviour
    {
        private static ConfigEntry<bool> enabled;
        private static ConfigEntry<string> cryLine;
        internal static void Bind(ConfigFile cfg)
        {
            enabled = cfg.Bind("Feeding", "WishOnly", true, "She wants one food at a time (icon over her head) and spits anything else back.");
            cryLine = cfg.Bind("Feeding", "WrongCry", "Why won't you give me what I want...? *sniff*", "Said crying from the fourth wrong food in a row (a game line id or English text).");
        }

        internal static ItemProperties Wanted;
        private static float shuffleUntil, nextShuffle;
        private static SpriteRenderer icon;

        internal static bool Accepts(GrabbableItem item) => !enabled.Value || Wanted == null || item.properties == Wanted;

        private static FoodWish inst;
        private static int pings; private static float nextPing;
        private void Awake() => inst = this;

        private static IEnumerable<GrabbableItem> Foods() =>
            ItemsManager.Instance != null && ItemsManager.Instance.allFoodItems != null
                ? ItemsManager.Instance.allFoodItems.Where(i => i != null && i.itemActive && i.properties != null && i.properties.isFoodItem && i.properties.isBagItem)   // big foods (not for the bag) are too heavy to throw up to her mouth
                : Enumerable.Empty<GrabbableItem>();

        /// <summary>Choose again (after eating): like the leyline, a food that lies near her (or one you carry), then
        /// a trail shows the way to the matching foods nearby.</summary>
        internal static void Pick()
        {
            var g = GiantessManager.GetFirstGiantess;
            Vector3 at = g != null ? g.GetPosition() : PlayerDriver.GetPlayerPosition();
            nextPick = Time.time + 10f; wishSince = Time.time;
            // only foods that really lie around (or one you carry): near her first, then anywhere within reach of a walk
            var near = Foods().Where(i => i.owner != null || Vector3.Distance(i.transformCache.position, at) < 45f).Select(i => i.properties).Distinct().ToList();
            if (near.Count == 0) near = Foods().Where(i => Vector3.Distance(i.transformCache.position, at) < 150f).Select(i => i.properties).Distinct().ToList();
            Wanted = near.Count > 0 ? near[Random.Range(0, near.Count)] : null;   // nothing around: no wish (tried again later)
            shuffleUntil = Time.time + 1.5f;
            Plugin.Log.LogInfo("food wish: " + (Wanted != null ? Wanted.displayName : "-") + $" ({near.Count} kinds near her)");
            pings = 1;   // shown when you are near her
        }

        /// <summary>The leyline's trail: from her head to each matching food lying nearby (shown through walls).</summary>
        private System.Collections.IEnumerator Ping(Giantess g)
        {
            var want = Wanted;
            if (want == null || g == null || ItemsManager.Instance == null || ItemsManager.Instance.laylineScanLinePrefab == null) yield break;
            Vector3 from = g.headTransform != null ? g.headTransform.position : g.GetPosition();
            int n = 0;
            foreach (var item in Foods().Where(i => i.owner == null && i.properties == want).OrderBy(i => Vector3.Distance(i.transformCache.position, from)).Take(3).ToList())
            {
                if (Vector3.Distance(item.transformCache.position, from) > 60f) break;
                StartCoroutine(Line(item, from)); n++;
                yield return new WaitForSeconds(Random.Range(0.2f, 0.3f));
            }
            if (n > 0) Plugin.Log.LogInfo($"food wish: trail to {n} {want.displayName}");
        }

        private System.Collections.IEnumerator Line(GrabbableItem item, Vector3 from)
        {
            item.ApplyXRay();
            var target = item.transformCache;
            var trail = Instantiate(ItemsManager.Instance.laylineScanLinePrefab, from, Quaternion.identity).transform;
            float speed = Random.Range(0.5f, 1f), max = Random.Range(4f, 8f), acc = Random.Range(1f, 2f);
            while (target != null && (trail.position - target.position).sqrMagnitude > 1f)
            {
                speed = Mathf.Min(speed + acc * Time.deltaTime * 4f, max);
                trail.position = Vector3.MoveTowards(trail.position, target.position, Time.deltaTime * speed);
                yield return null;
            }
            // ParticleSystem.Stop() by reflection (its module is not referenced here)
            var pst = System.Type.GetType("UnityEngine.ParticleSystem, UnityEngine.ParticleSystemModule");
            var ps = pst != null ? trail.GetComponentInChildren(pst) : null;
            if (ps != null) pst.GetMethod("Stop", System.Type.EmptyTypes)?.Invoke(ps, null);
            Destroy(trail.gameObject, 10f);
        }

        private static int wrong;      // wrong foods in a row: 3 = sulking, 4+ = a little stomp (standing only)
        private static float stompEnd, stompAt;

        internal static void Ate() { wrong = 0; clearFace = Time.time; }   // the right one: all forgiven

        internal static void Spit(Giantess g, GrabbableItem item, Vector3 mouth, float u)
        {
            wrong++;
            var ex = g.expressionManager;
            // more and more cross: puzzled, displeased, sulking (stays until she gets what she wants), then angry
            if (ex != null)
            {
                // sadder each time; from the fourth she cries (no more stomping)
                var (eye, mouthE) = wrong == 1 ? (ExpressionEnum.Serious, ExpressionEnum.MouthU)
                    : wrong == 2 ? (ExpressionEnum.Sad, ExpressionEnum.MouthE)
                    : (ExpressionEnum.Hurt, ExpressionEnum.MouthU);
                ex.eyeOverride.SetEvent(eye); ex.mouthOverride.SetEvent(mouthE);
                clearFace = wrong >= 3 ? float.MaxValue : Time.time + 1.8f;
            }
            if (wrong >= 4) Talk.Line(g, cryLine.Value, DialogueExpression.Cry);
            // she takes it in (it vanishes), then spits it back out of her mouth a moment later, blessed
            item.gameObject.SetActive(false);
            pings = 3; nextPing = Time.time + 2f;   // after spitting: show the way three times
            if (inst != null) inst.StartCoroutine(inst.SpitLater(g, item, u));
            Plugin.Log.LogInfo($"food wish: she wanted {Wanted?.displayName}, spat out {item.name} (wrong {wrong} in a row)");
        }
        private static float clearFace;

        private System.Collections.IEnumerator SpitLater(Giantess g, GrabbableItem item, float u)
        {
            yield return new WaitForSeconds(0.9f);
            if (item == null || g == null) yield break;
            Vector3 mouth = g.headTransform != null ? g.headTransform.position : g.GetPosition();
            if (Feeding.MouthPos(g, out var m)) mouth = m;
            Vector3 fwd = Vector3.ProjectOnPlane(PlayerDriver.GetPlayerPosition() - mouth, Vector3.up);
            fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : g.transform.forward;
            item.transform.position = mouth + fwd * Mathf.Max(0.15f, u * 0.3f);
            item.gameObject.SetActive(true);
            item.Bless(true);
            var rb = item.GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = false; rb.velocity = fwd * Mathf.Clamp(u * 2f, 2f, 8f) + Vector3.up * Mathf.Clamp(u, 1.5f, 5f); rb.angularVelocity = Random.insideUnitSphere * 6f; }
            Plugin.Log.LogInfo($"food wish: spat {item.name} back out, blessed (value {item.value})");
        }

        private void LateUpdate()
        {
            var g = GiantessManager.GetFirstGiantess;
            bool show = enabled.Value && !Plugin.InLobby && g != null && Feeding.Allowed(g) && g.headTransform != null && !PlayerLift.Active;
            if (stompAt > 0f && Time.time >= stompAt && g != null && g.animator != null && !CrawlTest.Active)
            {
                stompAt = 0f;
                if (g.animator.HasState(0, Animator.StringToHash("TeaseStomp"))) { g.animator.CrossFadeInFixedTime("TeaseStomp", 0.15f); stompEnd = Time.time + 2.2f; Plugin.Log.LogInfo("food wish: she stomps"); }
            }
            if (stompEnd > 0f && Time.time > stompEnd) { stompEnd = 0f; if (g != null && g.animator != null && !CrawlTest.Active) g.animator.CrossFadeInFixedTime("Idle", 0.4f); }
            if (clearFace > 0f && Time.time > clearFace && g != null && g.expressionManager != null) { clearFace = 0f; g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); }
            if (!show)
            {
                if (icon != null) icon.enabled = false; alpha = 0f; wishSince += Time.deltaTime;   // the 2 min only count while feeding is on
                return;
            }
            if (Wanted == null) { if (Time.time >= nextPick) Pick(); if (Wanted == null) { if (icon != null) icon.enabled = false; return; } }
            // the wanted food is gone (blown up, eaten elsewhere...): a new wish, no penalty
            if (Time.time >= nextGoneCheck)
            {
                nextGoneCheck = Time.time + 3f;
                Vector3 at = g.GetPosition();
                if (!Foods().Any(i => i.properties == Wanted && (i.owner != null || Vector3.Distance(i.transformCache.position, at) < 150f)))
                { Plugin.Log.LogInfo($"food wish: no {Wanted.displayName} left around, wishing again"); Pick(); if (Wanted == null) { if (icon != null) icon.enabled = false; return; } }
            }
            // not brought in time: her growth charge drops by what that food would have given, and she wants something else
            if (Time.time - wishSince > wishTimeout && g.growth != null)
            {
                float lose = Feeding.GrowthPerFood;
                g.growth.growthCharge = Mathf.Max(0f, g.growth.growthCharge - lose);
                Plugin.Log.LogInfo($"food wish: {Wanted.displayName} not brought in {wishTimeout:0} s, growth -{lose:0.0}");
                Pick();
            }
            // the trail only when you are near enough to see it (you may start far away)
            if (pings > 0 && Time.time >= nextPing && Time.time >= shuffleUntil && Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.GetPosition()) < Mathf.Max(20f, g.scale * 24f * 2f))
            { pings--; nextPing = Time.time + 4f; StartCoroutine(Ping(g)); }
            if (icon == null)
            {
                var go = new GameObject("Manabound.FoodWish");
                DontDestroyOnLoad(go);
                icon = go.AddComponent<SpriteRenderer>();
            }
            icon.enabled = true;
            // a short shuffle of food icons, then the wanted one (as the leyline does)
            if (Time.time < shuffleUntil) { if (Time.time > nextShuffle && ItemsManager.Instance != null) { nextShuffle = Time.time + 0.12f; var r = ItemsManager.Instance.GetRandomFoodItem(); if (r != null) icon.sprite = r.iconSprite; } }
            else if (Wanted != null) icon.sprite = Wanted.iconSprite;
            float h = Mathf.Max(0.3f, g.scale * 24f * 0.55f);   // about her head-to-hips size at standing (24 m per game scale)
            var cam = Camera.main;
            Transform headB = g.animator != null && g.animator.isHuman ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headB == null) headB = g.headTransform;   // the head bone: right after the wake-up talk the game's head point was still inside her body
            Vector3 pos = headB.position + Vector3.up * (h * 0.45f + 0.2f);
            // under a ceiling there is no room over her head: just below the ceiling, moved a bit towards you
            if (Indoors.Ceiling > 0f && !float.IsNaN(IndoorFloor.Current))
            {
                float top = IndoorFloor.Current + Indoors.Ceiling - h * 0.15f;
                if (pos.y > top)
                {
                    Vector3 toCam = cam != null ? Vector3.ProjectOnPlane(cam.transform.position - headB.position, Vector3.up).normalized : Vector3.zero;
                    pos = new Vector3(pos.x, Mathf.Max(top, headB.position.y), pos.z) + toCam * h * 0.35f;
                }
            }
            icon.transform.position = pos;
            if (cam != null) icon.transform.rotation = Quaternion.LookRotation(icon.transform.position - cam.transform.position);
            float size = h * 0.25f;
            if (icon.sprite != null) size /= Mathf.Max(icon.sprite.bounds.size.x, 0.01f);
            icon.transform.localScale = Vector3.one * size;
            // see-through, only near her (further when you hold food), never during the wake-up scene; fades in / out
            var p = PlayerDriver.LocalPlayer;
            var held = p != null && p.inventoryDriver != null ? p.inventoryDriver.heldItem : null;
            bool food = held != null && held.properties != null && held.properties.isFoodItem;
            float near = Mathf.Max(6f, h * 3f) * (food ? 2.5f : 1f);
            float dist = Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.GetPosition());
            float want = Weak.InLap ? 0f : Feeding.Inviting ? maxAlpha : maxAlpha * (1f - Mathf.InverseLerp(near, near * 1.5f, dist));
            alpha = Mathf.MoveTowards(alpha, want, Time.deltaTime * 1.5f);
            icon.color = new Color(1f, 1f, 1f, alpha);
            icon.enabled = alpha > 0.01f;
        }

        private static float alpha;
        private const float maxAlpha = 0.75f;

        private static float nextPick, wishSince, nextGoneCheck;
        private const float wishTimeout = 120f;

        internal static void ResetState() { nextPick = 0f; wishSince = Time.time; pings = 0; Wanted = null; clearFace = 0f; wrong = 0; stompEnd = stompAt = 0f; }
    }

    /// <summary>Size text with one decimal while she is small (the game rounds to whole metres).</summary>
    [HarmonyPatch(typeof(Giantess), nameof(Giantess.GetSizeUIParameters))]
    internal static class SizeDecimals
    {
        [HarmonyPostfix]
        private static void Postfix(float sizeValue, ref (string text, float scale, float ratio) __result)
        {
            if (sizeValue >= 24f || sizeValue <= 0f) return;
            __result.text = string.Format(Localization.GetString("GAMEPLAY_SIZE_CURRENT"), sizeValue.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>No passive (time) growth while she is small enough to break nothing: she grows only from food.</summary>
    [HarmonyPatch(typeof(GiantessGrowth), nameof(GiantessGrowth.UpdateScaleTime))]
    internal static class NoPassiveGrowth
    {
        [HarmonyPrefix]
        private static bool Prefix(GiantessGrowth __instance)
        {
            var g = __instance.giantess;
            if (g == null || Plugin.InLobby || !Plugin.SmallStart.Value) return true;
            return g.scale * 30f >= 90f;   // below 90 m no passive growth: her magic leaks instead (MagicLeak)
        }
    }
}

namespace Manabound
{
    /// <summary>The growth bar blends towards "full" by the growth behaviour's progress whenever wantsToGrowTrigger is set;
    /// while she cannot start it (in a pose, or growing in a pose indoors) that flickers. Not growing: just the charge.</summary>
    [HarmonyLib.HarmonyPatch(typeof(GiantessGrowth), nameof(GiantessGrowth.GetScaleGrowthRatio))]
    internal static class SteadyGrowthBar
    {
        [HarmonyLib.HarmonyPostfix]
        private static void Postfix(GiantessGrowth __instance, ref float __result)
        {
            var g = __instance.giantess;
            if (g == null || Plugin.InLobby || g.aiLogic == null || g.aiLogic.currentBehaviour is GiantessBehaviourGrow || __instance.growthMaxCharge <= 0f) return;
            __result = UnityEngine.Mathf.Clamp01(__instance.growthCharge / __instance.growthMaxCharge);
        }
    }
}
