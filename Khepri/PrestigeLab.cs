using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Pyramid.Ending;

namespace Khepri
{
    // ---------------------------------------------------------------- what the dashboard gets

    /// <summary>One layer of the pyramid, split into its outside ring and its inside.</summary>
    internal sealed class ShellLayer
    {
        public int index, half, ringCells, innerCells;
        public int[] ring = new int[5];     // empty, plain, polished, glazed, golden
        public int[] inner = new int[5];
        public int ringCarved, ringFrieze, innerCarved;
    }

    internal sealed class ScoreLine
    {
        public string id, title, note, kind;   // kind: points | combo | award | time | info
        public long points;
        public double mult = 1;
    }

    internal sealed class Scenario
    {
        public string id, title, blurb;
        public long total;
        public string grade, rank;
        public double minutes = -1;         // extra active time this plan needs; -1 = not measurable yet
        public bool roughTime;
        public string tier;
        public double tierMult = 1;
        public long[] need = new long[4];   // bricks still to make, by kind
        public int chisel, carve;
        public string blocker;              // what has to be bought before it can start (null = nothing)
        public string waits;                // what it waits for on the way (a kind that unlocks later)
        public bool best, current;
        public bool goalPick;               // what the chosen goal would follow (differs from best while a plan is pinned)
        public double buildMinutes, carveMinutes;   // the two clocks behind minutes: making and laying, and carving beside it
        public long perHour;                // score per active hour of the whole run when this plan crowns
        public List<LayerJob> jobs;         // what it asks of each layer (only kept on the chosen plan)
        public long soloTotal;              // the chosen plan's score if only one player is online at the crowning
        public string soloTier;
        public double soloTierMult = 1;
    }

    /// <summary>What a plan still asks of one layer.</summary>
    internal sealed class LayerJob
    {
        public int layer;
        public int ringNew, ringSwap, ringCarve;   // edge bricks to place / to chisel out and replace / to carve
        public int ringRecut;                       // of the swaps: bricks of the right kind that only lack a frieze
        public int ringKind;                        // the kind the edge has to be in the end
        public int ringNow;                         // the kind its new edge bricks go in as (lower while the plan's kind is locked)
        public int ringLater;                       // swaps that have to wait until the plan's kind (or a carving) can be made
        public int[] inner = new int[4];            // inside bricks to place, by kind
        public int innerCarve;                      // of those: bricks the plan wants carved before they go in
    }

    internal sealed class TierView { public string title; public double mult, endsAtHours = -1, left = -1; public bool now; }
    internal sealed class RankView { public string grade, title; public long at; }

    /// <summary>The scoring rules as they are tuned in this build, for the dashboard's texts.</summary>
    internal sealed class RulesView
    {
        public long[] kindPoints, ringPerCell;
        public long ringFlat, skinPoints, mirrorPoints, tipPoints, capPoints, plainCapPoints, galleryPerQuality, carvedRingPerCell, friezeRunPerCell;
        public double skinMult, mirrorMult, tipMult, friezeFactor;
        public int tipLayers;
        public List<TierView> tiers = new List<TierView>();
        public List<RankView> ranks = new List<RankView>();
    }

    internal sealed class Objective
    {
        public string id, title, why, state; // state: done | open | locked | lost
        public long have, need, gain;
        public double mult = 1;
        public double minutes = -1;
    }

    internal sealed class PrestigeView
    {
        public bool ready;
        public string why;
        public long total, points;
        public string grade, rank;
        public double mult = 1;
        public List<ScoreLine> lines = new List<ScoreLine>();
        public string nextGrade, nextRank;
        public long nextRankAt;

        public double activeSeconds;
        public bool activeExact, sourcesExact;
        public int crew;
        public double effHours;
        public string tier, nextTier;
        public double tierMult = 1, nextTierMult = 1;
        public double tierLeft = -1;        // active seconds left in this time tier with the current crew
        public long[] sources;
        public double handShare, shabtiShare, siegeShare, pigeonShare;

