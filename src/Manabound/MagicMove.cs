using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Manabound
{
    /// <summary>Putting her feet down somewhere else, or growing in a moment, counts as steps in the game: right next to you they knock you
    /// over and cost shield. No shockwave from her for that moment.</summary>
    [HarmonyLib.HarmonyPatch(typeof(CheckPlayerInMeshCollider), nameof(CheckPlayerInMeshCollider.ProcessGiantessStomp))]
    internal static class QuietFeet
    {
        private static readonly Dictionary<Giantess, float> until = new Dictionary<Giantess, float>();
        internal static void For(Giantess g, float secs) { if (g != null) until[g] = Time.time + secs; }

        [HarmonyLib.HarmonyPrefix]
        private static bool Prefix(CheckPlayerInMeshCollider __instance, ref bool __result)
        {
            if (until.Count == 0) return true;
            var g = __instance.GetGiantess;
            if (g == null || !until.TryGetValue(g, out float t)) return true;
            if (Time.time >= t) { until.Remove(g); return true; }
            __instance.temporaryKillPlayer = __instance.temporaryKillShrunkPlayer = false;
            if (__instance.decalRenderer != null) __instance.decalRenderer.enabled = false;
            __result = false;
            return false;
        }
    }

    /// <summary>She moves herself by magic: a shield bubble closes round her, she is gone in a puff, and it bursts where she appears
    /// (the game's own shield, teleport cloud and sounds).</summary>
    internal static class MagicMove
    {
        private const float Close = 0.5f, Hold = 0.45f, Pop = 0.35f;
        internal const float Alpha = 0.3f;
        private static readonly HashSet<Giantess> busy = new HashSet<Giantess>();
        internal static bool Busy(Giantess g) => busy.Contains(g);
        internal static void ShieldSound() { var p = PlayerDriver.LocalPlayer; if (p != null && p.shieldAnimator != null && p.shieldAnimator.setOnAudio != null) p.shieldAnimator.setOnAudio.PlayAudioOneshot(); }

        internal static void NextToPlayer(Giantess g)
        {
            if (Carry.Instance != null && busy.Add(g)) Carry.Instance.StartCoroutine(Run(g));
        }

        private static IEnumerator Run(Giantess g)
        {
            var p = PlayerDriver.LocalPlayer;
            var bubble = Bubble(p, out var mat);
            try
            {
                ShieldSound();
                for (float t = 0f; t < Close; t += Time.deltaTime)
                {
                    if (g == null) yield break;
                    if (PlayerLift.Holds(g)) yield break;   // you came back for her
                    float k = Mathf.SmoothStep(0f, 1f, t / Close);
                    Around(bubble, mat, g, Mathf.Lerp(1.6f, 1f, k), Alpha * k);
                    yield return null;
                }
                if (g == null || PlayerLift.Holds(g) || PlayerDriver.LocalPlayer == null) yield break;
                Cloud(g);
                ShrinkAlong.Finish(g);   // tiny up to here: she appears in her own size
                QuietFeet.For(g, 1.5f);
                IndoorFloor.SetFloor(g, float.NaN);
                Weak.PlaceNextToPlayer(g);
                CrawlAnim.Reground(g);
                GroundAlign.ResetHips(g);
                Cloud(g);
                g.PlayFresnelSmall();
                if (p != null && p.playerSFX != null && p.playerSFX.teleportImpactAudioRandomizer != null) p.playerSFX.teleportImpactAudioRandomizer.PlayAudioMultiplier(1f);
                Plugin.Log.LogInfo("shrink: she was still in the house, now she is next to you (magic)");
                Talk.HouseLeft(g);
                for (float t = 0f; t < Hold + Pop; t += Time.deltaTime)
                {
                    if (g == null) yield break;
                    float k = Mathf.Clamp01((t - Hold) / Pop);
                    Around(bubble, mat, g, 1f + 0.4f * k, Alpha * (1f - k));
                    yield return null;
                }
            }
            finally
            {
                busy.Remove(g);
                if (bubble != null) Object.Destroy(bubble);
                if (mat != null) Object.Destroy(mat);
            }
        }

        /// <summary>The middle of her body and how far it reaches from there, standing or sitting.</summary>
        private static Vector3 Middle(Giantess g, out float reach)
        {
            float h = Carry.HeadHeight(g) * 1.15f;
            reach = Mathf.Max(h * 0.6f, g.scale * 30f * 0.35f);
            return g.transform.position + Vector3.up * h * 0.5f;
        }

        internal static GameObject Bubble(PlayerDriver p, out Material mat)
        {
            mat = null;
            var from = p != null && p.shieldAnimator != null ? p.shieldAnimator.meshRenderer : null;
            var mesh = from != null ? from.GetComponent<MeshFilter>() : null;
            if (mesh == null) return null;
            var go = new GameObject("Manabound.Bubble") { layer = from.gameObject.layer };
            go.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            mat = new Material(from.sharedMaterial);
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.localScale = Vector3.zero;
            return go;
        }

        internal static void Around(GameObject bubble, Material mat, Giantess g, float size, float alpha)
        {
            if (bubble == null || mat == null) return;
            bubble.transform.position = Middle(g, out float reach);
            bubble.transform.localScale = Vector3.one * reach * size;
            var c = mat.color; c.a = alpha; mat.color = c;
        }

        /// <summary>Her own teleport cloud, a copy that stays where it was made.</summary>
        private static void Cloud(Giantess g)
        {
            var from = g.sfxManager != null ? g.sfxManager.shrinkingParticleSystem : null;
            if (from == null) return;
            var go = Object.Instantiate(from.gameObject, Middle(g, out _), Quaternion.identity);
            go.transform.localScale = Vector3.one * g.scale * 4f;   // made for 90 m, thin at her feet: fill her whole body
            go.SetActive(true);
            go.GetComponent<ParticleSystem>().Play();
            Object.Destroy(go, 4f);
        }
    }
}
