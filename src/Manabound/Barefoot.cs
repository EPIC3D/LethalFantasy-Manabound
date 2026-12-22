using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>A shrunk giantess (below NoDestroyBelow) is always barefoot: one foot height, collider and stance for our poses,
    /// whatever footwear the player chose. She puts her own shoes back on once she is past it and stands idle.
    /// Only what she wears right now changes; the player's saved outfit is never written.</summary>
    [HarmonyPatch]
    internal class Barefoot : MonoBehaviour
    {
        private static ConfigEntry<bool> on;
        private static float next;
        private static readonly HashSet<int> failed = new HashSet<int>();

        internal static void Bind(ConfigFile cfg) => on = cfg.Bind("Size", "BarefootWhenSmall", true, "Below NoDestroyBelow she goes barefoot; she puts her chosen footwear back on when she has grown past it.");
        internal static void ResetState() => failed.Clear();

        /// <summary>Too small for shoes right now.</summary>
        private static bool Small(Giantess g)
        {
            var setup = SetupManager.Instance;
            return on.Value && Plugin.SmallStart.Value && setup != null && !setup.isLobby && g != null && g.dialogue != null
                && Weak.StoryFor(g) && g.scale * 30f < Plugin.NoDestroyBelow.Value;
        }

        /// <summary>The game has just read the saved outfit: swap the shoes (and a skin that has no bare foot) for this mission only.</summary>
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.Setup)), HarmonyPostfix]
        private static void Pick(GiantessVariation __instance)
        {
            var v = __instance;
            if (!Small(v.GetComponentInParent<Giantess>(true))) return;
            var bare = BareShoe(v);
            var skin = BareSkin(v);
            if (bare == null || skin == null) return;
            v.currentShoeVariation = bare;
            v.currentSkinVariation = skin;
            v.currentSkinVariationItem = skin.GetItem(ShoeType.Bare);
            v.currentSkinRendererData = null;   // the renderer that shows the stains, picked as the game does
            foreach (var o in bare.renderers.Concat(v.currentSkinVariationItem.renderers))
            {
                var data = o != null ? o.GetComponent<GiantessSkinRendererData>() : null;
                var m = data != null && data.meshRenderer != null ? data.meshRenderer.sharedMaterial : null;
                if (m == null || !(m.IsKeywordEnabled("_KR_DECAL_MAP_UV4") || m.IsKeywordEnabled("_KR_DECAL_MAP_UV1") || m.IsKeywordEnabled("_KR_DECAL_MAP_UV2"))) continue;
                v.currentSkinRendererData = data;
                break;
            }
        }

        private static ShoeVariation BareShoe(GiantessVariation v) => v.shoeVariations.FirstOrDefault(s => s.shoeType == ShoeType.Bare);

        /// <summary>Her chosen skin if it can go without shoes, else plain bare skin, else any that can.</summary>
        private static SkinVariation BareSkin(GiantessVariation v)
        {
            if (v.currentSkinVariation != null && v.currentSkinVariation.VerifyItem(ShoeType.Bare)) return v.currentSkinVariation;
            return v.skinVariations.FirstOrDefault(s => s.skinType == SkinType.Bare && s.VerifyItem(ShoeType.Bare)) ?? v.skinVariations.FirstOrDefault(s => s.VerifyItem(ShoeType.Bare));
        }

        /// <summary>Just made small: shoes off now, before any pose. waking = inside her Awake (her foot IK is not set up yet).</summary>
        internal static void Check(Giantess g, bool waking = false)
        {
            if (Small(g) && g.variation.currentShoeVariation != null && g.variation.currentShoeVariation.shoeType != ShoeType.Bare && BareShoe(g.variation) != null && BareSkin(g.variation) != null)
                Dress(g, waking);
        }

        private static void Dress(Giantess g, bool waking)
        {
            if (failed.Contains(g.GetInstanceID())) return;
            try
            {
                var v = g.variation;
                var shoe = v.currentShoeVariation; var item = v.currentSkinVariationItem;
                // only shoes and skin: resetting the whole outfit would restart her cloth
                shoe.SetState(false);
                item?.SetState(false);
                g.SetupOutfit();
                var newShoe = v.currentShoeVariation; var newItem = v.currentSkinVariationItem;
                var used = new[] { newShoe.leftLegCollider, newShoe.rightLegCollider, newItem.leftFootCollider, newItem.rightFootCollider };
                foreach (var o in new[] { shoe.leftLegCollider, shoe.rightLegCollider, item?.leftFootCollider, item?.rightFootCollider })
                    if (o != null && !used.Contains(o)) o.SetActive(false);
                g.UpdateDecalTexture();
                Plugin.Log.LogInfo($"shoes: {g.name} {shoe.shoeType} -> {newShoe.shoeType} ({v.currentSkinVariation.skinType}) at {g.scale * 30f:0.0} m");
                if (waking) return;   // the rest of her Awake does it
                g.UpdateScale();
                g.UpdateFootstepAudio();
                g.ForceUpdateYOffset();
                CrawlAnim.Reground(g);   // the sole is at another height now
                GroundAlign.ResetHips(g);
            }
            catch (Exception e) { failed.Add(g.GetInstanceID()); Plugin.Log.LogError($"shoes: {g.name}: {e}"); }
        }

        private void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.5f;
            var gm = GiantessManager.Instance;
            if (gm == null || Plugin.InLobby) return;
            foreach (var g in gm.giantesses)
            {
                if (g == null || g.dialogue == null || g.variation == null || g.variation.currentShoeVariation == null || g.aiLogic == null) continue;
                if (PickupPatches.Posed(g) || GateWalk.IsCrawling(g) || Carry.Active) continue;
                if (Small(g)) { Check(g); continue; }
                if (g.variation.currentShoeVariation.shoeType != ShoeType.Bare) continue;
                // grown: her own shoes, only while she stands still (her feet are planted again)
                var b = g.aiLogic.currentBehaviour;
                if (!(b is GiantessBehaviourStandIdle || b is GiantessBehaviourLargeModeStandIdle)) continue;
                var own = g.variation.GetStartShoeVariation(g.dialogue.character);
                if (own != null && own.shoeType != ShoeType.Bare) Dress(g, false);
            }
        }
    }
}