        public long outside, outsideGold, outsideDressed, outsidePlain, outsideEmpty;
        public int carved, carveQuality;
        public double[] ratePerMin = new double[4];
        public List<ShellLayer> shell = new List<ShellLayer>();
        public List<Scenario> scenarios = new List<Scenario>();
        public string pin;                  // the plan the player chose to follow (null = the goal decides)
        public bool pinMissing;             // a plan was chosen, but it is not on the list right now
        public List<Objective> objectives = new List<Objective>();
        public double ms;

        public int currentLayer, layers;
        public int holes;                   // chiselled-out cells in layers below the one in work
        public double carvePerMin, chiselSeconds;
        public bool carveMeasured;          // carvePerMin was measured (false = the default pace is assumed)
        public long soloTotal;              // today's score with one player online at the crowning
        public string soloTier;
        public double soloTierMult = 1, soloTierLeft = -1;
        public long handRoom = -1;          // bricks machines may still lay before Hand-Made is lost (-1 = unknown)
        public bool[] canMake;
        public long[] unlockAt;
        public bool canCarve, canChisel;
        public int[] innerHave;             // inside bricks of each kind in each layer when this was scored, [layer * 4 + kind]
        public RulesView rules;
    }

    // ---------------------------------------------------------------- input (plain data, safe on a worker thread)

    internal sealed class LabInput
    {
        public int[] half;
        public byte[][] cells;              // [layer][(x + h) * side + (z + h)], 255 = empty
        public List<PrestigeCarving> carvings = new List<PrestigeCarving>();
        public PrestigeRules rules;
        public PrestigeInputs inputs;
        public bool activeExact, sourcesExact;
        public double[] ratePerMin = new double[4];   // bricks of each kind the team places per minute while it places them
        public double anyRatePerMin;                  // all kinds together
        public double carveShare;                     // share of recently placed bricks that carried a carving
        public double chiselSeconds = 8;              // per brick, walking included
        public bool[] canMake = { true, false, false, false };
        public string[] makeBlocker = new string[4];
        public bool canCarve, canChisel;
        public int baselineKind = -1;                 // what the team mostly places right now (-1 = read it off the layer in work)
        public string goal = "prestige";
        public string pin;                  // plan id the player chose to follow instead of the goal's pick
        public int currentLayer, placed;
        public long[] unlockAt = new long[4];         // bricks placed from which each kind can be made (0 = already)
        public long carveAt, chiselAt;                // the same for carving and chiselling
        public double carvePerMin;                    // carved bricks per minute (0 = not measured)
        public double carveDefault = 6;               // used while nothing was measured: one bench or one press

        public LabInput WithCrew(int crew)
        {
            var c = (LabInput)MemberwiseClone();
            c.inputs.CrewSize = crew;
            return c;
        }
    }

    /// <summary>
    /// Scores the pyramid with the game's own PrestigeScorer and asks it "what if": every plan below is the
    /// real pyramid with its empty cells filled (and some outside bricks swapped), scored by the game's rules
    /// as they are tuned in this build. Pure data in, pure data out; runs on a worker thread.
    /// </summary>
    internal static partial class PrestigeLab
    {
        private const byte Empty = byte.MaxValue;
        private static readonly string[] KindName = { "plain", "polished", "glazed", "golden" };

        private sealed class Recipe
        {
            public string id, title, blurb;
            public int ring, inner;         // kinds for the cells that are still empty
            public int retrofit;            // 0 none, 1 swap plain outside bricks, 3 swap every outside brick that is not golden
            public bool tip, cap, friezeRing, carveAll, keepCarveShare = true;
            public int innerHi = -1;        // the first innerHiCount inside bricks still to place get this kind instead
            public long innerHiCount;
            public Recipe Clone() => (Recipe)MemberwiseClone();
        }

        public static PrestigeView Run(LabInput q)
        {
            using (InvariantScope.Enter()) return RunCore(q);
        }

