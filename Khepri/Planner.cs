using System;
using System.Collections.Generic;
using System.Linq;

namespace Khepri
{
    internal sealed class Plan
    {
        public string goal, goalTitle;
        public double eta = -1;           // seconds to finish the pyramid at the measured rate
        public double etaLayer = -1;      // seconds to finish the current layer
        public double remainingValue;     // coins still in the pyramid as mud bricks
        public string bottleneck, bottleneckDetail;
        public List<Rec> buy = new List<Rec>();
        public List<Unlock> upcoming = new List<Unlock>();
        public List<string> tips = new List<string>();
    }

    internal sealed class Rec
    {
        public string name, kind, role, reason, desc;
        public long price;
        public double affordIn;           // 0 = affordable now, -1 = unknown (no income yet)
        public double score;
    }

    internal sealed class Unlock
    {
        public string name, what;
        public long at;
        public double inSeconds = -1;
    }

    /// <summary>
    /// The shopping side of the guide: weights each blueprint / upgrade by what the chosen goal values,
    /// boosts whatever the live bottleneck is, and discounts by how long it takes to afford.
    /// It reads where the production line stalls; the strategy itself lives in Strategy and PrestigeLab.
    /// </summary>
    internal static class Planner
    {
        internal static readonly string[] Goals = Strategy.Goals;

        private static readonly Dictionary<string, Dictionary<string, double>> Weights = new Dictionary<string, Dictionary<string, double>>
        {
            ["prestige"] = W(clay: .6, dry: .6, collect: .6, place: .5, refine: 1, gold: 1, train: .3, comfort: .3, monument: .8, power: .7, belt: .4, fun: 0, other: .1),
            ["tier"] = W(clay: .8, dry: .8, collect: .8, place: .7, refine: .9, gold: .9, train: .35, comfort: .35, monument: .7, power: .7, belt: .5, fun: 0, other: .1),
            ["rank"] = W(clay: .9, dry: .9, collect: .9, place: .8, refine: .7, gold: .8, train: .4, comfort: .4, monument: .6, power: .6, belt: .6, fun: 0, other: .1),
            ["speed"] = W(clay: 1, dry: 1, collect: 1, place: 1, refine: .15, gold: .15, train: .35, comfort: .35, monument: .5, power: .6, belt: .6, fun: 0, other: .1),
        };

        private static Dictionary<string, double> W(double clay, double dry, double collect, double place, double refine, double gold,
            double train, double comfort, double monument, double power, double belt, double fun, double other) =>
            new Dictionary<string, double>
            {
                ["Clay"] = clay, ["Dry"] = dry, ["Collect"] = collect, ["Place"] = place, ["Refine"] = refine, ["Gold"] = gold,
                ["Train"] = train, ["Comfort"] = comfort, ["Monument"] = monument, ["Power"] = power, ["Belt"] = belt,
                ["Fun"] = fun, ["Other"] = other,
            };

        private static readonly Dictionary<string, string> TeamRole = new Dictionary<string, string>
        {
            ["GymGear"] = "Train", ["SunDryingLore"] = "Dry", ["ShabtiSpells"] = "Collect", ["BeltRollers"] = "Belt", ["Reach"] = "Place",
        };

        public static Plan Make(Snapshot s, string goal)
        {
            using (InvariantScope.Enter()) return MakeCore(s, goal);
        }

