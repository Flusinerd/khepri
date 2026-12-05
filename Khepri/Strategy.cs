using System;
using System.Collections.Generic;
using System.Linq;

namespace Khepri
{
    // ---------------------------------------------------------------- what the dashboard gets

    /// <summary>What the team can make right now, read off the machines standing in the world.</summary>
    internal sealed class Capability
    {
        public bool[] canMake = { true, false, false, false };  // plain, polished, glazed, golden
        public string[] blocker = new string[4];
        public long[] unlockAt = new long[4];                   // bricks placed from which each kind can be made (0 = already)
        public bool canCarve, canChisel;
        public long carveAt, chiselAt;
        public int presses, benches;
    }

    internal sealed class GuideStep
    {
        public string id, title, why, tag;
        public string state = "todo";       // done | todo | locked | lost
        public string kind = "do";          // buy | do | rule | prestige
        public long have, need;
        public long price = -1;
        public long at;                     // brick count that unlocks it (while locked)
    }

    internal sealed class GuidePhase
    {
        public string id, title, range, goal;
        public string state = "later";      // done | now | open | later
        public long from, to;
        public int done, total;
        public List<GuideStep> steps = new List<GuideStep>();
    }

    internal sealed class GuideAction
    {
        public string id, title, detail, tag;
        public string kind = "do";          // alert | unlock | build | swap | carve | crown | buy | fix | step
        public string tone = "info";        // gold | warn | danger | good | info
        public long have, need;
    }

    internal sealed class Pillar { public string title, text, tag, state; }

    /// <summary>The guide's texts are English: numbers in them are formatted the same on every machine.</summary>
    internal struct InvariantScope : IDisposable
    {
        private readonly System.Globalization.CultureInfo _old;
        private InvariantScope(System.Globalization.CultureInfo old) { _old = old; }

        public static InvariantScope Enter()
        {
            System.Globalization.CultureInfo old = System.Globalization.CultureInfo.CurrentCulture;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            return new InvariantScope(old);
        }

        public void Dispose()
        {
            if (_old != null) System.Globalization.CultureInfo.CurrentCulture = _old;
        }
    }

    internal sealed class Guide
    {
        public string goal, goalTitle, goalBlurb;
        public string stage, stageGoal;                 // where the run stands
        public string title, summary, planId;           // the plan the goal picks
        public string planGrade, planRank, planTier, planBlocker, planWaits;
        public long planTotal, nowTotal;
        public double planMinutes = -1, planTierMult = 1;
        public bool planRough;
        public double planBuildMinutes, planCarveMinutes;   // the plan's two clocks: making and laying, and carving beside it
        public bool pinned;                             // the plan was picked by hand on the dashboard, not by the goal
        public bool pinLost;                            // a picked plan is not on the list right now: the goal decides meanwhile
        public string goalPlanId, goalPlan;             // what the goal itself would follow
        public long goalPlanTotal;
        public double goalPlanMinutes = -1;
        public List<Pillar> pillars = new List<Pillar>();
        public List<GuideAction> next = new List<GuideAction>();
        public List<GuidePhase> phases = new List<GuidePhase>();
        public List<string> rules = new List<string>();
    }

    /// <summary>
    /// Turns the live snapshot and the prestige what-ifs into a strategy: the levers that decide the score, a
    /// roadmap whose steps tick themselves off from game state, and an ordered list of what to do next.
    /// Pure data in, pure data out. The order of the levers comes from the game's own scoring rules and a
    /// whole-run simulation: a golden outside is worth about seventeen plain rushes, frieze carvings on it
    /// nearly double that again, and each time tier moves the result by a fifth at most.
    /// </summary>
    internal static class Strategy
    {
        private static readonly string[] Kind = { "plain", "polished", "glazed", "golden" };

        /// <summary>Brick counts that unlock things, for blueprints the shop still hides.</summary>
        private static readonly Dictionary<string, long> UnlockAt = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            ["MoldRack"] = 60, ["BrickCrate"] = 150, ["StoneRamp"] = 150, ["Trolley"] = 250, ["WaterJar"] = 250,
            ["PolishingStone"] = 300, ["MasonsChisel"] = 300, ["ShabtiShrine"] = 400, ["ClayHopper"] = 400, ["Storehouse"] = 500,
            ["Monument_Obelisk"] = 500, ["MudWheel"] = 1500, ["PolishingWheel"] = 1500, ["ScribesBench"] = 1500,
            ["HandCrank"] = 2500, ["GlazeKiln"] = 2601, ["Treadwheel"] = 2800, ["PigeonLoft"] = 3000, ["WaterWheel"] = 3500,
            ["PotBellows"] = 3600, ["SiftingTray"] = 5002, ["GoldCrucible"] = 5002, ["GoldCoffer"] = 5002,
            ["PrintingPress"] = 6000, ["GoldCradle"] = 9236,
        };

        internal static readonly string[] Goals = { "prestige", "tier", "rank", "speed" };

        internal static string TitleOf(string goal)
        {
            switch (goal)
            {
                case "speed": return "Fastest finish";
                case "rank": return "Best rank, least work";
                case "tier": return "Keep the time bonus";
                default: return "Max prestige";
            }
        }

        private static string BlurbOf(string goal)
        {
            switch (goal)
            {
                case "speed": return "The shortest way to the capstone, whatever it scores.";
                case "rank": return "The least work that still reaches the best grade this pyramid can get.";
                case "tier": return "The richest pyramid that still crowns inside the time tier you are in.";
                default: return "The highest prestige score this pyramid can still reach, however long it takes.";
            }
        }

