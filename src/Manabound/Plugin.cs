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
        public const string Name = "LethalFantasy Manabound";
        public const string Version = "0.2.1";

        internal static ManualLogSource Log;
        /// <summary>The mod stays out of the lobby for now (it was buggy there); missions only.</summary>
        internal static bool InLobby => SetupManager.Instance == null || SetupManager.Instance.isLobby;

        internal static ConfigEntry<bool> PosesInLobby;
        internal static ConfigEntry<float> SmallSpurt, SmallGrowthBar;
        internal static ConfigEntry<string> GrowthSteps;
        internal static ConfigEntry<KeyCode> CarryKey, MountKey, CamKey, ProbeKey, CrawlTestKey, FollowKey, ComeKey, CrouchKey, KneelKey, SitKey, ReviveKey;
        internal static ConfigEntry<bool> ForceWalk, ShowOverlay, SmallStart, GateWalkOn, MissionStartSmall;
        internal static ConfigEntry<float> SmallSpeedPower, SmallAnimFactor, NoDestroyBelow, WaypointIdle, SelfieCycle, Sway, GrabReach, HoldSeconds, StartScale, CrawlMaxScale, CrawlMinScale, FollowDistance, CrawlLead, CrawlAnimSpeed, ArchHeight, CrawlExit, CrawlMoveSpeed;

        private void Awake()
        {
            Log = Logger;
            CarryKey = Config.Bind("Carry", "ToggleKey", KeyCode.Insert, "Prototype: she picks you up / puts you down.");
            MountKey = Config.Bind("Carry", "NextMountKey", KeyCode.Delete, "Cycle where you ride: hand, shoulder, neck, back, head, chest, foot.");
            CamKey = Config.Bind("Carry", "CameraModeKey", KeyCode.Pause, "Switch between the fixed selfie camera and free look.");
            ForceWalk = Config.Bind("Carry", "ForceWalk", true, "While carrying, she only walks or stands (no attacks, eating, grabbing).");
            SelfieCycle = Config.Bind("Carry", "SelfieCycleSeconds", 24f, new ConfigDescription("Selfie camera: one full cycle face -> view -> face (s).", new AcceptableValueRange<float>(6f, 120f)));
            Sway = Config.Bind("Carry", "CameraSway", 1f, new ConfigDescription("Handheld sway of the selfie camera (0 = none).", new AcceptableValueRange<float>(0f, 3f)));
            GrabReach = Config.Bind("Pickup", "GrabReach", 3.5f, new ConfigDescription("Where you stand to be picked up: distance in front of her, per unit of her scale (the lobby uses 3.5).", new AcceptableValueRange<float>(0.5f, 10f)));
            HoldSeconds = Config.Bind("Pickup", "HoldSeconds", 3f, new ConfigDescription("She holds you up in front of her this long before she starts walking (s).", new AcceptableValueRange<float>(0f, 30f)));
            SmallStart = Config.Bind("Size", "StartAtLobbySize", true, "The small-size story: when a revive would take her below 90 m she becomes small and weak (wake-up scene, carrying, growing back).");
            MissionStartSmall = Config.Bind("Size", "MissionStartSmall", false, "Test only: missions already start small (with the wake-up scene).");
            StartScale = Config.Bind("Size", "StartScale", 0.067f, new ConfigDescription("Her size at the start of a mission (game scale; 1 = 30 m (as the game shows), lobby = 0.8, normal mission start = 3).", new AcceptableValueRange<float>(0.03f, 3f)));
            TrueSize.Bind(Config);
            ProbeKey = Config.Bind("Debug", "ProbeKey", KeyCode.ScrollLock, "Writes a level report (her path network, walls, gates) to the BepInEx log.");
            Mounts.Bind(Config); Talk.Bind(Config); TestAids.Bind(Config); BreastTest.Bind(Config); PlayerLift.Bind(Config); ShrinkAlong.Bind(Config); HouseLetsGo.Bind(Config); CarryCloth.Bind(Config); Indoors.Bind(Config); FoodWish.Bind(Config); Potions.Bind(Config); SoftSteps.Bind(Config); Weak.Bind(Config); MagicLeak.Bind(Config);
            SmallSpeedPower = Config.Bind("Size", "SmallSpeedPower2", 0.75f, "Below 90 m her walking speed shrinks with her size to this power: 1 = in proportion (very slow when tiny), 0.5 = much faster, 0 = 90 m speed.");
            SmallAnimFactor = Config.Bind("Size", "SmallAnimFactor2", 0.6f, "Her animations play faster while small, to match her faster walk (SmallSpeedPower): 1 = matched (no foot sliding), less = slower, longer steps.");
            Waypoint.Key = Config.Bind("Carry", "WaypointKey", KeyCode.Mouse2, "Riding her chest or head: marks the ground where you look; she walks there.");
            WaypointIdle = Config.Bind("Carry", "WaypointIdle", 6f, "Seconds she stands idle at a waypoint (thrown warp item while riding chest/head) before wandering again.");
            NoDestroyBelow = Config.Bind("Size", "NoDestroyBelow", 11f, "Below this height (m) she breaks nothing she moves through, so she fits indoors."); Barefoot.Bind(Config); Feeding.Bind(Config); Climb.Bind(Config); BodyGrab.Bind(Config);
            CrawlTestKey = Config.Bind("Poses", "CrawlTestKey", KeyCode.F5, "Akipo goes down on all fours (press again: up).");
            CrouchKey = Config.Bind("Poses", "CrouchKey", KeyCode.F9, "Akipo crouches (press again: up).");
            KneelKey = Config.Bind("Poses", "KneelKey", KeyCode.F10, "Akipo kneels (lap pose; press again: up).");
            ReviveKey = Config.Bind("Poses", "ReviveKey", KeyCode.Home, "Akipo's revive hand hold (press again: she puts it down).");
            SmallGrowthBar = Config.Bind("Size", "SmallGrowthBar", 30f, "Growth bar size below 78 m (the game's own formula breaks there; at 90 m it is about 50).");
            SmallSpurt = Config.Bind("Size", "SmallSpurt", 0.45f, "Growth spurt size factor below 78 m (one spurt adds about 2.5x this in scale, 1 scale = 30 m).");
            GrowthSteps = Config.Bind("Size", "GrowthSteps", "0.133,0.267,0.4,0.8,1.6", "Below scale 2.6 each growth spurt ends at the next of these sizes (game scale, 1 = 30 m as the game shows; default 4, 8, 12, 24, 48 m). Above the last one SmallSpurt applies.");
            PosesInLobby = Config.Bind("Poses", "InLobby", false, "Test only: pose keys also work in the lobby (the mod otherwise stays out of the lobby).");
            SitKey = Config.Bind("Poses", "SitKey", KeyCode.F11, "Akipo sits down (press again: up).");
            GateWalkOn = Config.Bind("Gates", "Enabled", true, "Small Akipo walks the level's paths and crawls through the gates instead of walking through walls.");
            CrawlLead = Config.Bind("Gates", "CrawlLead", 7f, "Metres before the gate segment where she goes down on all fours");
            ArchHeight = Config.Bind("Gates", "ArchHeight", 7f, "Height (m above her feet) probed for a wall over a gate without crawl path; lower it if she crawls through open passages");
            CrawlExit = Config.Bind("Gates", "CrawlExit", 4f, "Metres she keeps crawling past the far side of a wall arch");
            CrawlMoveSpeed = Config.Bind("Gates", "CrawlMoveSpeed", 1.15f, "Her travel speed while crawling, relative to walking");
            CrawlAnimSpeed = Config.Bind("Gates", "CrawlAnimSpeed", 0.42f, "Playback speed of the crawl loop (lower if her hands slide forward)");
            CrawlMinScale = Config.Bind("Gates", "CrawlMinScale", 0.25f, "Below this size (game scale, 1 = 30 m; 0.25 = 7.5 m) she walks through gates upright.");
            CrawlMaxScale = Config.Bind("Gates", "CrawlMaxScale2", 0.85f, new ConfigDescription("Up to this size she uses the paths and crawls through gates; above it she steps over the walls as usual (1 = 30 m).", new AcceptableValueRange<float>(0.3f, 3f)));
            FollowKey = Config.Bind("Gates", "FollowKey", KeyCode.F6, "Companion mode on/off: small Akipo roams the walled zone you are in; when you go to another zone she follows you (crawling through the gates).");
            ComeKey = Config.Bind("Gates", "ComeHereKey", KeyCode.F7, "Call her: small Akipo walks to you now (through the gates if needed).");
            FollowDistance = Config.Bind("Gates", "FollowDistance", 25f, new ConfigDescription("Following: she stops when you are this close (units).", new AcceptableValueRange<float>(5f, 100f)));
            ShowOverlay = Config.Bind("Debug", "ShowOverlay", false, "Debug: small status text (top right) with her size, behaviour and growth.");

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
