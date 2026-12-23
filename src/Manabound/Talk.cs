using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Plays the game's own dialogue groups (Akipo) for mod events.</summary>
    internal static class Talk
    {
        internal static ConfigEntry<string> ComeLines, FollowLines, LiftLines, LiftRed, LiftBlue, LiftText, LiftBigLines, LiftBigText, FeedReady, FeedEat, FeedNearlyFull, FeedFull, BurstAkipo, BurstRed, BurstBlue, LeftAkipo, LeftRed, LeftBlue;
        internal static ConfigEntry<float> Cooldown;
        private static float last = -999f;

        internal static void Bind(ConfigFile c)
        {
            ComeLines = c.Bind("Dialogue", "ComeHere", "CRUCIBLE_WALK", "Comma separated dialogue groups (without CHARACTER_DIALOGUE_ prefix) said on come here");
            FollowLines = c.Bind("Dialogue", "Follow", "CRUCIBLE_WALK", "Dialogue groups said when she starts following you to another zone");
            LiftLines = c.Bind("Dialogue", "Lift", "ENDGAME_CHASE_END_RESULT_11_1", "Said when you lift tiny Akipo into your arms (\"would you carry me home\").");
            LiftText = c.Bind("Dialogue", "LiftText2", "Think you can carry me home little one? Hehehe", "If this game version has no Lift line: she says this text instead.");
            LiftRed = c.Bind("Dialogue", "LiftRed", "ENDGAME_CHASE_END_RESULT_2_1", "Red's own line when you lift her (\"You should carry me home\").");
            LiftBlue = c.Bind("Dialogue", "LiftBlue", "GROW_END_5_2", "Blue's own line when you lift her (\"You are proof small things can still surprise you\").");
            LiftBigLines = c.Bind("Dialogue", "LiftBig", "MANABOUND_LIFT_BIG", "Said when you lift her while she is taller than you (a line id; unknown ids use LiftBigText).");
            LiftBigText = c.Bind("Dialogue", "LiftBigText", "Um... shouldn't I be the one carrying you? Hehe, don't drop me!", "What she says when lifted while taller than you.");
            FeedReady = c.Bind("Dialogue", "FeedReady", "CRUCIBLE_HUNGRY", "Said when she stops / takes a pose to be fed.");
            FeedEat = c.Bind("Dialogue", "FeedEat", "CRUCIBLE_EAT", "Said when she eats a thrown item.");
            FeedNearlyFull = c.Bind("Dialogue", "FeedNearlyFull", "CRUCIBLE_NEARLYFULL", "Said when she eats and her food bar is over 80%.");
            FeedFull = c.Bind("Dialogue", "FeedFull", "CRUCIBLE_FULL", "Said when her food bar becomes full.");
            BurstAkipo = c.Bind("Dialogue", "HouseBurstAkipo", "EVENT_FMASSAGE_IDLE_17_1|HOUSE_ARRIVE_ROOF_1", "Left behind in the shrink house: said when you walk out | when the house is gone (game line ids or text; either may be empty).");
            LeftAkipo = c.Bind("Dialogue", "HouseLeftAkipo", "HOUSE_SURVIVED_NORMAL_8_1", "Left behind in the shrink house, she has come to you by magic (a game line id or text; empty = nothing).");
            LeftRed = c.Bind("Dialogue", "HouseLeftRed", "ANGRY_RETURN_GENERIC_1", "As HouseLeftAkipo, Red's own line.");
            LeftBlue = c.Bind("Dialogue", "HouseLeftBlue", "HOUSE_ESCAPE_EARLY_2_1", "As HouseLeftAkipo, Blue's own line.");
            BurstRed = c.Bind("Dialogue", "HouseBurstRed", "GROW_START2_9|WALKING_ACCIDENT_STOMP_1", "As HouseBurstAkipo, Red's own lines.");
            BurstBlue = c.Bind("Dialogue", "HouseBurstBlue", "TITLE_RANDOM_18_1|GROW_END_19_4", "As HouseBurstAkipo, Blue's own lines.");
            Cooldown = c.Bind("Dialogue", "Cooldown", 20f, "Minimum seconds between mod-triggered lines");
        }

        /// <summary>Lifted: each one says her own line (only Akipo has a text to fall back on).</summary>
        internal static void Lifted(Giantess g)
        {
            var who = g != null && g.dialogue != null ? g.dialogue.character : CharacterType.None;
            if (who == CharacterType.RedTwin) Say(g, LiftRed);
            else if (who == CharacterType.BlueTwin) Say(g, LiftBlue);
            else Say(g, LiftLines, LiftText.Value);
        }

        internal static void HouseLeft(Giantess g)
        {
            var who = g != null && g.dialogue != null ? g.dialogue.character : CharacterType.None;
            Line(g, (who == CharacterType.RedTwin ? LeftRed : who == CharacterType.BlueTwin ? LeftBlue : LeftAkipo).Value, urgent: true);
        }

        /// <summary>Growing out of the shrink house: 0 = she feels it coming, 1 = the house is gone.</summary>
        internal static void HouseBurst(Giantess g, int part)
        {
            var who = g != null && g.dialogue != null ? g.dialogue.character : CharacterType.None;
            var all = (who == CharacterType.RedTwin ? BurstRed : who == CharacterType.BlueTwin ? BurstBlue : BurstAkipo).Value.Split('|');
            if (part < all.Length) Line(g, all[part], urgent: true);
        }

        /// <summary>A single line id (e.g. AKIPO_DIALOGUE_ENDGAME_CHASE_END_RESULT_11_1): find the event holding it in any
        /// group and store it as a group of its own, so exactly that line is said.</summary>
        private static string SingleLine(Giantess g, string line, string phrase)
        {
            var dict = DialogueStorage.storageDictionary;
            if (dict == null) return null;
            string own = "MANABOUND1_" + line;   // 1: a single line (older builds stored the whole exchange)
            if (dict.ContainsKey(own)) return own;
            foreach (var grp in dict.Values.ToList())
                foreach (var e in grp.list)
                    if (e.array != null && e.array.Any(a => string.Equals(a.text, line, System.StringComparison.OrdinalIgnoreCase) || string.Equals(a.tag, line, System.StringComparison.OrdinalIgnoreCase)))
                    {
                        // only that one line (the event holds the whole exchange it belongs to)
                        var one = e.array.First(a => string.Equals(a.text, line, System.StringComparison.OrdinalIgnoreCase) || string.Equals(a.tag, line, System.StringComparison.OrdinalIgnoreCase));
                        var mine = new DialogueEventGroup(own); mine.Add(new DialogueEvent(one));
                        dict[own] = mine;
                        Plugin.Log.LogInfo($"dialogue line {line} found in {grp.key}");
                        return own;
                    }
            if (string.IsNullOrEmpty(phrase)) return null;
            // not in this game version: our own line (a text that is no localization key is shown as it is)
            var own2 = new DialogueEventGroup(own);
            own2.Add(new DialogueEvent(new DialogueExpressionAndText(g.dialogue.character, DialogueExpression.OpenSmile, phrase)));
            dict[own] = own2;
            Plugin.Log.LogInfo($"dialogue line {line} not in this version: using our own text");
            return own;
        }

        internal static void Say(Giantess g, ConfigEntry<string> groups, string phrase = null, bool force = false)
        {
            if (g == null || DialogueManager.Instance == null || !force && Time.time - last < Cooldown.Value) return;
            bool Has(string k) => DialogueStorage.storageDictionary != null && DialogueStorage.storageDictionary.ContainsKey(k);
            // a line id (GROUP_1) falls back to its group (GROUP) if only groups are stored
            var keys = groups.Value.Split(',').Select(s => g.GetDialogueKey(s.Trim())).Select(k => Has(k) ? k : SingleLine(g, k, phrase)).Where(k => k != null).ToList();
            if (keys.Count == 0) { Plugin.Log.LogWarning("no dialogue group for: " + groups.Value); return; }
            last = Time.time;
            DialogueManager.Instance.AddDialgoueGroup(g, keys);
        }

        /// <summary>urgent: also while her twin at the shrink house has the word (priority 999).
        /// One line now: a line id of the game (e.g. REVIVE_START_9, said as it is) or our own English text
        /// (shown with the given face).</summary>
        internal static bool Ours;   // a line of ours is being added (the wake-up scene mutes the game's own talk)

        internal static void Line(Giantess g, string item, DialogueExpression face = DialogueExpression.OpenSmile, bool urgent = false)
        {
            if (g == null || DialogueManager.Instance == null || string.IsNullOrWhiteSpace(item)) return;
            item = item.Trim();
            string key;
            bool isId = item.All(ch => char.IsUpper(ch) || char.IsDigit(ch) || ch == '_');
            var dict = DialogueStorage.storageDictionary;
            if (isId)
            {
                key = item.Contains("_DIALOGUE_") ? item : g.GetDialogueKey(item);   // may already name whose line it is
                if (dict == null || !dict.ContainsKey(key)) key = SingleLine(g, key, null);
                if (key == null) { Plugin.Log.LogWarning("no dialogue line " + item); return; }
            }
            else
            {
                if (dict == null) return;
                key = "MANABOUND_TEXT_" + g.dialogue.character + "_" + face + "_" + item.GetHashCode().ToString("x");
                if (!dict.ContainsKey(key))
                {
                    var grp = new DialogueEventGroup(key);
                    grp.Add(new DialogueEvent(new DialogueExpressionAndText(g.dialogue.character, face, item)));
                    dict[key] = grp;
                }
            }
            last = Time.time;
            Ours = true;
            try { DialogueManager.Instance.AddDialgoueGroup(g, key, urgent ? 1000 : 0, new TagFilters(null, DialogueFilter.NoFilter, forceFollowupDialogue: false, ignoreAllGtsExistsCheck: true)); }
            finally { Ours = false; }
        }
    }
}

namespace Manabound
{
    /// <summary>During the wake-up scene only our lines are said: the game's own chatter would keep your answer bubbles hidden.</summary>
    [HarmonyLib.HarmonyPatch]
    internal static class WakeMute
    {
        static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            foreach (var m in typeof(DialogueManager).GetMethods())
                if (m.Name == "AddDialgoueGroup" && m.GetParameters().Length >= 3 && m.GetParameters()[2].ParameterType.Name == "GiantessPriority") yield return m;
        }
        static bool Prefix()
        {
            if (Weak.InLap && !Talk.Ours) { Plugin.Log.LogInfo("weak: game line muted"); return false; }
            return true;
        }
    }
}