        // ---------------------------------------------------------------- capabilities

        public static Capability Capabilities(Snapshot s)
        {
            using (InvariantScope.Enter()) return CapabilitiesCore(s);
        }

        private static Capability CapabilitiesCore(Snapshot s)
        {
            var c = new Capability();
            bool Has(string id) => Item(s, id)?.count > 0;
            bool polish = Has("PolishingStone") || Has("PolishingWheel") || s.refiners.Any(r => r.output == "Polished");
            bool glaze = Has("GlazeKiln") || s.refiners.Any(r => r.output == "Glazed");
            bool gold = Has("GoldCrucible");
            c.canMake[1] = polish;
            c.canMake[2] = glaze && polish;
            c.canMake[3] = gold;
            c.unlockAt[1] = polish ? 0 : At(s, "PolishingStone");
            c.unlockAt[2] = c.canMake[2] ? 0 : Math.Max(c.unlockAt[1], glaze ? 0 : At(s, "GlazeKiln"));
            c.unlockAt[3] = gold ? 0 : At(s, "GoldCrucible");
            c.blocker[1] = polish ? null : Need(s, "PolishingStone", "a Polishing Stone");
            c.blocker[2] = c.canMake[2] ? null : glaze ? c.blocker[1] : Need(s, "GlazeKiln", "a Glaze Kiln");
            c.blocker[3] = gold ? null : Need(s, "GoldCrucible", "a Gold Crucible, a Sifting Tray and a Gold Coffer");
            c.benches = Item(s, "ScribesBench")?.count ?? 0;
            c.presses = Item(s, "PrintingPress")?.count ?? 0;
            c.canCarve = c.benches + c.presses > 0;
            c.carveAt = c.canCarve ? 0 : At(s, "ScribesBench");
            ItemInfo chisel = Item(s, "MasonsChisel");
            c.canChisel = chisel != null && (chisel.count > 0 || chisel.lockState == "None");
            c.chiselAt = c.canChisel ? 0 : At(s, "MasonsChisel");
            return c;
        }

        /// <summary>The brick count from which an item can be bought: the count placed now if it already can.</summary>
        private static long At(Snapshot s, string id)
        {
            ItemInfo it = Item(s, id);
            if (it != null) return it.lockState != "None" && it.needBricks > s.placed ? it.needBricks : s.placed;
            return UnlockAt.TryGetValue(id, out long u) && u > s.placed ? u : s.placed;
        }

        private static string Need(Snapshot s, string id, string what)
        {
            ItemInfo it = Item(s, id);
            long at = At(s, id);
            if (at > s.placed) return $"Needs {what}: unlocks at {at:N0} bricks ({at - s.placed:N0} to go)";
            return "Buy " + what + (it != null && it.price > 0 ? $" ({it.price:N0} coins)" : "");
        }

        private static ItemInfo Item(Snapshot s, string id)
        {
            foreach (ItemInfo it in s.items) if (string.Equals(it.id, id, StringComparison.OrdinalIgnoreCase)) return it;
            return null;
        }

        // ---------------------------------------------------------------- the guide

        public static Guide Make(Snapshot s, string goal)
        {
            using (InvariantScope.Enter()) return MakeCore(s, goal);
        }

        private static Guide MakeCore(Snapshot s, string goal)
        {
            if (Array.IndexOf(Goals, goal) < 0) goal = Goals[0];
            var g = new Guide { goal = goal, goalTitle = TitleOf(goal), goalBlurb = BlurbOf(goal) };
            if (!s.ok)
            {
                g.title = "Waiting for the world";
                g.summary = s.why;
                return g;
            }
            PrestigeView pv = s.prestige != null && s.prestige.ready ? s.prestige : null;
            Scenario best = pv?.scenarios.FirstOrDefault(x => x.best);

            Phases(s, pv, g);
            GuidePhase stage = g.phases.FirstOrDefault(p => p.state == "now") ?? g.phases.LastOrDefault(p => p.state != "later");
            if (stage != null) { g.stage = stage.title; g.stageGoal = stage.goal; }
            Pillars(s, pv, g);
            Rules(pv, g);
            Headline(s, pv, best, g);
            Next(s, pv, best, g);
            return g;
        }

