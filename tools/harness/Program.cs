// Offline harness: runs Khepri's real strategy engine (PrestigeLab + Planner + Strategy, compiled from the plugin's
// own sources) and the game's own PrestigeScorer against a save exported by sim/export_lab.py, or a synthetic pyramid.
// Usage: Harness save <in.json> <out.json> [crew] [rates p,po,gl,go] [goal] [plan]
//        Harness fresh <bricks> <out.json> [crew] [rates] [goal] [plan]
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Pyramid.Ending;

namespace Khepri
{
    internal static class Program
    {
        // The game's own assemblies are loaded from its folder (set PYRAMIDS_GAME_DIR if it is installed elsewhere).
        /// <summary>
        /// A made-up power grid for the dashboard's machine view (the real numbers come from the game's tuning asset):
        /// a treadwheel geared down too far, a water wheel short of capacity, a crank that stalls, a loose machine.
        /// </summary>
        private static PowerInfo SamplePower()
        {
            var p = new PowerInfo { cogMaxRatio = new[] { 3f, 5f, 8f }, cogMinRatio = new[] { 0.5f, 0.25f, 0.25f }, cogUpgradePrice = new[] { 250L, 900L }, cogLevelNow = 2, maxRpm = 256 };
            PowerSpec Spec(string id, string name, bool src, int k, float baseRpm = 8, float rpmRef = 16, float rpmCap = 32, bool req = false, bool driven = false)
            {
                var sp = new PowerSpec { id = id, name = name, source = src, perRpm = k, baseRpm = baseRpm, rpmRef = rpmRef, rpmCap = rpmCap, boost = 1, requiresPower = req, driven = driven };
                p.specs.Add(sp);
                return sp;
            }
            PowerSpec tread = Spec("Treadwheel", "Treadwheel", true, 20), water = Spec("WaterWheel", "Nile Water Wheel", true, 30), crank = Spec("HandCrank", "Hand Crank", true, 8);
            PowerSpec wheel = Spec("PolishingWheel", "Polishing Wheel", false, 6), press = Spec("BrickPress", "Brick Press", false, 6, req: true, rpmCap: 32);
            PowerSpec kiln = Spec("GlazeKiln", "Glaze Kiln", false, 8), hand = Spec("GearedHand", "Geared Hand", false, 6), mud = Spec("MudWheel", "Mud Wheel", false, 6);
            PowerSpec stone = Spec("PolishingStone", "Polishing Stone", false, 6, driven: true);
            void M(PowerSpec sp, string stage, int net, float rpm, float exp, float nominal = 0, float mult = 1)
            {
                float p01 = rpm >= sp.minRpm && rpm > 0 ? Math.Min(rpm, sp.rpmCap) / sp.rpmRef : 0;
                p.machines.Add(new PowerMachine
                {
                    id = sp.id, name = sp.name, stage = stage, source = sp.source, net = net, rpm = rpm, exp = exp,
                    stress = sp.source ? (int)(sp.perRpm * rpm * mult) : (int)Math.Ceiling(sp.perRpm * rpm),
                    speed = sp.source ? 1 : sp.requiresPower || sp.driven ? p01 : 1 + sp.boost * p01,
                    perRpm = sp.perRpm, rpmRef = sp.rpmRef, rpmCap = sp.rpmCap, minRpm = sp.minRpm, boost = sp.boost, baseRpm = sp.baseRpm,
                    requiresPower = sp.requiresPower, driven = sp.driven, nominalRpm = nominal, capMult = mult,
                });
            }
            // 101: a runner on a treadwheel (28 rpm), geared down to x0.5: plenty of capacity left
            p.nets.Add(new PowerNet { id = 101, status = "Running", rpm = 28, maxRpm = 28, capacity = 560, usage = 168 });
            M(tread, "Power", 101, 28, 0, 28);
            M(wheel, "Refine", 101, 14, -1);
            M(press, "Dry", 101, 14, -1);
            p.cogs.Add(new PowerCog { key = 5001, net = 101, ratio = 0.5f, minRatio = 0.5f, maxRatio = 3, inRpm = 28, outRpm = 14, level = 0, maxLevel = 2, upgradePrice = 250, drive = "Driven", capacity = 560, capacityOut = 1120, live = true });
            // 202: a water wheel with tenders (8 rpm, x1.25 capacity) geared up x2: the most it carries is about x2.68
            p.nets.Add(new PowerNet { id = 202, status = "Running", rpm = 8, maxRpm = 8, capacity = 300, usage = 224 });
            M(water, "Power", 202, 8, 0, 8, 1.25f);
            M(kiln, "Refine", 202, 16, 1);
            M(hand, "Collect", 202, 16, 1);
            p.cogs.Add(new PowerCog { key = 5002, net = 202, ratio = 2, minRatio = 0.25f, maxRatio = 5, inRpm = 8, outRpm = 16, level = 1, maxLevel = 2, upgradePrice = 900, drive = "Driven", capacity = 300, capacityOut = 150, live = true });
            // 303: a hand crank (8 rpm) geared x3 onto two mud wheels: too much load, it stalls
            p.nets.Add(new PowerNet { id = 303, status = "Overstressed", rpm = 0, maxRpm = 8, capacity = 64, usage = 288 });
            M(crank, "Power", 303, 0, 0, 8);
            M(mud, "Clay", 303, 0, 1.585f);
            M(mud, "Clay", 303, 0, 1.585f);
            p.cogs.Add(new PowerCog { key = 5003, net = 303, ratio = 3, minRatio = 0.5f, maxRatio = 3, inRpm = 0, outRpm = 0, level = 0, maxLevel = 2, upgradePrice = 250, drive = "Driven", capacity = 64, capacityOut = 21, live = false });
            // a Polishing Stone on no shaft
            M(stone, "Refine", -1, 0, 0);
            return p;
        }