        private static PrestigeView RunCore(LabInput q)
        {
            var sw = Stopwatch.StartNew();
            var v = new PrestigeView { ready = true };
            PrestigeRules r = q.rules ?? PrestigeRules.Defaults();
            int n = q.half.Length;
            double scale = PrestigeScorer.ScaleOf(q.inputs);
            var carved = CarvingMap(q);

            // ---- where the pyramid stands
            Shell(q, carved, v);
            PrestigeGrid grid = ToGrid(q.half, q.cells);
            PrestigeReport now = PrestigeScorer.Compute(grid, q.inputs, r);
            v.total = now.Total;
            v.points = now.PointsSum;
            v.mult = Math.Round(now.MultiplierProduct, 4);
            v.grade = now.Grade;
            v.rank = now.Rank;
            foreach (PrestigeLine l in now.Lines)
            {
                if (l.Style == PrestigeStyle.Final) continue;
                v.lines.Add(new ScoreLine
                {
                    id = l.Id, title = l.Title, note = l.Flavour, points = l.Points, mult = l.Multiplier > 0 ? R(l.Multiplier) : 1,
                    kind = l.Style == PrestigeStyle.Combo ? "combo" : l.Style == PrestigeStyle.Award ? "award" : l.Style == PrestigeStyle.Time ? "time" : l.Style == PrestigeStyle.Info ? "info" : "points",
                });
            }
            if (r.ranks != null)
            {
                PrestigeRankDef next = r.ranks.Where(x => x != null && x.minPrestige * scale > now.Total).OrderBy(x => x.minPrestige).FirstOrDefault();
                if (next != null) { v.nextGrade = next.grade; v.nextRank = next.title; v.nextRankAt = (long)Math.Round(next.minPrestige * scale); }
            }

            // ---- time tier
            v.activeSeconds = q.inputs.ActiveSeconds;
            v.activeExact = q.activeExact;
            v.sourcesExact = q.sourcesExact;
            v.crew = Math.Max(1, q.inputs.CrewSize);
            Tier(r, v.activeSeconds, v.crew, scale, out v.effHours, out PrestigeTimeTier tierNow, out PrestigeTimeTier tierNext, out v.tierLeft);
            if (tierNow != null) { v.tier = tierNow.title; v.tierMult = R(tierNow.multiplier); }
            if (tierNext != null) { v.nextTier = tierNext.title; v.nextTierMult = R(tierNext.multiplier); }

            // ---- who built it
            long[] src = q.inputs.SourceCounts ?? new long[PrestigeSource.Count];
            v.sources = src;
            long srcTotal = src.Sum();
            if (srcTotal > 0)
            {
                v.handShare = (double)(src[PrestigeSource.Hand] + src[PrestigeSource.Trolley]) / srcTotal;
                v.shabtiShare = (double)src[PrestigeSource.Shabti] / srcTotal;
                v.siegeShare = (double)src[PrestigeSource.Trebuchet] / srcTotal;
                v.pigeonShare = (double)src[PrestigeSource.Pigeon] / srcTotal;
            }
            v.ratePerMin = q.ratePerMin;

            Rules(r, v, scale);
            Plans(q, r, v, grid, now, carved, scale);
            v.ms = sw.Elapsed.TotalMilliseconds;
            return v;
        }

        // ---------------------------------------------------------------- plans

        // ---------------------------------------------------------------- objectives