        private static void Headline(Snapshot s, PrestigeView pv, Scenario best, Guide g)
        {
            if (s.phase != "Building")
            {
                g.title = "The pyramid is crowned";
                g.summary = pv != null ? $"Final prestige {pv.total:N0}: {pv.rank}, grade {pv.grade}." : "The ending is running.";
                return;
            }
            if (best == null)
            {
                g.title = g.stage ?? "Reading the pyramid";
                g.summary = (g.stageGoal != null ? g.stageGoal + " " : "") + (s.prestige?.why ?? "Scoring the pyramid…");
                return;
            }
            g.planId = best.id;
            g.title = best.title;
            g.planTotal = best.total;
            g.nowTotal = pv.total;
            g.planGrade = best.grade;
            g.planRank = best.rank;
            g.planMinutes = best.minutes;
            g.planRough = best.roughTime;
            g.planTier = best.tier;
            g.planTierMult = best.tierMult;
            g.planBlocker = best.blocker;
            g.planWaits = best.waits;
            g.planBuildMinutes = best.buildMinutes;
            g.planCarveMinutes = best.carveMinutes;
            Scenario wish = pv.scenarios.FirstOrDefault(x => x.goalPick);
            if (wish != null) { g.goalPlanId = wish.id; g.goalPlan = wish.title; g.goalPlanTotal = wish.total; g.goalPlanMinutes = wish.minutes; }
            g.pinLost = pv.pinMissing;
            if (pv.pin != null)
            {
                g.pinned = true;
                string versus;
                if (wish == null || wish.id == best.id) versus = $"It is also what \"{g.goalTitle}\" picks.";
                else
                {
                    long gap = wish.total - best.total;
                    double spare = wish.minutes - best.minutes;
                    string score = gap == 0 ? "the same score" : (gap > 0 ? "+" : "-") + Short(Math.Abs(gap));
                    string time = Math.Abs(spare) < 1 ? "in the same time" : Planner.Dur(Math.Abs(spare) * 60) + (spare > 0 ? " longer" : " sooner");
                    versus = $"\"{g.goalTitle}\" would follow \"{wish.title}\" instead: {score}, {time}.";
                }
                g.summary = $"Your pick: about {best.total:N0}, grade {best.grade} ({best.rank}). {best.blurb} {versus}";
                return;
            }
            switch (g.goal)
            {
                case "speed": g.summary = $"{best.blurb} It crowns at about {best.total:N0}, grade {best.grade}."; break;
                case "rank": g.summary = $"The least work that still makes grade {best.grade} ({best.rank}): about {best.total:N0}. {best.blurb}"; break;
                case "tier": g.summary = $"The most this pyramid can score while it still crowns in {best.tier} (x{best.tierMult:0.##}): about {best.total:N0}, grade {best.grade}. {best.blurb}"; break;
                default: g.summary = $"The most this pyramid can still score: about {best.total:N0}, grade {best.grade} ({best.rank}). {best.blurb}"; break;
            }
        }

        // ---------------------------------------------------------------- the levers, in order of weight

        private static void Pillars(Snapshot s, PrestigeView pv, Guide g)
        {
            RulesView r = pv?.rules;
            long outside = pv?.outside ?? 2601, cells = Math.Max(1, s.totalCells);
            double skin = r?.skinMult ?? 2, mirror = r?.mirrorMult ?? 1.1, tip = r?.tipMult ?? 1.15, frieze = r?.friezeFactor ?? 1.5;
            long gold = r?.kindPoints?.ElementAtOrDefault(3) ?? 300, plain = r?.kindPoints?.ElementAtOrDefault(0) ?? 10;
            long perQ = r?.galleryPerQuality ?? 3, carvedRing = r?.carvedRingPerCell ?? 120, ringGold = r?.ringPerCell?.ElementAtOrDefault(2) ?? 160;
            int tipLayers = r?.tipLayers ?? 5;
            Objective Obj(string id) => pv?.objectives.FirstOrDefault(o => o.id == id);

            g.pillars.Add(new Pillar
            {
                title = "The outside decides it",
                text = $"Only {outside:N0} of {cells:N0} bricks sit on a layer's outer edge, and they carry the score. All of them golden is Golden Skin: x{skin:0.##} on everything, plus {ringGold} a brick per golden ring. One plain brick out there also costs Mirror Finish (x{mirror:0.##}). In a whole-run simulation a golden shell around plain bricks scored about 17 times a plain rush for a third more time.",
                tag = pv != null ? $"{pv.outsideGold:N0} / {outside:N0} gold" : null,
                state = Obj("golden_skin")?.state ?? "locked",
            });
            long carvedRings = pv?.shell.Where(l => l.index < pv.layers - 1).Sum(l => (long)l.ringFrieze) ?? 0;
            g.pillars.Add(new Pillar
            {
                title = "Carve the edge",
                text = $"Every carved brick pays {perQ} x its quality, wherever it sits; a ring carved all the way round pays another {carvedRing} a brick, x{frieze:0.#} when they are all friezes. Friezes on a golden shell nearly doubled its score in the simulation for about 5% more time: the best hour you can spend.",
                tag = pv != null ? $"{carvedRings:N0} / {Math.Max(0, outside - 1):N0} friezes" : null,
                state = pv == null || !pv.canCarve ? "locked" : Obj("carved_rings")?.state ?? "open",
            });
            Objective hand = Obj("work_handmade");
            g.pillars.Add(new Pillar
            {
                title = "Lay bricks by hand or trolley",
                text = "At least 90% of all bricks placed by players (hands or the Royal Trolley) is Hand-Made: x1.15. Shabti may dig, haul, polish, stoke and sift, but bricks laid by a Build post, pigeons or a trebuchet come out of the other 10%.",
                tag = pv != null && pv.sources != null && pv.sources.Sum() > 0 ? $"{pv.handShare * 100:0.#}% by hand" : null,
                state = hand?.state ?? "open",
            });
            g.pillars.Add(new Pillar
            {
                title = "Inside: gild or carve what the clock allows",
                text = $"A golden brick scores {gold} against {plain} for plain, and a quality-100 carving adds {perQ * 100} to any brick. The top {tipLayers} layers in solid gold are the Golden Tip (x{tip:0.##}). Inside bricks are 89% of the pyramid, so this is where the hours go: the plan table shows what each step buys.",
                tag = pv != null ? $"{pv.carved:N0} carved" : null,
                state = "open",
            });
            Objective time = Obj("time");
            g.pillars.Add(new Pillar
            {
                title = "Time is a modifier, not the goal",
                text = "Crowning fast multiplies the score by 1.5 / 1.25 / 1.0 / 0.9. Each step down costs a fifth at most, far less than the golden shell is worth, and the last step never gets worse. The clock is active hours x the square root of (players online at the crowning / 4): fewer players online when the capstone goes on means a better tier.",
                tag = pv != null && pv.tier != null ? $"x{pv.tierMult:0.##} now" : null,
                state = time?.state ?? "open",
            });
        }

