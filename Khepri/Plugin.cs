using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Khepri
{
    [BepInPlugin(Guid, Name, Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "local.khepri";
        public const string Name = "Khepri";
        public const string Version = "0.12.1";

        private readonly List<Action> _writeBack = new List<Action>();

        private void Awake()
        {
            // Own hidden GameObject: some Unity 6 games destroy the BepInEx manager object.
            var go = new GameObject("Khepri") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            var bot = go.AddComponent<BotCore>();
            bot.Log = msg => Logger.LogInfo(msg);

            BotSettings s = bot.S;

            // Toggles are written back when changed in game (hotkeys / overlay chips).
            s.Master = Toggle("General", "AllEnabled", true, "Master switch for every bot.", () => s.Master);
            s.Running = Toggle("Running", "Enabled", true, "Auto-run on the treadmill and the Mud Wheel treadwheel.", () => s.Running);
            s.TapMargin = F("Running", "TapMargin", 1.25f, "How far above the belt speed to tap (1.0 = exactly belt speed).");
            s.FastRamp = Toggle("Running", "FastRamp", true, "Belt reaches top speed almost immediately while you're on it. Full XP as host; as a client the server still caps XP to its own ramp.", () => s.FastRamp);
            s.RampSeconds = F("Running", "RampSeconds", 0.25f, "Seconds to top belt speed with FastRamp (game default: 32).");

            s.Weights = Toggle("Weights", "Enabled", true, "Auto-lift on the weight bench.", () => s.Weights);
            s.WeightsSnap = B("Weights", "SnapMode", false, "Use the game's built-in auto-perfect hook instead of timing the needle.");
            s.PerfectAim = F("Weights", "PerfectAim", 0.85f, "Fraction of the perfect zone to aim inside (smaller = stricter).");

            s.Sift = Toggle("Sift", "Enabled", true, "Auto-pan on the sifting tray.", () => s.Sift);
            s.SiftTakeBowl = B("Sift", "TakeBowl", true, "Take the gold chips when the bowl blocks washing.");

            s.Scrub = Toggle("Scrub", "Enabled", true, "Auto-scrub on the polishing stone.", () => s.Scrub);
            s.ScrubSpeed = F("Scrub", "Speed", 1.2f, "Scrub pace as a multiple of what the stone accepts.");
            s.ScrubAutoLoad = B("Scrub", "AutoLoad", true, "Put mud bricks from your hands onto the stone.");
            s.ScrubAutoTake = B("Scrub", "AutoTake", true, "Take polished bricks when the pile is full (hands must be empty).");
            s.ScrubTurbo = Toggle("Scrub", "Turbo", false, "Polish at the server's accepted pace instead of the client's (up to 2x faster). Works as host and client.", () => s.ScrubTurbo);
            s.TurboMargin = F("Scrub", "TurboMargin", 1.2f, "Safety factor on the server's minimum gap between scrubs (1.0 = right at the limit, 2x speed; 1.2 = about 1.67x).");

            s.Scribe = Toggle("Scribe", "Enabled", true, "Trace the glyph on the Scribe's Bench and finish the carving.", () => s.Scribe);
            s.ScribeTake = Toggle("Scribe", "TakeCarved", true, "When the bench's out-tray is full, take the carved bricks into your hands (while your stack has room) so the next carving can finish. Works as host and client.", () => s.ScribeTake);
            s.ScribeHostNoLimit = B("Scribe", "HostNoLimit", true, "As host, raise the archive's carve limit (6 a minute, 3 at once) to 6000 a minute for every player for as long as you host, and let the Scribe bot work without pauses. As a client Khepri waits for the server's limit instead.");
            s.ScribeNoise = F("Scribe", "Noise", 0f, "Hand wobble when tracing (0 = exact, about 1-3 looks hand-made and lowers the score a little).");

            s.Chisel = Toggle("Chisel", "Enabled", true, "Strike perfect mallet blows when chiseling a brick out of the pyramid.", () => s.Chisel);
            s.ChiselAutoPry = B("Chisel", "AutoPry", true, "Pry the loose brick out automatically. This pays the price the game shows from your own coins, only if you carry enough.");

            s.Place = Toggle("Place", "Enabled", true, "Plan-aware placing by hand: the aim skips cells nothing in your hands belongs in, and the brick the followed plan wants for the aimed cell goes in (right kind on the edge, friezes kept for edges). Needs the guide ([Planner] Enabled). Works as host and client.", () => s.Place);
            s.PlaceGoldEdgeOnly = Toggle("Place", "GoldEdgeOnly", false, "Edges and their chiselled holes take golden bricks only: a glazed frieze (or any brick below golden) stays off the edge. Golden bricks still go inside where the plan puts them. Works with Friezes only: then a frieze edge takes golden frieze bricks only.", () => s.PlaceGoldEdgeOnly);
            s.PlaceFriezeOnly = Toggle("Place", "FriezeOnly", false, "Where the plan carves an edge, place only frieze bricks there (and in its chiselled holes). Off: a frieze in your hands goes first, a brick of the plan's kind without one still goes in and is recut later.", () => s.PlaceFriezeOnly);
            s.PlaceStrictInside = Toggle("Place", "StrictInside", true, "Inside a layer, follow the plan exactly: only the kinds it puts there, and no more of each than it places there (300 plain bricks means the 301st stays out, fast placing and gloves included). Off: any brick goes inside unless the plan keeps it for an edge.", () => s.PlaceStrictInside);

            s.EdgePlace = Toggle("Edge", "FastPlace", true, "Place by hand, place from the trolley and move bricks in and out of stores at PlaceInterval instead of the game's 8 a second. The server checks range, the cell and your bricks, not the pace. Works as host and client.", () => s.EdgePlace);
            s.EdgePlaceInterval = F("Edge", "PlaceInterval", 0.04f, "Seconds between two places or store moves with FastPlace (the game's own: 0.125).");
            s.EdgeSift = Toggle("Edge", "Sift", true, "While Khepri sifts, report the whole batch as washed: the server washes as much as its own cap allows (fever rate x1.3), about 60% more than perfect panning outside a fever. Works as host and client.", () => s.EdgeSift);
            s.EdgeXp = Toggle("Edge", "Xp", true, "While you train (treadmill, Mud Wheel, weights, sift seat), ask for more XP than earned: the server grants its own cap, x1.35 the station's best rate. Works as host and client.", () => s.EdgeXp);
            s.EdgeChisel = Toggle("Edge", "Chisel", true, "Chisel: strike each perfect blow the moment the next one is allowed, without charging it, and pry once the server's minimum time is up (about 30% faster). Works as host and client.", () => s.EdgeChisel);

            s.EdgeBlow = Toggle("Edge", "BlowAll", true, "Blow (or fan) on every drying mold in range at once. The server checks only each mold's range; one mold by mouth and the Hand Fan's count are the client's limits. Works as host and client.", () => s.EdgeBlow);
            s.EdgeTea = Toggle("Edge", "PerfectTea", true, "Brews at the lunch hearth go in at 100% quality without the pour game. The client scores the pour and the server takes the number. Works as host and client.", () => s.EdgeTea);
            s.EdgeNoFaint = Toggle("Edge", "NoFaint", true, "Tell the server you are always busy (as on a station): it never starts a faint. You still turn woozy when hot; the server cools you down after a while. Works as host and client.", () => s.EdgeNoFaint);
            s.EdgeScoop = Toggle("Edge", "FastScoop", true, "Scoop with a margin of 1.03 over the server's allowance instead of Mold.ScoopMargin (about 12% faster than 1.15).", () => s.EdgeScoop);

            s.Mold = Toggle("Mold", "Enabled", true, "Clay and mold helper where you stand (it never moves you): scoops at the pit with the pot out until it is full, pours into filling molds in reach, collects ready bricks while your stack has room, blows or fans on drying molds. Works as host and client.", () => s.Mold);
            s.MoldScoop = B("Mold", "Scoop", true, "Scoop at a clay pit while the pot is out.");
            s.MoldPour = B("Mold", "Pour", true, "Pour into molds that are filling.");
            s.MoldCollect = Toggle("Mold", "Collect", true, "Pick up ready bricks from molds in reach while your stack has room (chip: Pick up). Off: the molds keep their bricks until you or a trolley collect them.", () => s.MoldCollect);
            s.MoldBlow = Toggle("Mold", "Blow", true, "Blow on drying molds in reach (fan them, with the Hand Fan: as many as it reaches).", () => s.MoldBlow);
            s.MoldScoopMargin = F("Mold", "ScoopMargin", 1.15f, "Safety factor on the server's scoop allowance (1.0 = right at it).");

            s.Crucible = Toggle("Crucible", "Enabled", true, "Blow into a Goldsmith's Crucible in reach to hold it white-hot while it has chips or bricks (a quarter fewer chips per golden brick). Steps aside when Pot Bellows blow on it.", () => s.Crucible);
            s.CrucibleMargin = F("Crucible", "Margin", 0.04f, "Hold the heat this far above white-hot (0.04 = 4 points).");

            s.Whip = Toggle("Whip", "Enabled", true, "With the Overseer Whip in hand, crack it at each crew in reach as its +50% boost runs out, never often enough to start the protest.", () => s.Whip);
            s.WhipLead = F("Whip", "Lead", 0.4f, "Crack when a crew's boost has this many seconds left.");

            s.Horn = Toggle("Horn", "Enabled", true, "Sound Pharaoh's Horn when it has recovered and you stand by it.", () => s.Horn);
            s.Cat = Toggle("Cat", "Enabled", true, "Pet Bastet whenever her purr runs out and you stand by her (never often enough to make her hiss).", () => s.Cat);
            s.CatLead = F("Cat", "Lead", 0.5f, "Pet when the purr has this many seconds left.");

            s.Trebuchet = Toggle("Trebuchet", "Enabled", false, "Launch a volley each time a loaded trebuchet you stand at (empty hands) is wound back. It picks its own cells, so it may not follow an edge plan; it stops before the guide's Hand-Made budget runs out.", () => s.Trebuchet);
            s.TrebuchetIgnoreHandMade = B("Trebuchet", "IgnoreHandMade", false, "Keep firing when the Hand-Made budget is used up or unknown (the guide off).");

            s.Pour = Toggle("Pour", "Enabled", true, "Pour the tea mix to the target ratio and fill line.", () => s.Pour);

            s.Heat = Toggle("Heat", "Enabled", true, "Drink / lie down when hot and a jar or lounger is in reach.", () => s.Heat);
            s.DrinkAt = F("Heat", "DrinkAt", 80f, "Drink from a nearby water jar at this heat.");
            s.RestAt = F("Heat", "RestAt", 92f, "Lie down on a nearby reed lounger at this heat (if no water).");

            s.ReEnter = Toggle("ReEnter", "Enabled", true, "Step back onto a training station after an involuntary hop-off.", () => s.ReEnter);

            s.Planner = B("Planner", "Enabled", true, "Serve the planner dashboard on localhost (open it on a second monitor).");
            s.PlannerPort = Config.Bind("Planner", "Port", 5280, "Port for http://localhost:<port>/ .").Value;
            ConfigEntry<string> goal = Config.Bind("Planner", "Goal", "prestige", new ConfigDescription("Guide goal (also switchable on the dashboard): prestige = highest score, tier = highest score without dropping a time tier, rank = least work for the best grade, speed = fastest finish.", new AcceptableValueList<string>("prestige", "tier", "rank", "speed")));
            s.PlannerGoal = goal.Value;
            s.DataDir = Paths.ConfigPath;
            _writeBack.Add(() => goal.Value = s.PlannerGoal);
            ConfigEntry<string> plan = Config.Bind("Planner", "Plan", "", "A plan from the dashboard's list to follow instead of the goal's own pick (its id, e.g. skin or max). Empty = the goal decides. Set with the Follow buttons on the dashboard.");
            s.PlannerPlan = plan.Value ?? "";
            _writeBack.Add(() => plan.Value = s.PlannerPlan);

            s.ShowOverlay = Toggle("Overlay", "Visible", true, "Show the Khepri window.", () => s.ShowOverlay);
            s.Collapsed = Toggle("Overlay", "Collapsed", false, "Compact window (status titles only).", () => s.Collapsed);
            s.GuideCard = Toggle("Overlay", "Guide", true, "Show the guide's next step, plan and time bonus as a card in the Khepri window.", () => s.GuideCard);
            ConfigEntry<int> tab = Config.Bind("Overlay", "Tab", 0, "Which tab of switches the window shows (0 Stations, 1 Around, 2 Build, 3 Slack).");
            s.UiTab = tab.Value;
            _writeBack.Add(() => tab.Value = s.UiTab);
            s.UiScale = F("Overlay", "Scale", 1f, "Window size multiplier (scales with screen height on top of this).");
            s.WindowX = Number("Overlay", "X", 24f, "Window position (saved automatically when you drag it).", () => s.WindowX);
            s.WindowY = Number("Overlay", "Y", 24f, "Window position (saved automatically when you drag it).", () => s.WindowY);

            s.UiKey = K("UiMode", Key.F4, "Free the mouse to drag the window and click its chips (pauses game input).");
            s.UiHoldKey = K("HoldForMouse", Key.LeftAlt, "Hold to free the mouse for the window; let go to go back to the game. None = off.");
            s.MasterKey = K("ToggleAll", Key.F5);
            s.RunningKey = K("ToggleRunning", Key.F6);
            s.WeightsKey = K("ToggleWeights", Key.F7);
            s.OverlayKey = K("ToggleOverlay", Key.F8);
            s.SiftKey = K("ToggleSift", Key.F9);
            s.ScrubKey = K("ToggleScrub", Key.F10);
            s.PourKey = K("TogglePour", Key.F11);
            s.ScribeKey = K("ToggleScribe", Key.F3);
            s.ChiselKey = K("ToggleChisel", Key.F2);
            s.PlaceKey = K("TogglePlace", Key.None, "Plan-aware placing on/off. None = no hotkey (use the chip in the window).");

            s.Persist = () => { foreach (Action a in _writeBack) a(); };

            bot.Version = Version;
            Logger.LogInfo($"{Name} {Version} loaded. F4 UI mode, F5 all, F6 run, F7 weights, F8 window, F9 sift, F10 scrub, F11 pour, F3 scribe, F2 chisel.");
        }

        private bool B(string section, string key, bool def, string desc) => Config.Bind(section, key, def, desc).Value;
        private float F(string section, string key, float def, string desc) => Config.Bind(section, key, def, desc).Value;
        private Key K(string key, Key def, string desc = "Set to None to disable.") => Config.Bind("Hotkeys", key, def, desc).Value;

        private bool Toggle(string section, string key, bool def, string desc, Func<bool> current)
        {
            ConfigEntry<bool> e = Config.Bind(section, key, def, desc);
            _writeBack.Add(() => e.Value = current()); // no-op (no save) when unchanged
            return e.Value;
        }

        private float Number(string section, string key, float def, string desc, Func<float> current)
        {
            ConfigEntry<float> e = Config.Bind(section, key, def, desc);
            _writeBack.Add(() => e.Value = current());
            return e.Value;
        }
    }
}