        private static void Objectives(LabInput q, PrestigeRules r, PrestigeView v, PrestigeGrid grid, PrestigeReport now,
            Dictionary<long, PrestigeCarving> carved, Scenario cur, double scale)
        {
            Scenario Find(string id) => v.scenarios.FirstOrDefault(s => s.id == id);
            long Gain(Scenario s, Scenario over) => s == null || over == null ? 0 : Math.Max(0, s.total - over.total);
            List<PrestigeGoal> goals = PrestigePlanner.Plan(grid, q.inputs, r, now);
            PrestigeGoal G(string id) => goals.FirstOrDefault(g => g.Id == id);

            Scenario gold = Find("out3"), skin = Find("skin"), frieze = Find("skinfrieze"), allGold = Find("allgold"), max = Find("max");
            Scenario mirror = Find("mirror3") ?? Find("mirror2") ?? Find("mirror1");
            Scenario outside = gold ?? Find("out2") ?? Find("out1");

            PrestigeGoal g = G("golden_skin");
            if (g != null)
                v.objectives.Add(new Objective
                {
                    id = "golden_skin", title = g.Title, have = g.Have, need = g.Need, mult = R(g.Multiplier),
                    gain = Gain(skin, cur), minutes = skin?.minutes ?? -1,
                    state = g.Done ? "done" : !q.canMake[3] ? "locked" : "open",
                    why = g.Done ? "Every outside brick is gold." :
                        $"Only the outer edge of each layer counts: {g.Need:N0} of the pyramid's bricks. {v.outsideEmpty:N0} are still to place, {Math.Max(0, g.Need - g.Have - v.outsideEmpty):N0} already placed ones need swapping with the Mason's Chisel.",
                });
            g = G("mirror");
            if (g != null)
                v.objectives.Add(new Objective
                {
                    id = "mirror", title = g.Title, have = g.Have, need = g.Need, mult = R(g.Multiplier),
                    gain = Gain(mirror, outside ?? cur), minutes = mirror?.minutes ?? -1,
                    state = g.Done ? "done" : !q.canMake[1] ? "locked" : "open",
                    why = g.Done ? "Not one plain brick on the outside." :
                        $"No plain brick on the outside. {v.outsidePlain:N0} plain outside bricks need swapping; never put a plain brick on an edge again.",
                });
            g = G("golden_tip");
            if (g != null)
                v.objectives.Add(new Objective
                {
                    id = "golden_tip", title = g.Title, have = g.Have, need = g.Need, mult = R(g.Multiplier),
                    gain = Gain(gold, Find("mirror2") ?? Find("out2") ?? cur), state = g.Done ? "done" : !q.canMake[3] ? "locked" : "open",
                    why = $"The top {g.Arg} layers in solid gold, inside too ({g.Need:N0} bricks). Counted with the gilded capstone.",
                });
            g = G("gilded_cap");
            if (g != null)
                v.objectives.Add(new Objective
                {
                    id = "gilded_cap", title = g.Title, have = g.Have, need = g.Need, gain = (long)Math.Round((r.gildedCapPoints - r.plainCapPoints) * now.MultiplierProduct),
                    state = g.Done ? "done" : !q.canMake[3] ? "locked" : "open",
                    why = "Crown the pyramid with a golden brick. Keep one ready before the last layer.",
                });
            g = G("rings");
            if (g != null)
            {
                string[] parts = (g.Text ?? "0,0,0").Split(',');
                v.objectives.Add(new Objective
                {
                    id = "rings", title = "Dressed rings", have = g.Have, need = g.Need, gain = Gain(outside, cur),
                    state = g.Done ? "done" : !q.canMake[1] ? "locked" : "open",
                    why = $"A layer whose whole edge is polished or better pays a ring bonus by its weakest brick ({r.ringPolishedPerCell} / {r.ringGlazedPerCell} / {r.ringGoldenPerCell} per brick, +{r.ringFlat}). Now: {parts.ElementAtOrDefault(0)} golden, {parts.ElementAtOrDefault(1)} glazed, {parts.ElementAtOrDefault(2)} polished rings.",
                });
            }
            g = G("carved_rings");
            if (g != null)
                v.objectives.Add(new Objective
                {
                    id = "carved_rings", title = g.Title, have = g.Have, need = g.Need, gain = Gain(frieze, skin),
                    minutes = frieze?.minutes ?? -1, state = g.Have >= g.Need && g.Need > 0 ? "done" : !q.canCarve ? "locked" : "open",
                    why = $"A ring where every brick is carved pays {r.carvedRingPerCell} a brick, x{r.friezeRingFactor:0.#} when they are all friezes, on top of the gallery points.",
                });
            g = G("gallery");
            if (g != null)
                v.objectives.Add(new Objective
                {
                    id = "gallery", title = g.Title, have = g.Have, need = 0, gain = Gain(max, allGold),
                    minutes = max?.minutes ?? -1, state = !q.canCarve ? "locked" : "open",
                    why = $"Every carved brick on the pyramid pays {r.galleryPerQuality} x its quality, wherever it sits: a quality-100 carving is worth as much as making the brick golden ({r.galleryPerQuality * 100} vs {r.kindPoints.ElementAtOrDefault(3)}). Average quality now: {g.Arg}.",
                });
            g = G("zebra");
            if (g != null && (g.Done || g.Have >= 3))
                v.objectives.Add(new Objective
                {
                    id = "zebra", title = g.Title, have = g.Have, need = g.Need, gain = g.Done ? 0 : (long)Math.Round(g.Need * r.zebraPointsPerLayer * now.MultiplierProduct),
                    state = g.Done ? "done" : "open",
                    why = "Six or more layers in a row whose rings alternate between two kinds. It can't be combined with Golden Skin, which is worth far more.",
                });

            // who built it
            foreach (PrestigeGoal w in goals.Where(x => x.Id != null && x.Id.StartsWith("work_", StringComparison.Ordinal)))
            {
                bool hand = w.Id == "work_handmade";
                if (!hand && !w.Done && w.Have < w.Need / 3) continue;       // far away and not worth chasing
                long total = (q.inputs.SourceCounts ?? new long[1]).Sum();
                long room = 0;
                if (hand && total > 0)
                {
                    // bricks others may still lay before the hand share drops under the bar, once the pyramid is full
                    long cells = q.cells.Sum(c => (long)c.Length);
                    long future = Math.Max(total, cells);
                    long others = total - (q.inputs.SourceCounts[PrestigeSource.Hand] + q.inputs.SourceCounts[PrestigeSource.Trolley]);
                    room = (long)Math.Floor(future * (1 - w.Need / 1000.0)) - others;
                    v.handRoom = room;
                }
                v.objectives.Add(new Objective
                {
                    id = w.Id, title = w.Title, have = w.Have, need = w.Need, mult = R(w.Multiplier),
                    gain = w.Done ? 0 : (long)Math.Round(now.Total * (w.Multiplier - 1)),
                    state = w.Done ? "done" : total == 0 ? "locked" : "open",
                    why = hand
                        ? (w.Done
                            ? $"{w.Have / 10.0:0.#}% laid by hand or trolley (needs {w.Need / 10.0:0}%). Pigeons, Shabti and trebuchets may still lay about {Math.Max(0, room):N0} bricks before it is lost."
                            : $"{w.Have / 10.0:0.#}% laid by hand or trolley, needs {w.Need / 10.0:0}%. Bricks laid by Shabti, pigeons or trebuchets count against it.")
                        : $"{w.Have / 10.0:0.#}% of all bricks, needs {w.Need / 10.0:0}%.",
                });
            }

            // time
            if (v.tier != null)
            {
                bool last = v.nextTier == null;
                v.objectives.Add(new Objective
                {
                    id = "time", title = v.tier, mult = v.tierMult, have = (long)Math.Round(v.effHours * 100),
                    need = 0, state = last ? "lost" : "open", minutes = v.tierLeft >= 0 ? v.tierLeft / 60.0 : -1,
                    gain = last || v.nextTierMult <= 0 ? 0 : (long)Math.Round(now.Total * (1 - v.nextTierMult / v.tierMult)),
                    why = (v.activeExact ? "" : "Time estimated from this session (place an Architect's Table for the host's exact clock). ")
                          + $"Counted as active hours x sqrt(players online at the crowning / {r.crewReference:0}): with {v.crew} online you are at {v.effHours:0.0} h."
                          + (last ? "" : $" Crown before the clock runs out or the multiplier drops to x{v.nextTierMult:0.##}.")
                          + (v.crew > 1 ? $" The count is taken at the crowning: with one player online it would be {v.effHours * Math.Pow(1.0 / v.crew, r.crewExponent):0.0} h ({v.soloTier}, x{v.soloTierMult:0.##})." : ""),
                });
            }
        }

