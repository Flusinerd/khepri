using UnityEngine.InputSystem;

namespace Khepri
{
    /// <summary>All runtime settings; Plugin fills these from the BepInEx config.</summary>
    public sealed class BotSettings
    {
        public bool Master = true;          // F5: pause/resume everything

        // Treadmill + Mud Wheel treadwheel
        public bool Running = true;
        public float TapMargin = 1.25f;     // tap rate = belt / metresPerTap * margin + 1
        public bool FastRamp = true;
        public float RampSeconds = 0.25f;   // game default 32 s

        // Weight bench
        public bool Weights = true;
        public bool WeightsSnap;            // use the game's auto-perfect test hook
        public float PerfectAim = 0.85f;

        // Gold sifting
        public bool Sift = true;
        public bool SiftTakeBowl = true;

        // Polishing stone
        public bool Scrub = true;
        public float ScrubSpeed = 1.2f;     // multiple of the rate the stone accepts
        public bool ScrubAutoLoad = true;
        public bool ScrubAutoTake = true;
        public bool ScrubTurbo;             // send at the server's accepted pace (up to 2x)
        public float TurboMargin = 1.2f;    // safety factor on the server's minimum gap

        // Scribe's Bench
        public bool Scribe = true;
        public float ScribeNoise;           // hand wobble when tracing (0 = exact)
        public bool ScribeTake = true;      // out-tray full: take the carved bricks into your hands so carving goes on
        public bool ScribeHostNoLimit = true; // as host, lift the 6-carvings-a-minute limit while scribing

        // Mason's chisel
        public bool Chisel = true;
        public bool ChiselAutoPry = true;   // pry the loose brick out (costs coins)

        // Placing by hand, steered by the followed plan
        public bool Place = true;
        public bool PlaceGoldEdgeOnly = false; // edges take golden bricks only (no glazed friezes); gold still goes inside
        public bool PlaceFriezeOnly = false;  // a frieze edge takes only friezes (off: friezes first, the plan's kind without one passes)
        public bool PlaceStrictInside = true; // inside a layer only the plan's kinds, up to its count of each (off: any brick not kept for an edge)

        // Edge: the slack the server leaves (it checks a cap, not how you got there)
        public bool EdgePlace = true;        // place by hand, from the trolley and move store bricks at EdgePlaceInterval
        public float EdgePlaceInterval = 0.04f;
        public bool EdgeSift = true;         // report the whole batch while sifting: the server washes up to its cap
        public bool EdgeXp = true;           // ask for more XP while training: the server grants up to its cap
        public bool EdgeChisel = true;       // perfect blows without the charge, pry at the server's floor
        public bool EdgeBlow = true;         // blow (or fan) on every drying mold in range, not one (or the fan's count)
        public bool EdgeTea = true;          // brews go in at 100% quality, without the pour game
        public bool EdgeNoFaint = true;      // always tell the server you are busy: it never starts a faint
        public bool EdgeScoop = true;        // scoop margin 1.03 over the server's allowance instead of Mold.ScoopMargin

        // Clay and molds (where you stand)
        public bool Mold = true;
        public bool MoldScoop = true;
        public bool MoldPour = true;
        public bool MoldCollect = true;
        public bool MoldBlow = true;
        public float MoldScoopMargin = 1.15f; // safety factor on the server's scoop allowance

        // Crucible bellows by mouth
        public bool Crucible = true;
        public float CrucibleMargin = 0.04f; // hold the heat this far above white-hot

        // Overseer Whip metronome
        public bool Whip = true;
        public float WhipLead = 0.4f;        // crack when the crew's boost has this many seconds left

        // Pharaoh's Horn and Bastet
        public bool Horn = true;
        public bool Cat = true;
        public float CatLead = 0.5f;         // pet when the purr has this many seconds left

        // Trebuchet by hand
        public bool Trebuchet = false;
        public bool TrebuchetIgnoreHandMade = false;

        // Tea pour
        public bool Pour = true;

        // Heat
        public bool Heat = true;
        public float DrinkAt = 80f;
        public float RestAt = 92f;

        // Auto re-enter
        public bool ReEnter = true;

        // Overlay window
        public bool ShowOverlay = true;
        public bool Collapsed;
        public int UiTab;                   // which tab of switches the window shows
        public bool GuideCard = true;       // show the guide's next step as a card in the window
        public float UiScale = 1f;
        public float WindowX = 24f;
        public float WindowY = 24f;

        // Planner dashboard (browser, second monitor)
        public bool Planner = true;
        public int PlannerPort = 5280;
        public string PlannerGoal = "prestige";
        public string PlannerPlan = "";     // a plan picked on the dashboard to follow instead of the goal's pick
        public string DataDir;              // where Khepri may keep small files (measured rates)
        public string PlannerUrl;           // set while the dashboard is serving

        /// <summary>Called about once a second so Plugin can write changed values back to the config.</summary>
        public System.Action Persist = () => { };

        public Key UiKey = Key.F4;
        public Key UiHoldKey = Key.LeftAlt;   // hold to free the mouse, let go to return
        public Key MasterKey = Key.F5;
        public Key RunningKey = Key.F6;
        public Key WeightsKey = Key.F7;
        public Key OverlayKey = Key.F8;
        public Key SiftKey = Key.F9;
        public Key ScrubKey = Key.F10;
        public Key PourKey = Key.F11;
        public Key ScribeKey = Key.F3;
        public Key ChiselKey = Key.F2;
        public Key PlaceKey = Key.None;
    }
}
