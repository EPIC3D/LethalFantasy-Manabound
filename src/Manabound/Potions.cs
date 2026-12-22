using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Potions thrown into her mouth: shield = her magic stops leaking and grows a little by itself for a while, sprint = food counts double,
    /// infinite shield = she eats anything, item sight = one growth step at once. Blessed ones last longer.
    /// The timed ones count for the twins together (feeding goes in turns).</summary>
    internal static class Potions
    {
        private static ConfigEntry<bool> enabled;
        private static ConfigEntry<float> leakSecs, shieldGrow, doubleSecs, anySecs, foodTimes, blessedTimes;
        private static ConfigEntry<string> leakLine, doubleLine, anyLine, growLine;
        private static float leakUntil, doubleUntil, anyUntil, growTimes = 1f;

        internal static void Bind(ConfigFile cfg)
        {
            enabled = cfg.Bind("Potions", "Enabled", true, "Potions can be thrown into her mouth like food (below Feeding.MaxHeight).");
            leakSecs = cfg.Bind("Potions", "ShieldSeconds", 60f, "Shield potion: her magic does not leak for this many seconds. Also the most it can last: another one starts the time again.");
            shieldGrow = cfg.Bind("Potions", "ShieldGrowth", 0.25f, "Shield potion: part of her growth bar that fills by itself over ShieldSeconds (0 = off). Blessed: BlessedTimes as much, not longer.");
            doubleSecs = cfg.Bind("Potions", "SprintDoubleFood", 60f, "Sprint potion: food counts more for this many seconds.");
            foodTimes = cfg.Bind("Potions", "SprintFoodTimes", 2f, "Sprint potion: food counts this many times.");
            anySecs = cfg.Bind("Potions", "InfiniteShieldAnyFood", 60f, "Infinite shield potion: she eats any food for this many seconds.");
            blessedTimes = cfg.Bind("Potions", "BlessedTimes", 1.5f, "A blessed potion lasts this many times longer (shield: fills this many times more instead).");
            leakLine = cfg.Bind("Potions", "ShieldLine", "Mmm... it's warm. My magic feels so calm now.", "Said after a shield potion.");
            doubleLine = cfg.Bind("Potions", "SprintLine", "Whoa, I'm STARVING all of a sudden! Quick, feed me!", "Said after a sprint potion.");
            anyLine = cfg.Bind("Potions", "InfiniteShieldLine", "Heehee... I could eat anything right now. Anything!", "Said after an infinite shield potion.");
            growLine = cfg.Bind("Potions", "SightLine", "Huh? I can see everything from up he- oh. OH. I'm growing!", "Said after an item sight potion.");
        }

        internal static bool Is(GrabbableItem item) => enabled.Value && item is PotionItem;
        internal static bool NoLeak => Time.time < leakUntil;
        /// <summary>Growth bar gained per second while the shield potion works.</summary>
        internal static float Growth(Giantess g) => NoLeak && g.growth.growthMaxCharge > 0f ? g.growth.growthMaxCharge * Mathf.Max(0f, shieldGrow.Value) * growTimes / Mathf.Max(1f, leakSecs.Value) : 0f;
        internal static bool AnyFood => Time.time < anyUntil;
        internal static float FoodTimes => Time.time < doubleUntil ? Mathf.Max(1f, foodTimes.Value) : 1f;
        internal static void ResetState() => leakUntil = doubleUntil = anyUntil = 0f;

        private static float Longer(float until, float secs) => Mathf.Max(until, Time.time) + secs;   // another one adds up

        internal static void Drink(Giantess g, GrabbableItem item)
        {
            var potion = (PotionItem)item;
            var effect = potion.effect;
            float t = potion.blessed ? Mathf.Max(1f, blessedTimes.Value) : 1f;
            var p = PlayerDriver.LocalPlayer;
            if (p != null && p.cameraAudioSFX != null) potion.PlaySFX(p.cameraAudioSFX);
            string line;
            switch (effect)
            {
                case PotionItem.Effect.ShieldRecover: growTimes = NoLeak ? Mathf.Max(growTimes, t) : t; leakUntil = Time.time + leakSecs.Value; line = leakLine.Value; break;
                case PotionItem.Effect.InfiniteSprint: doubleUntil = Longer(doubleUntil, doubleSecs.Value * t); line = doubleLine.Value; break;
                case PotionItem.Effect.InfiniteShield: anyUntil = Longer(anyUntil, anySecs.Value * t); line = anyLine.Value; break;
                default:
                    // a full bar on top of what she has: exactly one step, what was collected stays
                    var gr = g.growth;
                    if (gr != null && gr.growthMaxCharge > 0f) gr.growthCharge = Mathf.Min(gr.growthCharge + gr.growthMaxCharge, gr.growthMaxCharge * 1.99f);
                    line = growLine.Value; break;
            }
            item.DestroyInteractable();
            g.PlayFresnelSmall();
            Talk.Line(g, line, DialogueExpression.Happy);
            Plugin.Log.LogInfo($"potion: {effect}{(potion.blessed ? " (blessed)" : "")}: no leak {Left(leakUntil)} s (+{Growth(g):0.00}/s), food x{FoodTimes:0.#} {Left(doubleUntil)} s, any food {Left(anyUntil)} s, growth {g.growth?.growthCharge:0.0}/{g.growth?.growthMaxCharge:0.0}");
        }

        private static string Left(float until) => Mathf.Max(0f, until - Time.time).ToString("0");
    }
}