        // ---------------------------------------------------------------- helpers

        private static void Tier(PrestigeRules r, double activeSeconds, int crew, double scale, out double effHours,
            out PrestigeTimeTier tier, out PrestigeTimeTier next, out double leftSeconds)
        {
            effHours = PrestigeScorer.EffectiveHours(activeSeconds, crew, r) / scale;
            tier = next = null;
            leftSeconds = -1;
            if (r.timeTiers == null || r.timeTiers.Count == 0) return;
            for (int i = 0; i < r.timeTiers.Count; i++)
            {
                PrestigeTimeTier t = r.timeTiers[i];
                if (t == null || effHours > t.maxHours) continue;
                tier = t;
                next = i + 1 < r.timeTiers.Count ? r.timeTiers[i + 1] : null;
                break;
            }
            if (tier == null) { tier = r.timeTiers[r.timeTiers.Count - 1]; return; }
            if (next == null) return;
            double perActiveHour = Math.Pow(Math.Max(1, crew) / Math.Max(1.0, r.crewReference), r.crewExponent) / scale;
            if (perActiveHour > 0) leftSeconds = Math.Max(0, (tier.maxHours / perActiveHour) * 3600 - activeSeconds);
        }

        private static void Shell(LabInput q, Dictionary<long, PrestigeCarving> carved, PrestigeView v)
        {
            int n = q.half.Length;
            long qualitySum = 0;
            for (int l = 0; l < n; l++)
            {
                int h = q.half[l], side = 2 * h + 1;
                var sl = new ShellLayer { index = l, half = h, ringCells = h == 0 ? 1 : 8 * h };
                sl.innerCells = side * side - sl.ringCells;
                byte[] row = q.cells[l];
                for (int x = -h; x <= h; x++)
                {
                    for (int z = -h; z <= h; z++)
                    {
                        byte k = row[(x + h) * side + (z + h)];
                        bool ring = Math.Abs(x) == h || Math.Abs(z) == h;
                        int slot = k > 3 ? 0 : k + 1;
                        if (ring) sl.ring[slot]++; else sl.inner[slot]++;
                        if (k <= 3 && carved.TryGetValue(Key(l, x, z), out PrestigeCarving c))
                        {
                            qualitySum += c.Quality;
                            v.carved++;
                            if (ring) { sl.ringCarved++; if (c.Frieze) sl.ringFrieze++; } else sl.innerCarved++;
                        }
                    }
                }
                v.shell.Add(sl);
                if (l < q.currentLayer) v.holes += sl.ring[0] + sl.inner[0];
                v.outside += sl.ringCells;
                v.outsideEmpty += sl.ring[0];
                v.outsidePlain += sl.ring[1];
                v.outsideDressed += sl.ring[2] + sl.ring[3] + sl.ring[4];
                v.outsideGold += sl.ring[4];
            }
            v.carveQuality = v.carved > 0 ? (int)Math.Round((double)qualitySum / v.carved) : 0;
        }