        private static readonly string Managed = Path.Combine(
            Environment.GetEnvironmentVariable("PYRAMIDS_GAME_DIR") ?? @"D:\SteamLibrary\steamapps\common\How They Built the Pyramids",
            "Pyramid_Data", "Managed");

        private static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                string p = Path.Combine(Managed, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(p) ? Assembly.LoadFrom(p) : null;
            };
            return Run(args);
        }

        // id, name, role, price, unlock, kind (b = blueprint, u = personal upgrade)
        private static readonly (string id, string name, string role, long price, long at, char kind)[] Catalog =
        {
            ("Mold", "Mold", "Dry", 12, 0, 'b'), ("ClayBucket", "Clay Bucket", "Clay", 35, 0, 'u'), ("LongArms", "Long Arms", "Place", 25, 0, 'u'),
            ("StandingFan", "Standing Fan", "Dry", 40, 0, 'b'), ("Treadmill", "Treadmill", "Train", 60, 0, 'b'), ("MoldRack", "Mold Rack", "Dry", 60, 60, 'b'),
            ("BrickCrate", "Brick Crate", "Collect", 40, 150, 'b'), ("StoneRamp", "Stone Ramp", "Place", 25, 150, 'b'), ("SunAwning", "Sun Awning", "Comfort", 50, 150, 'b'),
            ("Trolley", "Royal Trolley", "Collect", 60, 250, 'b'), ("WaterJar", "Water Jar", "Comfort", 90, 250, 'b'),
            ("PolishingStone", "Polishing Stone", "Refine", 80, 300, 'b'), ("MasonsChisel", "Mason's Chisel", "Other", 150, 300, 'b'),
            ("ClayHopper", "Clay Hopper", "Clay", 150, 400, 'b'), ("ShabtiShrine", "Work Post", "Collect", 200, 400, 'b'),
            ("Storehouse", "Storehouse", "Collect", 300, 500, 'b'), ("Monument_Obelisk", "Obelisk", "Monument", 300, 500, 'b'),
            ("MudWheel", "Nile Mud Wheel", "Clay", 500, 1500, 'b'), ("PolishingWheel", "Polishing Wheel", "Refine", 900, 1500, 'b'),
            ("ScribesBench", "Scribe's Bench", "Other", 900, 1500, 'b'), ("HandCrank", "Hand Crank", "Power", 120, 2500, 'b'),
            ("GlazeKiln", "Glaze Kiln", "Refine", 2000, 2601, 'b'), ("Treadwheel", "Treadwheel", "Power", 700, 2800, 'b'),
            ("PigeonLoft", "Pigeon Loft", "Place", 2000, 3000, 'b'), ("Monument_Temple", "Temple of Ptah", "Monument", 1500, 3000, 'b'),
            ("WaterWheel", "Nile Water Wheel", "Power", 1600, 3500, 'b'), ("PotBellows", "Pot Bellows", "Power", 900, 3600, 'b'),
            ("SiftingTray", "Sifting Tray", "Gold", 250, 5002, 'b'), ("GoldCrucible", "Gold Crucible", "Refine", 1500, 5002, 'b'), ("GoldCoffer", "Gold Coffer", "Gold", 150, 5002, 'b'),
            ("PrintingPress", "Printing Press", "Other", 4000, 6000, 'b'), ("Monument_Sphinx", "Great Sphinx", "Monument", 3000, 6000, 'b'),
            ("GoldCradle", "Gold Cradle", "Gold", 2500, 9236, 'b'),
        };

