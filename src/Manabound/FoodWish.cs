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
            wantedBonus = cfg.Bind("Feeding", "WantedBonus", 2f, "The food she wants counts this many portions (1 = as any other). Other food she takes only blessed (what she spits out is), sulking, as one portion.");
            shoveAt = cfg.Bind("Feeding", "ShoveAtWrong", 3, "Too big to be carried: at this many wrong foods in a row she shoves you away in anger, then says sorry (0 = never).");
            shoveForce = cfg.Bind("Feeding", "ShoveForce", 0.7f, "How hard that shove is (1 = the game's own knock back).");
            shoveDamage = cfg.Bind("Feeding", "ShoveDamage", 0.5f, "Shield charge that shove takes (recharges; never lethal).");
            sorryLines = cfg.Bind("Feeding", "SorryLines", "Ah...! I'm sorry, I didn't mean to push you!|Oh no, are you okay? I'm so sorry... I'm just really hungry.|S-sorry! I got carried away...", "Said right after the shove (| between lines, one at random).");
            forgiveLines = cfg.Bind("Feeding", "ForgiveLines", "Hmph... is that for me? Fine, I forgive you. This time.|You think food fixes everything...? ...Okay, it does.|I was so mad at you! But that smells so good...", "Said when you calm her with food while she is out to punish you (| between lines, one at random).");
            sulkMax = cfg.Bind("Feeding", "SulkMax", 2, "She takes at most this many blessed foods she did not ask for; then only the wanted one will do (which starts the count again).");
            sulkLine = cfg.Bind("Feeding", "SulkLines", "Hmph... fine, I'll eat it.|This again...? Okay, okay...|It's not what I asked for, you know...", "Said when she gives in and eats blessed food she did not ask for (| between lines, one at random).");
            cryLine = cfg.Bind("Feeding", "WrongCry", "Why won't you give me what I want...? *sniff*", "Said crying from the fourth wrong food in a row (a game line id or English text).");
        }

        internal static ItemProperties Wanted;
        private static float shuffleUntil, nextShuffle;
        private static SpriteRenderer icon;

        private static ConfigEntry<float> wantedBonus;
        private static ConfigEntry<string> sulkLine;
        private static ConfigEntry<int> sulkMax, shoveAt;
        private static ConfigEntry<float> shoveForce, shoveDamage;
        private static ConfigEntry<string> sorryLines;
        private static int sulked; private static Giantess sulker;   // portions she took sulking since she last got what she wanted
        private static int Sulked => sulker != null && sulker == Weak.Turn ? sulked : 0;

        /// <summary>Not what she wants, but blessed (all she spits out is): she eats it, sulking.</summary>
        internal static bool GivesIn(GrabbableItem item) => enabled.Value && Wanted != null && !Potions.AnyFood && item.properties != Wanted && item.blessed && Sulked < sulkMax.Value;
        internal static bool Accepts(GrabbableItem item) => !enabled.Value || Wanted == null || Potions.AnyFood || item.properties == Wanted || GivesIn(item);
        /// <summary>How many portions this food counts for.</summary>
        internal static float Portions(GrabbableItem item) => enabled.Value && Wanted != null && item.properties == Wanted ? Mathf.Max(1f, wantedBonus.Value) : 1f;

        /// <summary>She ate blessed food she did not ask for: a sulky face, the wish (and her turn) stays, its 2 minutes start again.</summary>
        internal static void Sulk(Giantess g)
        {
            sulked = Sulked + 1; sulker = g;
            wishSince = Time.time;
            var ex = g.expressionManager;
            FaceOf(g);
            if (ex != null) { ex.eyeOverride.SetEvent(ExpressionEnum.Serious); ex.mouthOverride.SetEvent(ExpressionEnum.MouthU); clearFace = Time.time + 4f; }
            var all = sulkLine.Value.Split('|');
            string line = all[Random.Range(0, all.Length)].Trim();
            if (line.Length > 0) Talk.Line(g, line, DialogueExpression.Sad);
            Plugin.Log.LogInfo($"food wish: she gives in and eats it, sulking {sulked}/{sulkMax.Value} (still wants {Wanted?.displayName})");
        }

        private static ConfigEntry<string> forgiveLines;
        /// <summary>She is after you (or about to be).</summary>
        internal static bool Cross(Giantess g) => g != null && g.aiLogic != null && g.growth != null
            && (g.growth.WantsToBeAngry || g.aiLogic.IsCurrentBehaviour(typeof(GiantessBehaviourAngerStomp), typeof(GiantessBehaviourAngerJump)));
        /// <summary>The food in your hand stopped her: she lets it go for good.</summary>
        internal static void Forgive(Giantess g)
        {
            g.growth.RemoveAnger(g.growth.maxAnger);
            var all = forgiveLines.Value.Split('|');
            if (DialogueManager.Instance != null) DialogueManager.Instance.InterruptCurrentDialogue();
            Talk.Line(g, all[Random.Range(0, all.Length)], DialogueExpression.Smile);
            Plugin.Log.LogInfo("feeding: she was angry, the food calms her");
        }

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
            var g = Weak.Turn;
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

        internal static void Ate() { wrong = 0; sulked = 0; clearFace = Time.time; }   // the right one: all forgiven

        internal static void Spit(Giantess g, GrabbableItem item, Vector3 mouth, float u)
        {
            wrong++;
            var ex = g.expressionManager;
            FaceOf(g);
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
            if (shoveAt.Value > 0 && wrong == shoveAt.Value && inst != null && g.scale * 30f > PlayerLift.MaxMetres) inst.StartCoroutine(inst.Shove(g));
            else if (wrong >= 4) Talk.Line(g, cryLine.Value, DialogueExpression.Cry);
            // she takes it in (it vanishes), then spits it back out of her mouth a moment later, blessed
            item.gameObject.SetActive(false);
            pings = 3; nextPing = Time.time + 2f;   // after spitting: show the way three times
            if (inst != null) inst.StartCoroutine(inst.SpitLater(g, item, u));
            Plugin.Log.LogInfo($"food wish: she wanted {Wanted?.displayName}, spat out {item.name} (wrong {wrong} in a row)");
        }
        private static float clearFace;
        private static Giantess faced;   // whose face it is: the turn may have passed to her twin before it is cleared
        private static void FaceOf(Giantess g) { if (faced != g) ClearFace(); faced = g; }
        private static void ClearFace()
        {
            clearFace = 0f;
            if (faced != null && faced.expressionManager != null) { faced.expressionManager.eyeOverride.ClearEvent(); faced.expressionManager.mouthOverride.ClearEvent(); }
            faced = null;
        }

        /// <summary>Angry: with the food she spits out she shoves you back (some shield, no stun, nothing dropped); then she is sorry.</summary>
        private System.Collections.IEnumerator Shove(Giantess g)
        {
            var ex = g.expressionManager;
            if (ex != null) { ex.eyeOverride.SetEvent(ExpressionEnum.Angry); ex.mouthOverride.SetEvent(ExpressionEnum.MouthE); }
            yield return new WaitForSeconds(0.9f);
            var p = PlayerDriver.LocalPlayer;
            if (g == null || p == null || p.killed || p.footGrabbed || Carry.Active || PlayerLift.Active) yield break;   // riding, climbing or carrying: no shove
            Vector3 away = Vector3.ProjectOnPlane(PlayerDriver.GetPlayerPosition() - g.GetPosition(), Vector3.up);
            away = away.sqrMagnitude > 0.01f ? away.normalized : g.transform.forward;
            p.DamagePlayer(shoveDamage.Value, DamageTags.NonLethal | DamageTags.IgnoreDifficulty);
            p.Knockup(away, shoveForce.Value);
            Plugin.Log.LogInfo("food wish: angry, she shoves you away");
            yield return new WaitForSeconds(1.8f);
            if (g == null) yield break;
            FaceOf(g); clearFace = wrong >= 3 ? float.MaxValue : Time.time + 4f;   // fed meanwhile: the sorry face must still go away
            if (g.expressionManager != null) { g.expressionManager.eyeOverride.SetEvent(ExpressionEnum.Sad); g.expressionManager.mouthOverride.SetEvent(ExpressionEnum.MouthU); }
            var all = sorryLines.Value.Split('|');
            Talk.Line(g, all[Random.Range(0, all.Length)], DialogueExpression.Sad);
        }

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
            var g = Weak.Turn;
            bool show = enabled.Value && !Plugin.InLobby && g != null && Feeding.Allowed(g) && g.headTransform != null && !PlayerLift.Active;
            if (stompAt > 0f && Time.time >= stompAt && g != null && g.animator != null && !CrawlTest.Active)
            {
                stompAt = 0f;
                if (g.animator.HasState(0, Animator.StringToHash("TeaseStomp"))) { g.animator.CrossFadeInFixedTime("TeaseStomp", 0.15f); stompEnd = Time.time + 2.2f; Plugin.Log.LogInfo("food wish: she stomps"); }
            }
            if (stompEnd > 0f && Time.time > stompEnd) { stompEnd = 0f; if (g != null && g.animator != null && !CrawlTest.Active) g.animator.CrossFadeInFixedTime("Idle", 0.4f); }
            if (clearFace > 0f && Time.time > clearFace) ClearFace();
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
            if (Indoors.Ceiling > 0f && !float.IsNaN(IndoorFloor.FloorOf(g)))
            {
                float top = IndoorFloor.FloorOf(g) + Indoors.Ceiling - h * 0.15f;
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

        internal static void ResetState() { sulked = 0; sulker = null; nextPick = 0f; wishSince = Time.time; pings = 0; Wanted = null; clearFace = 0f; faced = null; wrong = 0; stompEnd = stompAt = 0f; }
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

    /// <summary>With the twins far apart in size the game gives 75% of whatever one gets (time, crushed buildings) to the smaller one:
    /// the big one's passive growth filled the tiny one's bar. While one is below 90 m each keeps her own.</summary>
    [HarmonyPatch(typeof(GiantessGrowth), nameof(GiantessGrowth.UpdateScaleGrowth))]
    internal static class OwnGrowthOnly
    {
        [HarmonyPrefix]
        private static bool Prefix(GiantessGrowth __instance, float delta, bool bypassMax)
        {
            var g = __instance.giantess; var o = __instance.otherGiantess;
            if (g == null || o == null || Plugin.InLobby || !Plugin.SmallStart.Value) return true;
            if (Mathf.Min(g.scale, o.scale) * 30f >= 89.9f) return true;
            if (!__instance.disableGrowth) __instance.UpdateScaleGrowthHelper(delta * __instance.growthSpeed, bypassMax);
            return false;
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