        private static int AvgQuality(LabInput q)
        {
            if (q.carvings == null || q.carvings.Count == 0) return 90;
            long sum = 0;
            foreach (PrestigeCarving c in q.carvings) sum += c.Quality;
            return (int)Math.Max(1, Math.Round((double)sum / q.carvings.Count));
        }

        private static Dictionary<long, PrestigeCarving> CarvingMap(LabInput q)
        {
            var map = new Dictionary<long, PrestigeCarving>();
            if (q.carvings == null) return map;
            foreach (PrestigeCarving c in q.carvings)
            {
                long key = Key(c.Layer, c.X, c.Z);
                if (!map.TryGetValue(key, out PrestigeCarving old) || old.Quality < c.Quality) map[key] = c;
            }
            return map;
        }

        private static PrestigeGrid ToGrid(int[] half, byte[][] cells)
        {
            var g = new PrestigeGrid(half);
            for (int l = 0; l < half.Length; l++)
            {
                int h = half[l], side = 2 * h + 1;
                byte[] row = cells[l];
                for (int x = -h; x <= h; x++)
                    for (int z = -h; z <= h; z++)
                    {
                        byte k = row[(x + h) * side + (z + h)];
                        if (k != Empty) g.Set(l, x, z, k);
                    }
            }
            return g;
        }

        private static long Key(int l, int x, int z) => ((long)l << 32) | ((long)(x + 32768) << 16) | (uint)(z + 32768);
    }
}