        private static void Rules(PrestigeView pv, Guide g)
        {
            g.rules.Add("Fill each layer from the inside out. The edge goes on last, with the best bricks you have.");
            g.rules.Add("Once you can polish (300 bricks), never put a plain brick on an edge.");
            g.rules.Add("Carve a brick before it is placed. Quality 100 triples its coins and adds 300 prestige.");
            g.rules.Add("Gild glazed bricks: 12 gold chips instead of 20 for a mud brick (9 against 15 when the crucible is white-hot).");
            g.rules.Add("Chiselling is free, but the brick is lost and its refill pays no coins. At most 64 holes at once, and a hole below blocks the last brick of the layer in work.");
            g.rules.Add("Keep one golden brick for the capstone. Only a player can place it.");
        }

        // ---------------------------------------------------------------- roadmap

        private static void Phases(Snapshot s, PrestigeView pv, Guide g)
        {
            int placed = s.placed;
            long layer1 = s.layers.Count > 0 ? s.layers[0].cells : 2601;
            long layer2 = layer1 + (s.layers.Count > 1 ? s.layers[1].cells : 2401);
            ShellLayer Ring(int l) => pv != null && pv.shell.Count > l ? pv.shell[l] : null;

            // ---- 1
            var p = new GuidePhase { id = "start", title = "Get the line running", from = 0, to = 300, range = "0 – 300 bricks", goal = "Clay into molds, bricks onto the pyramid. Coins are scarce: buy capacity where the line stalls, train Strength and Speed while bricks dry." };
            p.steps.Add(Count("molds", "Four or more mold cavities drying", "A bare mold makes 2.4 bricks a minute. Below four cavities drying is the limit, above it your legs are.", s.molds.cavities, 4));
            p.steps.Add(Upgrade(s, "ClayBucket", "Clay Bucket", "A 3 kg pot fills five cavities a trip instead of one and a half.", 1));
            p.steps.Add(Buy(s, "MoldRack", "Two Mold Racks", "Four cavities each for a little more than a single mold.", 2));
            p.steps.Add(Upgrade(s, "LongArms", "Long Arms", "Place from 10 m instead of 6: fewer steps on the pyramid.", 1));
            p.steps.Add(Buy(s, "BrickCrate", "Brick Crate", "Empties every ready mold within 2.2 m on its own and holds 40 bricks.", 1));
            p.steps.Add(Buy(s, "Trolley", "Royal Trolley", "30 bricks a trip, and what it lays still counts as hand-made.", 1));
            p.steps.Add(Count("strength", "Strength level 5", "Each level is one more brick in your arms (3 at level 0). Khepri's bench bot trains it while molds dry.", s.strengthLv, 5));
            p.steps.Add(Buy(s, "WaterJar", "Water Jar by the molds", "Heat starts at 150 bricks. A sip takes 30 off the meter; fainting costs far more.", 1));
            g.phases.Add(p);

            // ---- 2
            p = new GuidePhase { id = "polish", title = "Polish and automate", from = 300, to = layer1, range = $"300 – {layer1:N0} bricks (layer 1)", goal = "Every brick polished from here (2x coins, 2.5x points) and no plain brick on an edge. Start the automation that carries the rest of the run." };
            GuideStep stone = Buy(s, "PolishingStone", "Polishing Stone", "Plain to polished. Khepri's scrub bot with Turbo does a brick every 0.35 s; a Shabti on the stone does one every 3 s.", 1);
            if (stone.state != "done" && Item(s, "PolishingWheel")?.count > 0) { stone.state = "done"; stone.have = 1; }
            p.steps.Add(stone);
            p.steps.Add(Chisel(s));
            ShellLayer r1 = Ring(0);
            if (r1 != null) p.steps.Add(Edge("edge1", "Layer 1 edge: no plain brick", r1, 1, pv));
            p.steps.Add(Count("shabti", "Three Shabti at work", "The Shabti market opens at 400 bricks. Posts for mud and hauling run the line without you; keep the Build job for yourself (see Hand-Made).", s.shabti, 3, placed < 400 ? 400 : 0));
            p.steps.Add(Role(s, "Monument", "A monument", "A team-wide blessing once it is filled with bricks; the better the bricks inside, the stronger it gets (golden: up to 11x).", 1, 500));
            p.steps.Add(Buy(s, "MudWheel", "Nile Mud Wheel", "25 bricks of clay a minute with nobody on it, 100 with a runner.", 1));
            p.steps.Add(Buy(s, "ScribesBench", "Scribe's Bench", "Carvings: up to 3x coins per brick and 3 prestige per quality point. Khepri's scribe bot draws them at 100%.", 1));
            g.phases.Add(p);

            // ---- 3
            p = new GuidePhase { id = "glaze", title = "Glaze and power", from = layer1, to = layer2, range = $"{layer1:N0} – {layer2:N0} bricks (layer 2)", goal = "Glazed bricks pay 5x and bank the coins for the gold line, which opens the moment layer 2 is complete." };
            p.steps.Add(Buy(s, "GlazeKiln", "Two Glaze Kilns", "Polished to glazed, 20 a minute each without power: the slowest stage of the line, so double it.", 2));
            p.steps.Add(Role(s, "Power", "A power source", "A Water Wheel turns wheels, presses and cradles with nobody on it; a Treadwheel trains Speed while it drives.", 1, 2500));
            p.steps.Add(Buy(s, "PolishingWheel", "Polishing Wheel", "Polishes without a player once it has power or a Shabti.", 1));
            ShellLayer r2 = Ring(1);
            if (r2 != null) p.steps.Add(Edge("edge2", "Layer 2 edge: no plain brick", r2, 1, pv));
            ItemInfo crucible = Item(s, "GoldCrucible");
            if (crucible == null || crucible.count == 0)
                p.steps.Add(Count("goldfund", "1,900 coins banked for the gold line", "Crucible 1,500, Sifting Tray 250, Gold Coffer 150: buy all three the moment layer 2 is done.", Math.Min(s.coins, 1900), 1900));
            g.phases.Add(p);

            // ---- 4
            p = new GuidePhase { id = "gold", title = "Gold", from = layer2, to = s.totalCells, range = $"from {layer2:N0} bricks", goal = "Gold on every edge from here, and as far inside as the clock allows. Automate washing and carving so you are free to lay bricks." };
            p.steps.Add(GoldLine(s));
            p.steps.Add(Buy(s, "PrintingPress", "Printing Press", "Carves a brick every 10 s on a shaft (5 s at 32 rpm), quality 85 to 100, nobody needed.", 1));
            p.steps.Add(Buy(s, "GoldCradle", "Gold Cradle", "Washes gold with two Shabti or a shaft instead of a player on the tray.", 1));
            p.steps.Add(Buy(s, "PotBellows", "Pot Bellows", "Keeps the crucible white-hot: a quarter fewer chips per golden brick.", 1));
            if (pv != null)
            {
                int cur = Math.Min(pv.shell.Count - 1, Math.Max(0, pv.currentLayer));
                ShellLayer rc = pv.shell[cur];
                if (cur >= 2 && rc.index < pv.layers - 1) p.steps.Add(Edge("edgecur", $"Layer {cur + 1} edge: gold only", rc, 3, pv));
            }
            g.phases.Add(p);

            // ---- 5
            p = new GuidePhase { id = "crown", title = "Shell and crown", from = layer2, to = s.totalCells, range = "the prestige checklist", goal = "What the score is made of. Each line ticks itself off from the pyramid as it stands." };
            if (pv != null)
            {
                foreach (string id in new[] { "golden_skin", "mirror", "carved_rings", "golden_tip", "gilded_cap", "work_handmade", "time" })
                {
                    Objective o = pv.objectives.FirstOrDefault(x => x.id == id);
                    if (o == null) continue;
                    bool share = id == "work_handmade";            // counted in tenths of a percent: shown as a share, not a count
                    string worth = o.mult > 1.0001 ? $"x{o.mult:0.##}" : o.gain > 0 ? "+" + Short(o.gain) : null;
                    p.steps.Add(new GuideStep
                    {
                        id = o.id, title = id == "time" ? $"Time: {o.title}" : o.title, why = o.why, kind = "prestige",
                        have = share ? 0 : o.have, need = id == "time" || share ? 0 : o.need,
                        state = o.state == "done" ? "done" : o.state == "locked" ? "locked" : o.state == "lost" ? "lost" : "todo",
                        tag = share ? $"{o.have / 10.0:0.#}% by hand" + (worth != null ? " · " + worth : "") : worth,
                    });
                }
                if (pv.holes > 0)
                    p.steps.Add(new GuideStep { id = "holes", title = "No chiselled holes left", why = "A hole in a finished layer blocks the last brick of the layer in work.", kind = "prestige", have = 0, need = pv.holes, state = "todo" });
            }
            g.phases.Add(p);

            foreach (GuidePhase ph in g.phases)
            {
                ph.total = ph.steps.Count;
                ph.done = ph.steps.Count(x => x.state == "done");
                bool all = ph.total > 0 && ph.done == ph.total;
                if (ph.id == "crown") ph.state = s.phase != "Building" ? "done" : pv != null && (pv.canMake[3] || pv.outsideGold > 0) ? "now" : placed >= 300 ? "open" : "later";
                else if (placed >= ph.to) ph.state = all ? "done" : "open";
                else if (placed >= ph.from) ph.state = "now";
                else ph.state = "later";
            }
            // the gold phase and the checklist run side by side: the one with open purchases leads
            GuidePhase goldPhase = g.phases[3], crown = g.phases[4];
            if (goldPhase.state == "now" && crown.state == "now" && goldPhase.done == goldPhase.total) goldPhase.state = "done";
        }