        private static Plan MakeCore(Snapshot s, string goal)
        {
            if (!Weights.ContainsKey(goal)) goal = Goals[0];
            var p = new Plan { goal = goal, goalTitle = Strategy.TitleOf(goal) };
            if (!s.ok) return p;

            Dictionary<string, double> w = Weights[goal];
            double bps = s.bricksPerSec, cps = s.coinsPerSec;
            int remaining = Math.Max(0, s.totalCells - s.placed);

            // ---- ETA + value left
            if (bps > 0.001) p.eta = remaining / bps;
            LayerInfo cur = s.layers.Count > s.currentLayer ? s.layers[s.currentLayer] : null;
            if (cur != null && bps > 0.001) p.etaLayer = Math.Max(0, cur.cells - cur.filled) / bps;
            foreach (LayerInfo l in s.layers) p.remainingValue += Math.Max(0, l.cells - l.filled) * l.value * s.coinMult;

            // ---- bottleneck
            string hot = Bottleneck(s, p);

            // ---- recommendations: blueprints + personal upgrades
            var recs = new List<Rec>();
            foreach (ItemInfo it in s.items)
            {
                if (it.lockState != "None" || it.price < 0) continue;
                if (it.upgrade && it.maxLevel > 0 && it.level >= it.maxLevel) continue;
                double weight = w.TryGetValue(it.role, out double ww) ? ww : .1;
                if (weight <= 0) continue;
                int owned = 0;
                if (!it.upgrade) s.roles.TryGetValue(it.role, out owned);
                double score = weight / (1 + .35 * owned);
                string reason = it.upgrade ? $"your {it.name} level {it.level + 1}" : RoleReason(it.role, owned);
                if (it.role == hot) { score *= 2.2; reason = "fixes the bottleneck: " + p.bottleneck.ToLowerInvariant(); }
                if (!it.upgrade && it.count == 0 && (it.role == "Dry" || it.role == "Clay" || it.role == "Collect")) score *= 1.4;
                recs.Add(MakeRec(it.name, it.upgrade ? "Personal upgrade" : it.where == "Hammer" ? "Blueprint (hammer)" : "Stall", it.role, it.price, s.coins, cps, score, reason, it.desc));
            }

            // ---- team upgrades
            foreach (TeamUpInfo t in s.teamUps)
            {
                if (t.level >= t.max || t.price <= 0) continue;
                if (t.gate > s.placed) continue;
                string role = TeamRole.TryGetValue(t.type, out string r) ? r : "Other";
                double weight = w.TryGetValue(role, out double ww) ? ww : .1;
                double score = weight * 1.15;
                string reason = $"team upgrade level {t.level + 1}/{t.max}, helps everyone";
                if (role == hot) { score *= 2.2; reason = "fixes the bottleneck: " + p.bottleneck.ToLowerInvariant(); }
                recs.Add(MakeRec(t.name, "Team upgrade", role, t.price, s.coins, cps, score, reason, t.desc));
            }

            p.buy = recs.OrderByDescending(x => x.score).Take(8).ToList();

            // ---- upcoming unlocks
            var ups = new List<Unlock>();
            foreach (ItemInfo it in s.items)
                if ((it.lockState == "Bricks" || it.lockState == "LevelBricks") && it.needBricks > s.placed)
                    ups.Add(new Unlock { name = it.name, what = it.lockState == "Bricks" ? "blueprint" : "next level", at = it.needBricks });
            foreach (TeamUpInfo t in s.teamUps)
                if (t.level < t.max && t.gate > s.placed)
                    ups.Add(new Unlock { name = t.name, what = $"team level {t.level + 1}", at = t.gate });
            if (s.nextMilestone > s.placed)
                ups.Add(new Unlock { name = "Milestone bonus", what = "coins for everyone", at = s.nextMilestone });
            // next jump in brick value
            if (cur != null)
            {
                long cells = cur.cells - cur.filled;
                for (int l = s.currentLayer + 1; l < s.layers.Count; l++)
                {
                    if (s.layers[l].value > cur.value)
                    {
                        ups.Add(new Unlock { name = $"Layer {l + 1}", what = $"bricks worth {s.layers[l].value} (now {cur.value})", at = s.placed + cells });
                        break;
                    }
                    cells += s.layers[l].cells - s.layers[l].filled;
                }
            }
            foreach (Unlock u in ups) if (bps > 0.001) u.inSeconds = (u.at - s.placed) / bps;
            p.upcoming = ups.OrderBy(u => u.at).Take(10).ToList();

            Tips(s, p, goal);
            return p;
        }

        private static Rec MakeRec(string name, string kind, string role, long price, long coins, double cps, double score, string reason, string desc)
        {
            double affordIn = price <= coins ? 0 : cps > 0.01 ? (price - coins) / cps : -1;
            // Waiting costs throughput: 2 min of saving halves the score, never-affordable sinks it.
            double wait = affordIn < 0 ? 0.15 : 1 / (1 + affordIn / 120.0);
            return new Rec { name = name, kind = kind, role = role, price = price, affordIn = affordIn, score = score * wait, reason = reason, desc = desc };
        }

        private static string RoleReason(string role, int owned)
        {
            string have = owned == 0 ? "you have none yet" : $"you have {owned}";
            switch (role)
            {
                case "Clay": return "more clay into the molds, " + have;
                case "Dry": return "more bricks drying at once, " + have;
                case "Collect": return "moves bricks without you, " + have;
                case "Refine": return "turns mud bricks into 2x / 5x bricks, " + have;
                case "Gold": return "gold chips for 30x golden bricks, " + have;
                case "Place": return "places bricks faster or higher, " + have;
                case "Train": return "Speed / Strength XP, " + have;
                case "Comfort": return "keeps heat down so you stay working, " + have;
                case "Monument": return "a team-wide blessing (coins, drying, refining, carry)";
                case "Power": return "drives machines, " + have;
                case "Belt": return "carries bricks between machines";
                default: return have;
            }
        }