        private static int Run(string[] args)
        {
            // culture left as the machine has it: the plugin must format its own texts invariantly
            string mode = args[0];
            string outPath = args[2];
            int crew = args.Length > 3 ? int.Parse(args[3]) : 1;
            double[] rates = (args.Length > 4 ? args[4] : "0,0,0,0").Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            string goal = args.Length > 5 ? args[5] : "prestige";
            string pin = args.Length > 6 && args[6] != "auto" ? args[6] : "";

            var q = new LabInput { goal = goal, pin = pin, rules = PrestigeRules.Defaults(), ratePerMin = rates, anyRatePerMin = rates.Max() };
            var s = new Snapshot { ok = true, host = true, phase = "Building", version = "0.12.0", goal = goal, pin = pin, layerCount = 26, coinMult = 1, dryMult = 1, refineMult = 1 };
            var owned = new Dictionary<string, int>();
            var carvings = new List<PrestigeCarving>();
            double active;
            long[] sources = new long[PrestigeSource.Count];
            int[] values = { 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 9, 10, 100 };

            if (mode == "save")
            {
                JObject d = JObject.Parse(File.ReadAllText(args[1]));
                q.half = d["half"].ToObject<int[]>();
                q.cells = d["cells"].Select(a => a.Select(x => (byte)(int)x).ToArray()).ToArray();
                foreach (JToken c in d["carvings"])
                    carvings.Add(new PrestigeCarving { Layer = (int)c["layer"], X = (int)c["x"], Z = (int)c["z"], Quality = (byte)(int)c["quality"], Pattern = (byte)(int)c["pattern"], Frieze = (int)c["pattern"] >= 8, Author = "" });
                active = (double)d["active"];
                long[] src = d["sources"].ToObject<long[]>();
                for (int i = 0; i < sources.Length && i < src.Length; i++) sources[i] = src[i];
                s.coins = (long)d["coins"];
                s.shabti = (int)d["shabti"];
                foreach (JProperty p in ((JObject)d["owned"]).Properties()) owned[p.Name] = (int)p.Value;
                if (d["bought"]["MasonsChisel"] != null) owned["MasonsChisel"] = (int)d["bought"]["MasonsChisel"];
                s.speedLv = 30; s.strengthLv = 22;
                owned["ClayBucket"] = d["players"].Max(p => (int)p["bucket"]); owned["LongArms"] = d["players"].Max(p => (int)p["reach"]);
            }
            else
            {
                int bricks = int.Parse(args[1]);
                q.half = Enumerable.Range(0, 26).Select(i => 25 - i).ToArray();
                q.cells = q.half.Select(h => Enumerable.Repeat(byte.MaxValue, (2 * h + 1) * (2 * h + 1)).ToArray()).ToArray();
                int left = bricks, placed = 0;
                for (int l = 0; l < 26 && left > 0; l++)
                {
                    int h = q.half[l], side = 2 * h + 1;
                    for (int pass = 0; pass < 2 && left > 0; pass++)
                        for (int x = -h; x <= h && left > 0; x++)
                            for (int z = -h; z <= h && left > 0; z++)
                            {
                                bool ring = Math.Abs(x) == h || Math.Abs(z) == h;
                                if (ring != (pass == 1)) continue;
                                q.cells[l][(x + h) * side + (z + h)] = (byte)(placed < 300 ? 0 : placed < 2601 ? 1 : placed < 5002 ? 2 : 3);
                                placed++; left--;
                            }
                }
                active = bricks <= 0 ? 60 : bricks < 300 ? 60 + bricks * 6.0 : 1800 + (bricks - 300) * 1.6;
                sources[PrestigeSource.Hand] = bricks;
                s.coins = bricks < 300 ? 45 + bricks / 4 : 300 + bricks / 2;
                if (bricks >= 12) owned["Mold"] = 3;
                if (bricks >= 100) { owned["MoldRack"] = 2; owned["ClayBucket"] = 1; }
                if (bricks >= 200) owned["BrickCrate"] = 1;
                if (bricks >= 400) { owned["PolishingStone"] = 1; owned["Trolley"] = 1; owned["MasonsChisel"] = 1; owned["LongArms"] = 1; owned["WaterJar"] = 1; }
                if (bricks >= 1600) { owned["MudWheel"] = 1; owned["Monument_Obelisk"] = 1; owned["MoldRack"] = 5; }
                s.shabti = bricks >= 1000 ? 2 : 0;
                s.speedLv = Math.Min(20, bricks / 60); s.strengthLv = Math.Min(15, bricks / 90);
            }

            // ---- snapshot
            int n = q.half.Length;
            s.totalCells = q.cells.Sum(c => c.Length);
            for (int l = 0; l < n; l++)
            {
                int filled = q.cells[l].Count(k => k != byte.MaxValue);
                s.layers.Add(new LayerInfo { index = l, cells = q.cells[l].Length, filled = filled, value = values[Math.Min(l, values.Length - 1)] });
                s.placed += filled;
            }
            s.currentLayer = s.layers.FindIndex(x => x.filled < x.cells);
            if (s.currentLayer < 0) s.currentLayer = n - 1;
            s.completedLayers = s.currentLayer;
            s.nextMilestone = (s.placed / 500 + 1) * 500;
            s.session = active;
            s.bricksPerSec = rates.Max() / 60.0;
            s.coinsPerSec = s.bricksPerSec * values[s.currentLayer] * 12;
            s.brickValueNow = values[s.currentLayer];
            int idx = 0;
            foreach (var c in Catalog)
            {
                owned.TryGetValue(c.id, out int have);
                bool locked = c.at > s.placed;
                bool up = c.kind == 'u';
                s.items.Add(new ItemInfo
                {
                    i = idx++, id = c.id, name = c.name, desc = "", cat = c.role, kind = up ? "Upgrade" : "Placeable", role = c.role,
                    lockState = locked ? "Bricks" : "None", needBricks = locked ? c.at : 0, price = (long)Math.Round(c.price * Math.Pow(1.25, up ? 0 : have)),
                    count = up ? 0 : have, cap = 0, upgrade = up, upType = up ? c.id : null, where = up ? "Stall" : "Hammer", level = up ? have : 0, maxLevel = up ? 4 : 0,
                });
                if (!up && have > 0) { s.roles.TryGetValue(c.role, out int r); s.roles[c.role] = r + have; }
            }
            owned.TryGetValue("Mold", out int molds);
            owned.TryGetValue("MoldRack", out int racks);
            s.molds = new MoldInfo { total = molds + racks, cavities = molds + racks * 4, drying = (molds + racks) / 2, filling = (molds + racks) / 4, ready = molds + racks - (molds + racks) / 2 - (molds + racks) / 4 };
            if (owned.ContainsKey("PolishingStone") || owned.ContainsKey("PolishingWheel"))
                s.refiners.Add(new RefinerInfo { name = "Polishing Wheel", input = "Plain", output = "Polished", inCount = 12, inCap = 40, outCount = 8, outCap = 40, working = true, secondsPerBrick = 2 });
            if (owned.ContainsKey("GlazeKiln"))
                s.refiners.Add(new RefinerInfo { name = "Glaze Kiln", input = "Polished", output = "Glazed", inCount = 20, inCap = 20, outCount = 31, outCap = 60, working = true, secondsPerBrick = 3 });
            if (s.refiners.Count > 0) s.power = SamplePower();
            s.teamUps.Add(new TeamUpInfo { type = "SunDryingLore", name = "Sun-Drying Lore", desc = "Molds dry 20% faster per level.", level = 1, max = 4, price = 900, gate = 0 });
            s.teamUps.Add(new TeamUpInfo { type = "GymGear", name = "Gym Gear", desc = "Training XP for everyone.", level = 0, max = 5, price = 400, gate = 0 });

            // ---- lab input
            q.currentLayer = s.currentLayer;
            q.carvings = carvings;
            q.inputs = new PrestigeInputs
            {
                PyramidName = "", CrownedBy = "", SourceCounts = sources, Players = new List<PrestigePlayer>(), Carvings = carvings,
                CrewSize = crew, SizeScale = s.totalCells / 23426.0, ActiveSeconds = active, CapKind = -1,
            };
            q.activeExact = q.sourcesExact = true;
            Capability cap = Strategy.Capabilities(s);
            q.canMake = cap.canMake;
            q.makeBlocker = cap.blocker;
            q.canCarve = cap.canCarve;
            q.canChisel = cap.canChisel;
            q.unlockAt = cap.unlockAt; q.carveAt = cap.carveAt; q.chiselAt = cap.chiselAt; q.placed = s.placed;
            q.carveDefault = 6 * Math.Max(1, cap.presses + Math.Min(cap.benches, crew));
            q.carvePerMin = cap.canCarve ? q.carveDefault : 0;

            s.plan = Planner.Make(s, goal);
            s.prestige = PrestigeLab.Run(q);
            s.guide = Strategy.Make(s, goal);
            File.WriteAllText(outPath, JsonConvert.SerializeObject(s));

            // ---- report
            PrestigeView v = s.prestige;
            Console.WriteLine($"placed {s.placed:N0}/{s.totalCells:N0}  layer {s.currentLayer + 1}  crew {crew}  active {active / 3600:0.00} h  eff {v.effHours:0.00} h  tier {v.tier} x{v.tierMult}  left {v.tierLeft / 60:0} min");
            Console.WriteLine($"NOW  {v.total,12:N0}  {v.grade}  {v.rank}   points {v.points:N0}  mult {v.mult:0.####}   solo {v.soloTotal:N0} ({v.soloTier})   lab {v.ms:0} ms   json {new FileInfo(outPath).Length / 1024} KB");
            Console.WriteLine($"outside {v.outside} gold {v.outsideGold} plain {v.outsidePlain} empty {v.outsideEmpty}  carved {v.carved} q{v.carveQuality}  hand {v.handShare:P1} room {v.handRoom}  holes {v.holes}  canMake {string.Join("", v.canMake.Select(b => b ? "1" : "0"))} carve {v.canCarve} chisel {v.canChisel}");
            foreach (Scenario sc in v.scenarios)
                Console.WriteLine($"  {(sc.best ? "*" : " ")}{(sc.current ? "=" : " ")} {sc.id,-11} {sc.total,12:N0} {sc.grade} {(sc.minutes < 0 ? "    ?" : (sc.minutes / 60).ToString("0.0").PadLeft(5))} h{(sc.roughTime ? "~" : " ")} x{sc.tierMult,-4} need {string.Join("/", sc.need)} chisel {sc.chisel} carve {sc.carve} {(sc.blocker != null ? "[" + sc.blocker + "]" : "")}{(sc.waits != null ? "(" + sc.waits + ")" : "")}{(sc.soloTotal > 0 ? "  solo " + sc.soloTotal.ToString("N0") : "")}  | {sc.title}");
            Console.WriteLine("OBJECTIVES");
            foreach (Objective o in v.objectives) Console.WriteLine($"  [{o.state,-6}] {o.title,-22} {o.have}/{o.need}  gain {o.gain:N0}  x{o.mult:0.##}  {(o.minutes >= 0 ? (o.minutes / 60).ToString("0.0") + " h" : "")}");
            Guide g = s.guide;
            Console.WriteLine($"GUIDE  [{g.goalTitle}]  stage: {g.stage}\n  {g.title}\n  {g.summary}");
            Console.WriteLine("NEXT");
            foreach (GuideAction a in g.next) Console.WriteLine($"  ({a.kind}/{a.tone}) {a.title} {(a.tag != null ? "[" + a.tag + "]" : "")}\n      {a.detail}");
            Console.WriteLine("PHASES");
            foreach (GuidePhase p in g.phases)
            {
                Console.WriteLine($"  {p.title} [{p.state}] {p.done}/{p.total}  ({p.range})");
                foreach (GuideStep st in p.steps) Console.WriteLine($"     [{st.state,-6}] {st.title}  {st.have}/{st.need} {(st.price > 0 ? st.price + "c" : "")} {(st.at > 0 ? "@" + st.at : "")} {st.tag}");
            }
            return PlaceCheck.Run(v) == 0 ? 0 : 1;      // the placing guard's rules, on fixed cases and on this state's plan
        }
    }
}