        private static GuideStep Count(string id, string title, string why, long have, long need, long at = 0) =>
            new GuideStep { id = id, title = title, why = why, have = Math.Min(have, need), need = need, at = at, state = have >= need ? "done" : at > 0 ? "locked" : "todo" };

        private static GuideStep Buy(Snapshot s, string id, string title, string why, int want)
        {
            ItemInfo it = Item(s, id);
            var st = new GuideStep { id = id, title = title, why = why, kind = "buy", need = want, have = Math.Min(want, it?.count ?? 0), price = it?.price ?? -1 };
            if (st.have >= want) st.state = "done";
            else if (it == null) { st.state = "locked"; st.at = UnlockAt.TryGetValue(id, out long u) ? u : 0; }
            else if (it.lockState != "None" && it.needBricks > s.placed) { st.state = "locked"; st.at = it.needBricks; }
            return st;
        }

        private static GuideStep Upgrade(Snapshot s, string id, string title, string why, int level)
        {
            ItemInfo it = Item(s, id) ?? s.items.FirstOrDefault(x => x.upgrade && string.Equals(x.upType, id, StringComparison.OrdinalIgnoreCase));
            var st = new GuideStep { id = id, title = title, why = why, kind = "buy", need = level, have = Math.Min(level, it?.level ?? 0), price = it?.price ?? -1 };
            if (st.have >= level) st.state = "done";
            else if (it != null && it.lockState != "None" && it.needBricks > s.placed) { st.state = "locked"; st.at = it.needBricks; }
            return st;
        }

