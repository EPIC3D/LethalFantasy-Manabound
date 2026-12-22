using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Below 90 m her magic (the growth bar) slowly leaks away instead of growing by itself. Empty, she is in pain
    /// now and then (a face, sometimes a line) and sparks of magic drift up from her heart.</summary>
    internal class MagicLeak : MonoBehaviour
    {
        private static ConfigEntry<float> leak, painMin, painMax, sayChance, farSmall, awaySmall, farBig, awayBig;
        private static ConfigEntry<string> painLines;
        internal static void Bind(ConfigFile cfg)
        {
            leak = cfg.Bind("Leak", "PerSecond", 0.05f, "Growth bar lost per second below 90 m (0 = off).");
            painMin = cfg.Bind("Leak", "PainMin", 25f, "Empty: shortest seconds between pains.");
            painMax = cfg.Bind("Leak", "PainMax", 50f, "Empty: longest seconds between pains.");
            sayChance = cfg.Bind("Leak", "SayChance", 0.35f, "Chance that she says something with a pain.");
            farSmall = cfg.Bind("Leak", "FarSmall", 0.06f, "Carriable (weak): extra leak per metre you are away from her.");
            awaySmall = cfg.Bind("Leak", "AwaySmall", 0.04f, "Carriable: extra leak per second you have been away (max x8 in all).");
            farBig = cfg.Bind("Leak", "FarBig", 0.25f, "Walking on her own: extra leak per her height you are away.");
            awayBig = cfg.Bind("Leak", "AwayBig", 0.008f, "Walking on her own: extra leak per second you have been away (max x3 in all).");
            painLines = cfg.Bind("Leak", "PainLines", "Ngh... it hurts...|My magic... it keeps slipping away...|Haah... I'm sorry, give me a moment...", "What she may say with a pain (| between lines, one at random).");
        }

        internal static bool Empty(Giantess g) => g != null && g.growth != null && g.scale * 30f < 90f && g.growth.growthCharge <= 0.01f;

        private float nextPain, nextSpark;
        private static Texture2D dot;
        private static Sprite sprite;
        private static Material mat;
        private readonly System.Collections.Generic.List<(Transform t, Vector3 v, float born)> sparks = new System.Collections.Generic.List<(Transform, Vector3, float)>();

        private void Update()
        {
            if (Plugin.InLobby || !Plugin.SmallStart.Value || GiantessManager.Instance == null) { Clear(); return; }
            var g = Weak.Turn;
            if (g == null || g.growth == null) { Clear(); return; }
            bool growing = g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourGrow;
            if (g.scale * 30f < 90f && !growing && !Potions.NoLeak && !(g.growth.growthMaxCharge > 0f && g.growth.growthCharge >= g.growth.growthMaxCharge))   // a full bar waits for its spurt
                g.growth.growthCharge = Mathf.Max(0f, g.growth.growthCharge - leak.Value * Factor(g) * Time.deltaTime);
            else if (g.scale * 30f < 90f && !growing && !g.growth.disableGrowth)
                g.growth.UpdateScaleGrowthHelper(Potions.Growth(g) * Time.deltaTime);   // shield potion: a little growth by itself
            Sparks(g);
            if (!Empty(g) || Weak.InLap) { nextPain = Time.time + painMin.Value; return; }
            if (Time.time < nextPain) return;
            nextPain = Time.time + Random.Range(painMin.Value, painMax.Value);
            var ex = g.expressionManager;
            if (ex != null)
            {
                // the strongest the face rig has: hurt eyes, clenched or gasping mouth, now and then a shocked jolt first
                bool jolt = Random.value < 0.35f;
                ex.eyeOverride.SetEvent(jolt ? ExpressionEnum.Shock : ExpressionEnum.Hurt);
                ex.mouthOverride.SetEvent(Random.value < 0.5f ? ExpressionEnum.MouthE : ExpressionEnum.MouthA);
                if (jolt) StartCoroutine(ThenHurt(ex));
                StartCoroutine(ClearFace(ex, 2.5f));
            }
            if (Random.value < sayChance.Value && (DialogueManager.Instance == null || !DialogueManager.Instance.IsInProgress))
            {
                var all = painLines.Value.Split('|');
                Talk.Line(g, all[Random.Range(0, all.Length)], DialogueExpression.Cry);
            }
            Plugin.Log.LogInfo("leak: empty, a pain");
        }

        private float away;
        /// <summary>The further and the longer you are away from her, the faster it leaks (much more while she can only be carried).</summary>
        private float Factor(Giantess g)
        {
            if (PlayerDriver.LocalPlayer == null || PlayerLift.Active || Carry.Active) { away = 0f; return 1f; }
            float h = Mathf.Max(1f, g.scale * 30f);
            Vector3 d = PlayerDriver.GetPlayerPosition() - g.GetPosition(); d.y = 0f;
            float dist = Mathf.Max(0f, d.magnitude - Mathf.Max(4f, h * 1.5f));   // close by: no extra
            away = dist > 0f ? away + Time.deltaTime : Mathf.Max(0f, away - Time.deltaTime * 3f);
            return Weak.IsWeak(g) ? Mathf.Min(8f, 1f + dist * farSmall.Value + away * awaySmall.Value)
                           : Mathf.Min(3f, 1f + dist / h * farBig.Value + away * awayBig.Value);
        }

        private static System.Collections.IEnumerator ClearFace(GiantessExpressionManager ex, float secs)
        {
            yield return new WaitForSeconds(secs);
            if (ex != null) { ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent(); }
        }

        private static System.Collections.IEnumerator ThenHurt(GiantessExpressionManager ex)
        {
            yield return new WaitForSeconds(0.5f);
            if (ex != null) { ex.eyeOverride.SetEvent(ExpressionEnum.Hurt); ex.mouthOverride.SetEvent(ExpressionEnum.MouthA); }
        }

        /// <summary>Little glowing motes rise from her heart while her magic is empty.</summary>
        private void Sparks(Giantess g)
        {
            var cam = Camera.main;
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var (t, v, born) = sparks[i];
                float age = (Time.time - born) / 1.6f;
                if (t == null || age >= 1f) { if (t != null) Destroy(t.gameObject); sparks.RemoveAt(i); continue; }
                t.position += v * Time.deltaTime;
                if (cam != null) t.rotation = cam.transform.rotation;
                var sr = t.GetComponent<SpriteRenderer>();
                var c0 = sr.color; c0.a = Mathf.Sin(age * Mathf.PI) * 0.85f; sr.color = c0;
            }
            // always while it leaks (below 90 m): faint blue; empty: dense red
            bool empty = Empty(g);
            if (g.scale * 30f >= 90f || Time.time < nextSpark || g.animator == null) return;
            nextSpark = Time.time + (empty ? 0.07f : 0.45f);
            var chest = g.animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? g.animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null) return;
            float h = g.scale * 30f;   // her height (m)
            if (dot == null)
            {
                dot = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
                    { float d = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f; dot.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d))); }
                dot.Apply();
            }
            var go = new GameObject("Manabound.Spark");
            var s = go.AddComponent<SpriteRenderer>();
            if (sprite == null) { sprite = Sprite.Create(dot, new Rect(0, 0, 32, 32), new Vector2(0.5f, 0.5f), 32f); mat = new Material(Shader.Find("Sprites/Default")); }
            s.sprite = sprite; s.sharedMaterial = mat;
            float size = h * (empty ? 0.016f : 0.009f) * Random.Range(0.6f, 1.2f);
            s.color = empty ? new Color(1f, 0.25f, 0.2f, 0f) : new Color(0.55f, 0.85f, 1f, 0f);
            go.transform.localScale = Vector3.one * size;
            // on her left chest, a little in front of her
            Vector3 at = chest.position + g.transform.forward * h * 0.05f - g.transform.right * h * 0.025f + Random.insideUnitSphere * h * 0.015f;
            go.transform.position = at;
            Vector3 vel = (Vector3.up * 0.6f + g.transform.forward * 0.3f + Random.insideUnitSphere * 0.25f) * h * 0.05f;
            sparks.Add((go.transform, vel, Time.time));
        }

        private void Clear()
        {
            foreach (var (t, _, _) in sparks) if (t != null) Destroy(t.gameObject);
            sparks.Clear();
        }
    }
}