        /// <summary>Finds where the production line stalls and returns the role that fixes it.</summary>
        private static string Bottleneck(Snapshot s, Plan p)
        {
            MoldInfo m = s.molds;
            if (s.phase != "Building")
            {
                p.bottleneck = "Ending";
                p.bottleneckDetail = $"The pyramid is in its {s.phase} phase.";
                return null;
            }
            if (m.total == 0)
            {
                p.bottleneck = "No molds";
                p.bottleneckDetail = "Nothing makes bricks yet. Buy a Mold and fill it with clay.";
                return "Dry";
            }
            double filling = (double)m.filling / m.total, ready = (double)m.ready / m.total, drying = (double)m.drying / m.total;

            RefinerInfo stuck = s.refiners.FirstOrDefault(r => r.outCap > 0 && r.outCount >= r.outCap);
            RefinerInfo starved = s.refiners.FirstOrDefault(r => r.inCount == 0 && !r.working);

            // a refiner whose input is (nearly) full can't take more: the bricks before it wait, and the refiners after it starve.
            // With molds sitting full that is the stall, not the collecting.
            RefinerInfo backed = s.refiners.Where(r => r.inCap > 0 && r.inCount >= r.inCap - 1)
                .OrderByDescending(r => r.secondsPerBrick).FirstOrDefault();
            if (backed != null && stuck == null)
            {
                RefinerInfo waits = s.refiners.FirstOrDefault(r => r != backed && r.inCount == 0 && string.Equals(r.input, backed.output, StringComparison.OrdinalIgnoreCase));
                p.bottleneck = "Refining";
                p.bottleneckDetail = $"{backed.name} can't keep up: its input is full ({backed.inCount}/{backed.inCap}) at {backed.secondsPerBrick:0.##} s a brick"
                    + (waits != null ? $", and the {waits.name} waits on it" : "")
                    + (ready >= .5 ? $", so {m.ready} of {m.total} molds sit full" : "")
                    + ". Power it, speed up its cogs, or add another.";
                return "Refine";
            }
            if (ready >= .5)
            {
                p.bottleneck = "Collecting";
                p.bottleneckDetail = $"{m.ready} of {m.total} molds sit full of dry bricks. Collect and place them, or buy Geared Hands / crates / Shabti help.";
                return "Collect";
            }
            if (filling >= .6)
            {
                p.bottleneck = "Clay";
                p.bottleneckDetail = $"{m.filling} of {m.total} molds are waiting for clay. Add Mud Wheels or hoppers, or a bigger Clay Bucket.";
                return "Clay";
            }
            if (stuck != null)
            {
                p.bottleneck = "Refined bricks piling up";
                p.bottleneckDetail = $"{stuck.name} output is full ({stuck.outCount}/{stuck.outCap}). Take its bricks to the pyramid.";
                return "Collect";
            }
            if (drying >= .6)
            {
                p.bottleneck = "Drying";
                p.bottleneckDetail = $"{m.drying} of {m.total} molds are drying. More molds, Sun Drying Lore or a Hand Fan raise output.";
                return "Dry";
            }
            if (starved != null)
            {
                p.bottleneck = "Refiner idle";
                p.bottleneckDetail = $"{starved.name} has no {starved.input.ToLowerInvariant()} bricks to work on.";
                return null;
            }
            p.bottleneck = "Balanced";
            p.bottleneckDetail = "No single stage is stalling. Add capacity across the line.";
            return null;
        }

        private static void Tips(Snapshot s, Plan p, string goal)
        {
            List<string> t = p.tips;
            if (s.bricksPerSec <= 0.001) t.Add("Rates need a minute of building to measure. Recommendations sharpen once bricks are being placed.");
            if (s.placed < 400) t.Add($"The Shabti market opens at 400 bricks ({400 - s.placed} to go), monuments at 500.");
            else if (s.placed < 500) t.Add($"Monuments unlock at 500 bricks ({500 - s.placed} to go).");

        }

        internal static string TitleOf(string goal) => Strategy.TitleOf(goal);

        internal static string Dur(double sec)
        {
            if (sec < 0) return "?";
            TimeSpan ts = TimeSpan.FromSeconds(sec);
            return ts.TotalHours >= 1 ? $"{(int)ts.TotalHours} h {ts.Minutes:D2} m" : ts.TotalMinutes >= 1 ? $"{ts.Minutes} m {ts.Seconds:D2} s" : $"{ts.Seconds} s";
        }
    }
}