        private static GuideStep Role(Snapshot s, string role, string title, string why, int want, long at)
        {
            s.roles.TryGetValue(role, out int have);
            return new GuideStep { id = "role_" + role, title = title, why = why, kind = "buy", need = want, have = Math.Min(want, have), at = s.placed < at ? at : 0, state = have >= want ? "done" : s.placed < at ? "locked" : "todo" };
        }

        private static GuideStep Chisel(Snapshot s)
        {
            ItemInfo it = Item(s, "MasonsChisel");
            bool have = it != null && it.count > 0;
            var st = new GuideStep { id = "MasonsChisel", title = "Mason's Chisel", why = "Takes a placed brick back out, for free, so an edge can be upgraded later. Khepri's chisel bot does the hammering.", kind = "buy", need = 1, have = have ? 1 : 0, price = it?.price ?? -1 };
            if (have) st.state = "done";
            else if (it == null || (it.lockState != "None" && it.needBricks > s.placed)) { st.state = "locked"; st.at = it != null && it.needBricks > 0 ? it.needBricks : 300; }
            return st;
        }

        private static GuideStep GoldLine(Snapshot s)
        {
            string[] ids = { "SiftingTray", "GoldCrucible", "GoldCoffer" };
            int have = ids.Count(id => Item(s, id)?.count > 0);
            long price = ids.Select(id => Item(s, id)).Where(it => it != null && it.count == 0 && it.price > 0).Sum(it => it.price);
            var st = new GuideStep { id = "goldline", title = "Sifting Tray, Gold Crucible, Gold Coffer", why = "Wash clay for gold chips and pour them over bricks: golden pays 30x. Khepri's sift and heat bots run both seats.", kind = "buy", need = 3, have = have, price = have < 3 && price > 0 ? price : -1 };
            ItemInfo cr = Item(s, "GoldCrucible");
            if (have >= 3) st.state = "done";
            else if (cr == null || (cr.lockState != "None" && cr.needBricks > s.placed)) { st.state = "locked"; st.at = cr != null && cr.needBricks > 0 ? cr.needBricks : 5002; }
            return st;
        }

        /// <summary>An edge that has to be at least <paramref name="min"/> all the way round.</summary>
        private static GuideStep Edge(string id, string title, ShellLayer l, int min, PrestigeView pv)
        {
            long ok = 0, bad = 0;
            for (int k = 0; k < 4; k++) { if (k >= min) ok += l.ring[k + 1]; else bad += l.ring[k + 1]; }
            var st = new GuideStep { id = id, title = title, kind = "rule", have = ok, need = l.ringCells };
            st.state = ok >= l.ringCells ? "done" : "todo";
            string what = min >= 3 ? "golden" : "polished or better";
            st.why = bad > 0
                ? $"{bad:N0} of its {l.ringCells} edge bricks are below {what}. Chisel them out and refill; the layer keeps its place."
                : l.ring[0] > 0 ? $"{l.ring[0]:N0} edge cells still empty: only {what} bricks go there."
                : $"All {l.ringCells} edge bricks are {what}.";
            return st;
        }

        // ---------------------------------------------------------------- what to do next

