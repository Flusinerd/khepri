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
        public const string Version = "0.7.0";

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
            s.ScribeHostNoLimit = B("Scribe", "HostNoLimit", true, "As host, lift the archive's carve limit (6 a minute) while Khepri scribes; restored when you leave the bench. As a client Khepri waits for the server's limit instead.");
            s.ScribeNoise = F("Scribe", "Noise", 0f, "Hand wobble when tracing (0 = exact, about 1-3 looks hand-made and lowers the score a little).");

            s.Chisel = Toggle("Chisel", "Enabled", true, "Strike perfect mallet blows when chiseling a brick out of the pyramid.", () => s.Chisel);
            s.ChiselAutoPry = B("Chisel", "AutoPry", true, "Pry the loose brick out automatically. This pays the price the game shows from your own coins, only if you carry enough.");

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
            s.UiScale = F("Overlay", "Scale", 1f, "Window size multiplier (scales with screen height on top of this).");
            s.WindowX = Number("Overlay", "X", 24f, "Window position (saved automatically when you drag it).", () => s.WindowX);
            s.WindowY = Number("Overlay", "Y", 24f, "Window position (saved automatically when you drag it).", () => s.WindowY);

            s.UiKey = K("UiMode", Key.F4, "Free the mouse to drag the window and click its chips (pauses game input).");
            s.MasterKey = K("ToggleAll", Key.F5);
            s.RunningKey = K("ToggleRunning", Key.F6);
            s.WeightsKey = K("ToggleWeights", Key.F7);
            s.OverlayKey = K("ToggleOverlay", Key.F8);
            s.SiftKey = K("ToggleSift", Key.F9);
            s.ScrubKey = K("ToggleScrub", Key.F10);
            s.PourKey = K("TogglePour", Key.F11);
            s.ScribeKey = K("ToggleScribe", Key.F3);
            s.ChiselKey = K("ToggleChisel", Key.F2);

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
