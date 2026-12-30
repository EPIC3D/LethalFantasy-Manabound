using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Manabound
{
    /// <summary>Prototype: "travel" - the giantess carries the player while she walks.
    /// Working title "Manabound" - the final name is still open.</summary>
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.epicopy.manabound";
        public const string Name = "Manabound";
        public const string Version = "0.2.2";

        internal static ManualLogSource Log;
        /// <summary>The mod stays out of the lobby for now (it was buggy there); missions only.</summary>
        internal static bool InLobby => SetupManager.Instance == null || SetupManager.Instance.isLobby;

        internal static ConfigEntry<bool> PosesInLobby;
        internal static ConfigEntry<float> SmallSpurt, SmallGrowthBar;
        internal static ConfigEntry<string> GrowthSteps;
        internal static ConfigEntry<KeyCode> CarryKey, MountKey, CamKey, ProbeKey, CrawlTestKey, FollowKey, ComeKey, CrouchKey, KneelKey, SitKey, ReviveKey;
        internal static ConfigEntry<bool> ForceWalk, ShowOverlay, SmallStart, GateWalkOn, MissionStartSmall;
        internal static ConfigEntry<float> SmallSpeedPower, SmallAnimFactor, NoDestroyBelow, WaypointIdle, SelfieCycle, Sway, GrabReach, HoldSeconds, StartScale, CrawlMaxScale, CrawlMinScale, FollowDistance, CrawlLead, CrawlAnimSpeed, ArchHeight, CrawlExit, CrawlMoveSpeed;

        /// <summary>Settings in BepInEx/config/manabound.cfg (BepInEx itself would name the file after the GUID).</summary>
        internal static ConfigFile Cfg;
        /// <summary>Read by the Mod Menu: the settings are not in the plugin's own Config.</summary>
        public static System.Collections.Generic.IEnumerable<ConfigEntryBase> ModMenuEntries =>
            Cfg == null ? new ConfigEntryBase[0] : System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(Cfg, e => e.Value));

        /// <summary>Opens the settings file; the one of versions up to 0.2.1 is renamed, so its settings are kept.</summary>
        private void OpenConfig()
        {
            string file = System.IO.Path.Combine(Paths.ConfigPath, "manabound.cfg");
            string old = System.IO.Path.Combine(Paths.ConfigPath, Guid + ".cfg");
            if (!System.IO.File.Exists(file) && System.IO.File.Exists(old))
            {
                try
                {
                    System.IO.File.Move(old, file);
                    Log.LogInfo("Settings moved from " + Guid + ".cfg to manabound.cfg");
                }
                catch (System.Exception e)
                {
                    Log.LogWarning("Settings file not renamed, using the old one: " + e.Message);
                    file = old;
                }
            }
            Cfg = new ConfigFile(file, true, Info.Metadata);
        }

        private void Awake()
        {
            Log = Logger;
            OpenConfig();
            CarryKey = Cfg.Bind("Carry", "ToggleKey", KeyCode.Insert, "Prototype: she picks you up / puts you down.");
            MountKey = Cfg.Bind("Carry", "NextMountKey", KeyCode.Delete, "Cycle where you ride: hand, shoulder, neck, back, head, chest, foot.");
            CamKey = Cfg.Bind("Carry", "CameraModeKey", KeyCode.Pause, "Switch between the fixed selfie camera and free look.");
            ForceWalk = Cfg.Bind("Carry", "ForceWalk", true, "While carrying, she only walks or stands (no attacks, eating, grabbing).");
            SelfieCycle = Cfg.Bind("Carry", "SelfieCycleSeconds", 24f, new ConfigDescription("Selfie camera: one full cycle face -> view -> face (s).", new AcceptableValueRange<float>(6f, 120f)));
            Sway = Cfg.Bind("Carry", "CameraSway", 1f, new ConfigDescription("Handheld sway of the selfie camera (0 = none).", new AcceptableValueRange<float>(0f, 3f)));
            GrabReach = Cfg.Bind("Pickup", "GrabReach", 3.5f, new ConfigDescription("Where you stand to be picked up: distance in front of her, per unit of her scale (the lobby uses 3.5).", new AcceptableValueRange<float>(0.5f, 10f)));
            HoldSeconds = Cfg.Bind("Pickup", "HoldSeconds", 3f, new ConfigDescription("She holds you up in front of her this long before she starts walking (s).", new AcceptableValueRange<float>(0f, 30f)));
            SmallStart = Cfg.Bind("Size", "StartAtLobbySize", true, "The small-size story: when a revive would take her below 90 m she becomes small and weak (wake-up scene, carrying, growing back).");
            MissionStartSmall = Cfg.Bind("Size", "MissionStartSmall", false, "Test only: missions already start small (with the wake-up scene).");
            StartScale = Cfg.Bind("Size", "StartScale", 0.067f, new ConfigDescription("Her size at the start of a mission (game scale; 1 = 30 m (as the game shows), lobby = 0.8, normal mission start = 3).", new AcceptableValueRange<float>(0.03f, 3f)));
            TrueSize.Bind(Cfg);
            ProbeKey = Cfg.Bind("Debug", "ProbeKey", KeyCode.ScrollLock, "Writes a level report (her path network, walls, gates) to the BepInEx log.");
            Mounts.Bind(Cfg); Talk.Bind(Cfg); TestAids.Bind(Cfg); BreastTest.Bind(Cfg); PlayerLift.Bind(Cfg); ShrinkAlong.Bind(Cfg); HouseLetsGo.Bind(Cfg); CarryCloth.Bind(Cfg); Indoors.Bind(Cfg); FoodWish.Bind(Cfg); Potions.Bind(Cfg); SoftSteps.Bind(Cfg); Weak.Bind(Cfg); MagicLeak.Bind(Cfg);
            SmallSpeedPower = Cfg.Bind("Size", "SmallSpeedPower2", 0.75f, "Below 90 m her walking speed shrinks with her size to this power: 1 = in proportion (very slow when tiny), 0.5 = much faster, 0 = 90 m speed.");
            SmallAnimFactor = Cfg.Bind("Size", "SmallAnimFactor2", 0.6f, "Her animations play faster while small, to match her faster walk (SmallSpeedPower): 1 = matched (no foot sliding), less = slower, longer steps.");
            Waypoint.Key = Cfg.Bind("Carry", "WaypointKey", KeyCode.Mouse2, "Riding her chest or head: marks the ground where you look; she walks there.");
            WaypointIdle = Cfg.Bind("Carry", "WaypointIdle", 6f, "Seconds she stands idle at a waypoint (thrown warp item while riding chest/head) before wandering again.");
            NoDestroyBelow = Cfg.Bind("Size", "NoDestroyBelow", 11f, "Below this height (m) she breaks nothing she moves through, so she fits indoors."); Barefoot.Bind(Cfg); Feeding.Bind(Cfg); Climb.Bind(Cfg); BodyGrab.Bind(Cfg);
            CrawlTestKey = Cfg.Bind("Poses", "CrawlTestKey", KeyCode.F5, "Akipo goes down on all fours (press again: up).");
            CrouchKey = Cfg.Bind("Poses", "CrouchKey", KeyCode.F9, "Akipo crouches (press again: up).");
            KneelKey = Cfg.Bind("Poses", "KneelKey", KeyCode.F10, "Akipo kneels (lap pose; press again: up).");
            ReviveKey = Cfg.Bind("Poses", "ReviveKey", KeyCode.Home, "Akipo's revive hand hold (press again: she puts it down).");
            SmallGrowthBar = Cfg.Bind("Size", "SmallGrowthBar", 30f, "Growth bar size below 78 m (the game's own formula breaks there; at 90 m it is about 50).");
            SmallSpurt = Cfg.Bind("Size", "SmallSpurt", 0.45f, "Growth spurt size factor below 78 m (one spurt adds about 2.5x this in scale, 1 scale = 30 m).");
            GrowthSteps = Cfg.Bind("Size", "GrowthSteps", "0.133,0.267,0.4,0.8,1.6", "Below scale 2.6 each growth spurt ends at the next of these sizes (game scale, 1 = 30 m as the game shows; default 4, 8, 12, 24, 48 m). Above the last one SmallSpurt applies.");
            PosesInLobby = Cfg.Bind("Poses", "InLobby", false, "Test only: pose keys also work in the lobby (the mod otherwise stays out of the lobby).");
            SitKey = Cfg.Bind("Poses", "SitKey", KeyCode.F11, "Akipo sits down (press again: up).");
            GateWalkOn = Cfg.Bind("Gates", "Enabled", true, "Small Akipo walks the level's paths and crawls through the gates instead of walking through walls.");
            CrawlLead = Cfg.Bind("Gates", "CrawlLead", 7f, "Metres before the gate segment where she goes down on all fours");
            ArchHeight = Cfg.Bind("Gates", "ArchHeight", 7f, "Height (m above her feet) probed for a wall over a gate without crawl path; lower it if she crawls through open passages");
            CrawlExit = Cfg.Bind("Gates", "CrawlExit", 4f, "Metres she keeps crawling past the far side of a wall arch");
            CrawlMoveSpeed = Cfg.Bind("Gates", "CrawlMoveSpeed", 1.15f, "Her travel speed while crawling, relative to walking");
            CrawlAnimSpeed = Cfg.Bind("Gates", "CrawlAnimSpeed", 0.42f, "Playback speed of the crawl loop (lower if her hands slide forward)");
            CrawlMinScale = Cfg.Bind("Gates", "CrawlMinScale", 0.25f, "Below this size (game scale, 1 = 30 m; 0.25 = 7.5 m) she walks through gates upright.");
            CrawlMaxScale = Cfg.Bind("Gates", "CrawlMaxScale2", 0.85f, new ConfigDescription("Up to this size she uses the paths and crawls through gates; above it she steps over the walls as usual (1 = 30 m).", new AcceptableValueRange<float>(0.3f, 3f)));
            FollowKey = Cfg.Bind("Gates", "FollowKey", KeyCode.F6, "Companion mode on/off: small Akipo roams the walled zone you are in; when you go to another zone she follows you (crawling through the gates).");
            ComeKey = Cfg.Bind("Gates", "ComeHereKey", KeyCode.F7, "Call her: small Akipo walks to you now (through the gates if needed).");
            FollowDistance = Cfg.Bind("Gates", "FollowDistance", 25f, new ConfigDescription("Following: she stops when you are this close (units).", new AcceptableValueRange<float>(5f, 100f)));
            ShowOverlay = Cfg.Bind("Debug", "ShowOverlay", false, "Debug: small status text (top right) with her size, behaviour and growth.");

            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            CarryPatches.Apply(new Harmony(Guid + ".carry"));

            var go = new GameObject("Manabound");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<Carry>();
            go.AddComponent<Probe>();
            go.AddComponent<CrawlTest>();
            go.AddComponent<GateWalkTicker>();
            go.AddComponent<GroundAlign>();
            go.AddComponent<TestAids>();
            go.AddComponent<BreastTest>();
            go.AddComponent<PlayerLift>();
            go.AddComponent<CarryCloth>();
            go.AddComponent<Indoors>();
            go.AddComponent<FoodWish>();
            go.AddComponent<Waypoint>();
            go.AddComponent<Weak>();
            go.AddComponent<Barefoot>();
            go.AddComponent<MagicLeak>();
            go.AddComponent<Feeding>();
            go.AddComponent<Climb>();
            go.AddComponent<TwinGuard>();
            // every scene change (mission <-> lobby) starts clean: nothing of the mod may carry over
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, mode) =>
            {
                // a scene added to the running one (another mod; the game itself has code for it but does not use it): not a new mission, keep everything
                // (forgetting her real size while she is shrunk with you would leave her tiny for good)
                if (mode == UnityEngine.SceneManagement.LoadSceneMode.Additive) { Log.LogInfo("scene added: mod state kept"); return; }
                Carry.Instance?.ResetState(); CrawlTest.ResetState(); PlayerLift.ResetState(); Feeding.Standing = false; GateWalk.ResetState(); GroundAlign.Clear(); IndoorFloor.ResetState(); Indoors.Breaking = Indoors.Waiting = Indoors.Outgrown = false; Indoors.ResetWalk(); FoodWish.ResetState(); Potions.ResetState(); Waypoint.Reset(); Weak.ResetState(); Barefoot.ResetState();
                Log.LogInfo("scene loaded: mod state reset");
            };
            Log.LogInfo($"{Name} {Version} loaded.");
        }
    }
}