        private static void Next(Snapshot s, PrestigeView pv, Scenario best, Guide g)
        {
            List<GuideAction> a = g.next;
            Plan plan = s.plan;
            if (s.phase != "Building")
            {
                a.Add(new GuideAction { id = "ended", kind = "crown", tone = "good", title = "The pyramid is crowned", detail = "Nothing left to build. Start a new world to go again: Khepri keeps the rates it measured." });
                return;
            }
            int remaining = Math.Max(0, s.totalCells - s.placed);

            // ---- things that cost score if they are left alone
            if (pv != null)
            {
                if (pv.holes > 0)
                    a.Add(new GuideAction { id = "holes", kind = "alert", tone = "danger", title = $"Refill {pv.holes:N0} chiselled hole{(pv.holes == 1 ? "" : "s")}", detail = "A layer below the one in work has empty cells. The last brick of the current layer stays blocked until they are filled.", need = pv.holes });
                Objective hand = pv.objectives.FirstOrDefault(o => o.id == "work_handmade");
                if (hand != null && pv.handRoom >= 0 && remaining > 0)
                {
                    if (hand.state == "done" && pv.handRoom < remaining && (pv.pigeonShare + pv.shabtiShare + pv.siegeShare) > 0.02)
                        a.Add(new GuideAction { id = "hand", kind = "alert", tone = "warn", title = $"Hand-Made: machines may lay {pv.handRoom:N0} more bricks", detail = $"{pv.handShare * 100:0.#}% of the pyramid was laid by hand or trolley; x{hand.mult:0.##} needs 90% at the crowning. Of the {remaining:N0} bricks left, pigeons, Shabti builders and trebuchets may place at most {pv.handRoom:N0}.", tag = $"x{hand.mult:0.##}" });
                    else if (hand.state != "done" && pv.handRoom > 0)
                        a.Add(new GuideAction { id = "hand", kind = "alert", tone = "warn", title = "Lay the rest by hand or trolley", detail = $"Only {pv.handShare * 100:0.#}% was laid by players so far. Hand-Made (x{hand.mult:0.##}) is still reachable if machines place no more than {pv.handRoom:N0} of the {remaining:N0} bricks left.", tag = $"x{hand.mult:0.##}" });
                }
            }

            // ---- the line: where it stalls and what to buy. First of all when nothing makes bricks yet.
            void Line()
            {
                if (plan == null) return;
                if (plan.bottleneck != null && plan.bottleneck != "Balanced" && plan.bottleneck != "Ending")
                    a.Add(new GuideAction { id = "bottleneck", kind = "fix", tone = "warn", title = "Line stalls at: " + plan.bottleneck.ToLowerInvariant(), detail = plan.bottleneckDetail });
                Rec buy = plan.buy.FirstOrDefault(r => r.affordIn == 0) ?? plan.buy.FirstOrDefault();
                if (buy != null)
                    a.Add(new GuideAction
                    {
                        id = "buy", kind = "buy", tone = "info",
                        title = (buy.affordIn == 0 ? "Buy " : "Save for ") + buy.name,
                        detail = char.ToUpperInvariant(buy.reason[0]) + buy.reason.Substring(1) + "." + (buy.affordIn > 0 ? $" Affordable in about {Planner.Dur(buy.affordIn)}." : ""),
                        tag = $"{buy.price:N0} coins",
                    });
            }
            bool dead = plan != null && (plan.bottleneck == "No molds" || (s.molds != null && s.molds.total == 0));
            if (dead) Line();

            // ---- the plan
            if (best != null)
            {
                if (best.blocker != null)
                    a.Add(new GuideAction { id = "unlock", kind = "unlock", tone = "warn", title = best.blocker, detail = $"The plan \"{best.title}\" needs it from here on." });

                List<LayerJob> jobs = best.jobs ?? new List<LayerJob>();
                LayerJob cur = jobs.FirstOrDefault(j => j.ringNew > 0 || j.inner.Sum() > 0);
                if (cur != null)
                {
                    bool capLayer = cur.layer == pv.layers - 1;
                    string final = Kind[Math.Min(3, cur.ringKind)], first = Kind[Math.Min(3, Math.Max(0, cur.ringNow))];
                    string plural = cur.ringNew == 1 ? "" : "s";
                    string insideText = cur.inner.Sum() > 0 ? "Inside: " + Mix(cur.inner) + "." : "The inside is full.";
                    string edgeText;
                    if (cur.ringNew == 0) edgeText = " The edge is complete.";
                    else if (cur.ringNow >= cur.ringKind) edgeText = $" Edge: {cur.ringNew:N0} {final} brick{plural}{(cur.ringCarve > 0 && pv.canCarve ? ", each with a frieze carving" : "")}, nothing else.";
                    else if (cur.ringLater > 0) edgeText = $" Edge: {cur.ringNew:N0} {first} brick{plural} for now, the best you can make by then. They are swapped for {final} later.";
                    else edgeText = $" Edge: {cur.ringNew:N0} {first} brick{plural}.";
                    LayerInfo li = s.layers.Count > cur.layer ? s.layers[cur.layer] : null;
                    a.Add(new GuideAction
                    {
                        id = "layer", kind = "build", tone = "gold",
                        title = capLayer ? "Place the capstone" : $"Layer {cur.layer + 1}: inside first, edge last",
                        detail = capLayer ? $"One {final} brick, by hand." + (pv.crew > 1 && best.soloTotal > best.total ? " See the note on crowning alone first." : "") : insideText + edgeText,
                        have = li?.filled ?? 0, need = li?.cells ?? 0,
                    });
                }

                List<LayerJob> swaps = jobs.Where(j => j.ringSwap > 0).OrderBy(j => j.ringSwap).ToList();
                if (swaps.Count > 0)
                {
                    long total = swaps.Sum(j => (long)j.ringSwap);
                    LayerJob first = swaps[0];
                    string order = string.Join(", ", swaps.Take(6).Select(j => $"layer {j.layer + 1} ({j.ringSwap})")) + (swaps.Count > 6 ? ", …" : "");
                    Objective skin = pv.objectives.FirstOrDefault(o => o.id == "golden_skin");
                    string kind = Kind[Math.Min(3, first.ringKind)];
                    int recut = first.ringRecut, upgrade = first.ringSwap - recut;
                    string what = recut == 0 ? $"They are below {kind}."
                        : upgrade == 0 ? $"They are {kind} already but carry no frieze."
                        : $"{upgrade:N0} are below {kind}, {recut:N0} are {kind} but carry no frieze.";
                    a.Add(new GuideAction
                    {
                        id = "swap", kind = "swap", tone = "gold",
                        title = $"Swap {first.ringSwap:N0} edge brick{(first.ringSwap == 1 ? "" : "s")} on layer {first.layer + 1} for {kind}{(first.ringCarve > 0 ? " frieze bricks" : "")}",
                        detail = $"{what} Chisel them out and refill, at most 64 holes at a time. {total:N0} swaps in all, about {Planner.Dur(total * pv.chiselSeconds)} of chiselling. Closest to a finished ring first: {order}.",
                        tag = skin != null && skin.gain > 0 && best.id != "asnow" && best.id != "fast" ? "+" + Short(skin.gain) : null,
                        need = total,
                    });
                }
                long later = jobs.Sum(j => (long)j.ringLater);
                if (later > 0)
                    a.Add(new GuideAction
                    {
                        id = "later", kind = "swap", tone = "info",
                        title = $"Later: {later:N0} edge bricks get swapped",
                        detail = (best.waits != null ? best.waits + ". " : "") + "Until then every edge takes the best brick you can make. Once the plan's brick can be made they are chiselled out and replaced: nothing to do yet.",
                    });

                if (best.carve > 0 && pv.canCarve)
                {
                    // Carving runs beside the line. It only costs time when it is the slower of the two: then say
                    // what would bring it level.
                    double per = Math.Max(0.1, pv.carvePerMin);
                    string assumed = pv.carveMeasured ? "" : " (assumed: none measured yet)";
                    bool slow = best.buildMinutes > 1 && best.carveMinutes > best.buildMinutes * 1.05;
                    string pace;
                    if (slow)
                    {
                        double want = best.carve / best.buildMinutes;
                        int presses = Math.Max(1, (int)Math.Ceiling((want - per) / 12.0));
                        pace = $"Carving is the slow part of this plan: the bricks take {Planner.Dur(best.buildMinutes * 60)} to make and lay, the carvings {Planner.Dur(best.carveMinutes * 60)} at {per:0.#} a minute{assumed}. {want:0.#} a minute keeps pace: {presses} more Printing Press{(presses == 1 ? "" : "es")} at 32 rpm (12 a minute each). A player with the scribe bot on a bench adds about 6.";
                    }
                    else
                        pace = $"At {per:0.#} carvings a minute{assumed} that is {Planner.Dur(best.carve / per * 60)} of carving" + (best.buildMinutes > 1 ? $", inside the {Planner.Dur(best.buildMinutes * 60)} the bricks take: the carving keeps pace." : ".") + " Each Printing Press adds 6 a minute on a shaft (12 at 32 rpm), a player with the scribe bot on a bench about 6.";
                    a.Add(new GuideAction
                    {
                        id = "carve", kind = "carve", tone = slow ? "warn" : "gold",
                        title = $"Carve {best.carve:N0} bricks before they are placed",
                        detail = (jobs.Any(j => j.ringCarve > 0) ? "Every edge brick of the plan carries a frieze pattern. " : "") + pace,
                        tag = slow ? "costs " + Planner.Dur((best.carveMinutes - best.buildMinutes) * 60) : null,
                        need = best.carve,
                    });
                }

                if (pv.crew > 1 && best.soloTotal > best.total * 1.01)
                    a.Add(new GuideAction
                    {
                        id = "solo", kind = "crown", tone = "info",
                        title = "Crown with one player online",
                        detail = $"The time multiplier counts the players connected when the capstone is placed. With {pv.crew} online this plan ends in {best.tier} (x{best.tierMult:0.##}); alone it ends in {best.soloTier} (x{best.soloTierMult:0.##}).",
                        tag = "+" + Short(best.soloTotal - best.total),
                    });

                LayerJob cap = jobs.FirstOrDefault(j => j.layer == pv.layers - 1);
                if (cap != null && cap.ringKind == 3 && pv.currentLayer >= pv.layers - 4 && pv.currentLayer < pv.layers - 1)
                    a.Add(new GuideAction { id = "cap", kind = "crown", tone = "info", title = "Set one golden brick aside for the capstone", detail = "The Gilded Cap needs a golden brick placed by a player. It is also part of the Golden Tip and the Golden Skin." });
            }

            if (!dead) Line();

            // ---- open roadmap steps of the stage the run is in (and what was skipped before it)
            int room = Math.Max(1, 7 - a.Count);
            foreach (GuidePhase ph in g.phases)
            {
                if (ph.id == "crown" || (ph.state != "now" && ph.state != "open")) continue;
                foreach (GuideStep st in ph.steps)
                {
                    if (room <= 0) break;
                    if (st.state != "todo" || st.kind == "rule") continue;
                    if (a.Any(x => x.kind == "buy" && x.title.IndexOf(st.title, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    a.Add(new GuideAction
                    {
                        id = "step_" + st.id, kind = "step", tone = "info", title = st.title, detail = st.why,
                        tag = st.price > 0 ? $"{st.price:N0} coins" : null, have = st.have, need = st.need,
                    });
                    room--;
                }
            }
        }

        private static string Mix(int[] inner)
        {
            var parts = new List<string>();
            for (int k = 0; k < 4; k++) if (inner[k] > 0) parts.Add($"{inner[k]:N0} {Kind[k]}");
            return string.Join(", then ", parts);
        }

        internal static string Short(long v)
        {
            double a = Math.Abs((double)v);
            if (a >= 1e6) return (v / 1e6).ToString(a >= 1e7 ? "0.#" : "0.##") + "M";
            if (a >= 1e4) return (v / 1e3).ToString("0") + "k";
            if (a >= 1e3) return (v / 1e3).ToString("0.#") + "k";
            return v.ToString();
        }
    }
}
