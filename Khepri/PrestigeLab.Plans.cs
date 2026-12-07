using System;
using System.Collections.Generic;
using System.Linq;
using Pyramid.Ending;

namespace Khepri
{
    internal static partial class PrestigeLab
    {
        /// <summary>
        /// How fast each kind is made relative to plain bricks, used only for kinds the team has not been
        /// seen placing yet. Taken from a real duo run: about 100 plain a minute against 27 golden.
        /// </summary>
        private static readonly double[] Rel = { 1.0, 0.85, 0.6, 0.27 };

        /// <summary>
        /// The pace a run picks up as its line grows: bricks a minute for two players, by bricks placed.
        /// From the same run's session log. Used for the stretch ahead until the team's own rate is higher.
        /// </summary>
        private static readonly long[] StageEnd = { 300, 1000, 2601, 5002 };
        private static readonly double[] StagePace = { 10, 28, 75, 82, 105 };

        private static int Stage(long placed)
        {
            int i = 0;
            while (i < StageEnd.Length && placed >= StageEnd[i]) i++;
            return i;
        }

        private static void Plans(LabInput q, PrestigeRules r, PrestigeView v, PrestigeGrid grid, PrestigeReport now,
            Dictionary<long, PrestigeCarving> carved, double scale)
        {
            int n = q.half.Length;
            v.currentLayer = q.currentLayer;
            v.layers = n;
            v.canMake = q.canMake;
            v.canCarve = q.canCarve;
            v.innerHave = new int[n * 4];
            for (int l = 0; l < n; l++)
            {
                int h = q.half[l], side = 2 * h + 1;
                byte[] row = q.cells[l];
                for (int x = -h + 1; x < h; x++)
                for (int z = -h + 1; z < h; z++)
                {
                    byte k = row[(x + h) * side + (z + h)];
                    if (k <= 3) v.innerHave[l * 4 + k]++;
                }
            }
            v.canChisel = q.canChisel;
            v.unlockAt = q.unlockAt;
            v.chiselSeconds = q.chiselSeconds;
            v.carvePerMin = q.carvePerMin > 0.01 ? q.carvePerMin : q.carveDefault;
            v.carveMeasured = q.carvePerMin > 0.01;

            // ---- what one player online at the crowning would make of the pyramid as it stands
            PrestigeInputs alone = q.inputs;
            alone.CrewSize = 1;
            v.soloTotal = PrestigeScorer.Compute(grid, alone, r).Total;
            Tier(r, v.activeSeconds, 1, scale, out _, out PrestigeTimeTier soloTier, out _, out v.soloTierLeft);
            if (soloTier != null) { v.soloTier = soloTier.title; v.soloTierMult = R(soloTier.multiplier); }

            // ---- plans
            if (q.baselineKind < 0) q.baselineKind = Dominant(q);
            int baseKind = Math.Min(Math.Max(0, q.baselineKind), 3);
            int best = 3;
            while (best > baseKind && !q.canMake[best] && q.unlockAt[best] > q.placed) best--;   // the best kind within reach right now
            var recipes = new List<Recipe>
            {
                new Recipe { id = "asnow", title = "Keep building as you do now", blurb = $"Every empty cell gets a {KindName[baseKind]} brick, nothing is swapped.", ring = baseKind, inner = baseKind },
                new Recipe { id = "fast", title = "Fastest finish", blurb = "Plain bricks everywhere, no carving. The shortest way to the capstone.", ring = 0, inner = 0, keepCarveShare = false },
            };
            for (int k = 1; k <= 3; k++)
            {
                if (k != best && k != 3) continue;
                string kn = KindName[k];
                string up = char.ToUpperInvariant(kn[0]) + kn.Substring(1);
                int inner = Math.Min(baseKind, k);
                recipes.Add(new Recipe { id = "out" + k, title = $"{up} edges from here", blurb = $"A {kn} brick on the outer edge of every layer still to build, {KindName[inner]} inside. Nothing already placed is touched.", ring = k, inner = inner, tip = k == 3, cap = k == 3 });
                recipes.Add(new Recipe { id = "mirror" + k, title = k == 3 ? "Golden edges + Mirror Finish" : "Mirror Finish", blurb = $"Like \"{up} edges from here\", and every plain brick on the outside is chiselled out and swapped.", ring = k, inner = inner, retrofit = 1, tip = k == 3, cap = k == 3 });
            }
            recipes.Add(new Recipe { id = "skin", title = "Golden Skin", blurb = $"Every outside brick golden: gold on every edge, and each edge brick that is not gold is swapped. Inside stays {KindName[baseKind]}.", ring = 3, inner = baseKind, retrofit = 3, tip = true, cap = true });
            recipes.Add(new Recipe { id = "skinfrieze", title = "Golden Skin + friezes", blurb = $"Golden Skin, and every outside brick carries a frieze carving. Inside stays {KindName[baseKind]}.", ring = 3, inner = baseKind, retrofit = 3, tip = true, cap = true, friezeRing = true });
            if (baseKind < 3)
                recipes.Add(new Recipe { id = "allgold", title = "Solid gold", blurb = "Golden Skin with friezes, and every brick still to place is golden too, as soon as gold can be made.", ring = 3, inner = 3, retrofit = 3, tip = true, cap = true, friezeRing = true });
            recipes.Add(new Recipe { id = "max", title = "Everything", blurb = "Golden Skin with friezes; every brick still to place is golden and carved as soon as that can be done.", ring = 3, inner = 3, retrofit = 3, tip = true, cap = true, friezeRing = true, carveAll = true });

            var byId = new Dictionary<string, Recipe>();
            var seen = new Dictionary<string, Scenario>();     // by signature: plans that come out the same share a row
            var shown = new Dictionary<string, Scenario>();    // by recipe id: the row that stands for it
            bool Add(Scenario s, bool always = false)
            {
                string sig = Signature(s);
                if (seen.TryGetValue(sig, out Scenario twin) && !always) { shown[s.id] = twin; return false; }
                if (twin == null) seen[sig] = s;
                shown[s.id] = s;
                v.scenarios.Add(s);
                return true;
            }
            foreach (Recipe rc in recipes)
            {
                byId[rc.id] = rc;
                Add(Evaluate(q, r, rc, carved, scale), rc.id == "asnow");
            }

            // ---- the richest plan that still crowns inside each time tier ahead
            int slot = 0;
            foreach (KeyValuePair<PrestigeTimeTier, double> d in Deadlines(r, v.activeSeconds, v.crew, scale))
            {
                if (slot >= 2) break;
                string id = "fit" + slot++;
                Recipe fit = Fit(q, r, byId, carved, scale, d.Value / 60.0 * 0.95, id, d.Key);
                if (fit == null) continue;
                byId[id] = fit;
                Add(Evaluate(q, r, fit, carved, scale));
            }

            // ---- the least work that still reaches the best grade any plan reaches
            Recipe reach = Reach(q, r, byId, v.scenarios, carved, scale, out Scenario reached);
            if (reach != null)
            {
                byId[reach.id] = reach;
                Add(reached);
            }

            Scenario cur = v.scenarios[0];
            cur.current = true;
            double ranHours = v.activeSeconds / 3600.0;
            foreach (Scenario s in v.scenarios)
                if (s.minutes >= 0 && ranHours + s.minutes / 60.0 > 0.05) s.perHour = (long)Math.Round(s.total / (ranHours + s.minutes / 60.0));

            // ---- which plan to follow: the goal's pick, unless the player chose one from the list
            Scenario pick = Pick(v.scenarios, q.goal, r, scale, v.tierMult);
            if (pick != null) pick.goalPick = true;
            if (!string.IsNullOrEmpty(q.pin))
            {
                if (shown.TryGetValue(q.pin, out Scenario chosen)) { pick = chosen; v.pin = q.pin; }   // the row may be a twin that came out the same
                else v.pinMissing = true;
            }
            if (pick != null)
            {
                pick.best = true;
                if (v.crew > 1 && byId.TryGetValue(pick.id, out Recipe pr))
                {
                    Scenario solo = Evaluate(q.WithCrew(1), r, pr, carved, scale);
                    pick.soloTotal = solo.total;
                    pick.soloTier = solo.tier;
                    pick.soloTierMult = solo.tierMult;
                }
            }
            foreach (Scenario s in v.scenarios) if (!s.best) s.jobs = null;

            Objectives(q, r, v, grid, now, carved, cur, scale);
        }

        private static string Signature(Scenario s) => $"{s.total}|{s.need[0]}|{s.need[1]}|{s.need[2]}|{s.need[3]}|{s.chisel}|{s.carve}";

        private static Scenario Pick(List<Scenario> all, string goal, PrestigeRules r, double scale, double tierNow)
        {
            switch (goal)
            {
                case "speed":
                    return all.OrderBy(s => s.minutes).First();
                case "rank":
                {
                    // The cheapest plan that still reaches the best grade any plan reaches.
                    long bar = TopBar(all, r, scale, out _, out _);
                    return all.Where(s => s.total >= bar).OrderBy(s => s.minutes).First();
                }
                case "tier":
                {
                    // The richest plan that still crowns inside the time tier the team is in. When no plan makes that
                    // any more, inside the best tier a plan still reaches: the bonus is kept as far as it can be.
                    double keep = Math.Min(tierNow, all.Max(s => s.tierMult));
                    return all.Where(s => s.tierMult >= keep - 1e-6).OrderByDescending(s => s.total).First();
                }
                default:
                    return all.OrderByDescending(s => s.total).First();
            }
        }

        /// <summary>The best grade any of the plans reaches: its threshold, letter and name.</summary>
        private static long TopBar(List<Scenario> all, PrestigeRules r, double scale, out string grade, out string rank)
        {
            long top = all.Max(s => s.total), bar = 0;
            grade = null;
            rank = null;
            if (r.ranks != null)
                foreach (PrestigeRankDef d in r.ranks)
                {
                    if (d == null) continue;
                    long at = (long)Math.Round(d.minPrestige * scale);
                    if (at <= top && at >= bar) { bar = at; grade = d.grade; rank = d.title; }
                }
            return bar;
        }

        /// <summary>
        /// The shortest plan that still reaches the best grade within reach: plain bricks inside and the smallest
        /// step on the outside that gets there, tried from the cheapest up.
        /// </summary>
        private static Recipe Reach(LabInput q, PrestigeRules r, Dictionary<string, Recipe> byId, List<Scenario> all,
            Dictionary<long, PrestigeCarving> carved, double scale, out Scenario reached)
        {
            reached = null;
            long bar = TopBar(all, r, scale, out string grade, out string rank);
            if (bar <= 0) return null;
            Scenario quickest = all.Where(s => s.total >= bar).OrderBy(s => s.minutes).First();
            if (quickest.id == "fast") return null;                 // the plain rush gets there already

            var ladder = new List<Recipe>
            {
                new Recipe { title = "A golden capstone", ring = 0, inner = 0, cap = true },
                new Recipe { title = $"A Golden Tip (the top {r.goldenTipLayers} layers and the capstone in gold)", ring = 0, inner = 0, tip = true, cap = true },
            };
            foreach (string id in new[] { "out1", "mirror1", "out2", "mirror2", "out3", "mirror3", "skin", "skinfrieze" })
                if (byId.TryGetValue(id, out Recipe shell)) { Recipe c = shell.Clone(); c.inner = 0; ladder.Add(c); }

            Recipe best = null;
            foreach (Recipe c in ladder)
            {
                c.id = "reach";
                c.innerHi = -1;
                c.innerHiCount = 0;
                c.carveAll = false;
                Scenario s = Evaluate(q, r, c, carved, scale);
                if (s.total < bar) continue;
                if (reached != null && s.minutes >= reached.minutes) continue;
                best = c;
                reached = s;
            }
            if (best == null || quickest.minutes <= reached.minutes) { reached = null; return null; }
            string what = best.title;
            best.title = $"Shortest way to grade {grade}";
            best.blurb = $"{what}, plain bricks everywhere else: the least work that still reaches {rank}.";
            reached.title = best.title;
            reached.blurb = best.blurb;
            return best;
        }

        // ---------------------------------------------------------------- one plan

        /// <summary>
        /// Plays a plan forward: each layer from the inside out, every brick the best kind the plan wants that can be
        /// made by the time it is placed (polish, glaze and gold unlock as the pyramid grows). An edge brick that had
        /// to go in below the plan's kind is swapped later with the chisel; an inside brick stays what it is.
        /// </summary>
        private static Scenario Evaluate(LabInput q, PrestigeRules r, Recipe rc, Dictionary<long, PrestigeCarving> carved, double scale, bool score = true)
        {
            int n = q.half.Length;
            var s = new Scenario { id = rc.id, title = rc.title, blurb = rc.blurb, jobs = new List<LayerJob>() };
            PrestigeGrid grid = score ? new PrestigeGrid(q.half) : null;
            var added = new List<PrestigeCarving>();
            var dropped = new HashSet<long>();
            int quality = AvgQuality(q);
            double share = rc.keepCarveShare ? Math.Min(1, Math.Max(0, q.carveShare)) : 0;
            double carveCarry = 0;
            long hiLeft = rc.innerHi >= 0 ? rc.innerHiCount : 0;
            long count = q.placed;                              // bricks on the pyramid as the plan plays forward
            int last = StagePace.Length - 1;
            var needAt = new long[StagePace.Length, 4];         // bricks to make, by the stage of the run they fall in
            int waitKind = 0;

            for (int l = 0; l < n; l++)
            {
                int h = q.half[l], side = 2 * h + 1;
                bool tipLayer = rc.tip && l >= n - Math.Min(n, Math.Max(0, r.goldenTipLayers));
                bool isCap = l == n - 1;
                byte[] row = q.cells[l];
                var job = new LayerJob { layer = l, ringNow = -1 };
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int x = -h; x <= h; x++)
                    {
                        for (int z = -h; z <= h; z++)
                        {
                            bool ring = Math.Abs(x) == h || Math.Abs(z) == h;
                            if (ring != (pass == 1)) continue;          // inside first, edge last
                            byte k = row[(x + h) * side + (z + h)];
                            long key = Key(l, x, z);
                            bool fresh = false, later = false, carvedNow = false;
                            if (k == Empty)
                            {
                                int want = isCap ? (rc.cap ? 3 : rc.ring) : tipLayer ? 3 : ring ? rc.ring : rc.inner;
                                if (!ring && !tipLayer && hiLeft > 0) { want = rc.innerHi; hiLeft--; }
                                int can = want;
                                while (can > 0 && count < q.unlockAt[can]) can--;
                                if (can < want) waitKind = Math.Max(waitKind, want);
                                needAt[Stage(count), can]++;
                                s.need[can]++;
                                carvedNow = count >= q.carveAt;
                                count++;
                                fresh = true;
                                k = (byte)can;
                                if (ring)
                                {
                                    job.ringNew++;
                                    if (job.ringNow < 0) job.ringNow = can;
                                    job.ringKind = Math.Max(job.ringKind, want);
                                    if (can < want && rc.retrofit > 0)
                                    {
                                        // goes in as the best brick there is, comes out again once the plan's kind can be made
                                        k = (byte)want;
                                        needAt[last, want]++;
                                        s.need[want]++;
                                        s.chisel++;
                                        job.ringLater++;
                                        later = true;
                                    }
                                }
                                else job.inner[can]++;
                            }
                            else if (ring && rc.retrofit > 0 && (rc.retrofit == 3 ? k < 3 : k == 0))
                            {
                                int want = rc.retrofit == 3 ? 3 : Math.Max(1, rc.ring);
                                bool canNow = q.canMake[want];
                                if (!canNow) waitKind = Math.Max(waitKind, want);
                                k = (byte)want;
                                needAt[canNow ? Stage(count) : last, want]++;
                                s.need[want]++;
                                s.chisel++;
                                fresh = true;
                                later = !canNow;
                                carvedNow = canNow && q.canCarve;
                                if (canNow) job.ringSwap++; else job.ringLater++;
                                job.ringKind = Math.Max(job.ringKind, want);
                            }

                            bool hasCarving = carved.TryGetValue(key, out PrestigeCarving old);
                            if (ring && !isCap && rc.friezeRing && !(hasCarving && old.Frieze && !fresh))
                            {
                                if (!fresh)
                                {
                                    // a brick without a frieze has to come out to get a carved one in
                                    bool canNow = q.canCarve;
                                    needAt[canNow ? Stage(count) : last, k]++;
                                    s.need[k]++;
                                    s.chisel++;
                                    if (canNow) { job.ringSwap++; job.ringRecut++; } else job.ringLater++;
                                    job.ringKind = Math.Max(job.ringKind, k);
                                }
                                else if (!later && !carvedNow)
                                {
                                    // placed before anything could be carved: it is swapped for a carved brick later
                                    needAt[last, k]++;
                                    s.need[k]++;
                                    s.chisel++;
                                    job.ringLater++;
                                }
                                if (hasCarving) dropped.Add(key);
                                added.Add(new PrestigeCarving { Layer = l, X = x, Z = z, Quality = (byte)quality, Pattern = 8, Frieze = true, Canned = true, Author = "" });
                                s.carve++;
                                job.ringCarve++;
                            }
                            else if (fresh)
                            {
                                if (hasCarving) dropped.Add(key);       // the old brick's carving leaves with it
                                bool carve = rc.carveAll && (carvedNow || later);
                                if (!carve && share > 0 && !rc.carveAll) { carveCarry += share; if (carveCarry >= 1) { carveCarry -= 1; carve = true; } }
                                if (carve)
                                {
                                    added.Add(new PrestigeCarving { Layer = l, X = x, Z = z, Quality = (byte)quality, Pattern = (byte)(ring ? 8 : 1), Frieze = ring, Canned = true, Author = "" });
                                    if (rc.carveAll) s.carve++;
                                    if (rc.carveAll && !ring) job.innerCarve++;
                                }
                            }
                            grid?.Set(l, x, z, k);
                        }
                    }
                }
                if (job.ringNow < 0) job.ringNow = job.ringKind;
                if (job.ringNew + job.ringSwap + job.ringLater + job.ringCarve + job.inner.Sum() > 0) s.jobs.Add(job);
            }

            // ---- what has to be bought first, and what the plan waits for
            for (int k = 1; k < 4 && s.blocker == null; k++)
                if (s.need[k] > 0 && !q.canMake[k] && q.unlockAt[k] <= q.placed) s.blocker = q.makeBlocker[k] ?? $"No {KindName[k]} bricks yet";
            if (s.chisel > 0 && !q.canChisel && s.blocker == null && q.chiselAt <= q.placed) s.blocker = "Buy a Mason's Chisel";
            if (s.carve > 0 && !q.canCarve && s.blocker == null && q.carveAt <= q.placed) s.blocker = "Buy a Scribe's Bench";
            if (waitKind > 0 && q.unlockAt[waitKind] > q.placed)
                s.waits = $"{char.ToUpperInvariant(KindName[waitKind][0]) + KindName[waitKind].Substring(1)} bricks unlock at {q.unlockAt[waitKind]:N0} bricks placed";

            // ---- time: making and laying the bricks plus chiselling. Carving runs beside it and only counts
            //      when it is the slower of the two.
            double minutes = 0;
            for (int st = 0; st < StagePace.Length; st++)
                for (int k = 0; k < 4; k++)
                {
                    if (needAt[st, k] == 0) continue;
                    double rate = RateOf(q, k, st, out bool rough);
                    if (rough) s.roughTime = true;
                    minutes += needAt[st, k] / rate;
                }
            minutes += s.chisel * q.chiselSeconds / 60.0;
            s.buildMinutes = Math.Round(minutes, 1);
            if (s.carve > 0)
            {
                double perMin = q.carvePerMin;
                if (perMin <= 0.01) { perMin = Math.Max(1, q.carveDefault); s.roughTime = true; }
                s.carveMinutes = Math.Round(s.carve / perMin, 1);
                minutes = Math.Max(minutes, s.carve / perMin);
            }
            s.minutes = minutes;

            // ---- score it as if it were finished that much later
            PrestigeInputs inp = q.inputs;
            inp.ActiveSeconds = q.inputs.ActiveSeconds + minutes * 60;
            Tier(r, inp.ActiveSeconds, Math.Max(1, inp.CrewSize), scale, out _, out PrestigeTimeTier tier, out _, out _);
            if (tier != null) { s.tier = tier.title; s.tierMult = R(tier.multiplier); }
            if (!score) return s;

            var carvings = new List<PrestigeCarving>(q.carvings.Count + added.Count);
            foreach (PrestigeCarving c in q.carvings) if (!dropped.Contains(Key(c.Layer, c.X, c.Z))) carvings.Add(c);
            carvings.AddRange(added);
            inp.Carvings = carvings;
            inp.CapKind = grid.Get(n - 1, 0, 0) <= 3 ? grid.Get(n - 1, 0, 0) : -1;
            long[] src = (long[])(q.inputs.SourceCounts ?? new long[PrestigeSource.Count]).Clone();
            long had = src.Sum(), extra = s.need.Sum();
            if (had > 0) for (int i = 0; i < src.Length; i++) src[i] += (long)Math.Round(extra * (double)src[i] / had);
            else src[PrestigeSource.Hand] += extra;
            inp.SourceCounts = src;
            PrestigeReport rep = PrestigeScorer.Compute(grid, inp, r);
            s.total = rep.Total;
            s.grade = rep.Grade;
            s.rank = rep.Rank;
            return s;
        }

        /// <summary>
        /// The most ambitious outside that still fits the time left in a tier with plain bricks inside, then as many
        /// inside bricks of the best kind as the spare minutes pay for (the next ones to be placed, so a tight clock
        /// can still fall back on plain).
        /// </summary>
        private static Recipe Fit(LabInput q, PrestigeRules r, Dictionary<string, Recipe> byId, Dictionary<long, PrestigeCarving> carved,
            double scale, double minutesLeft, string id, PrestigeTimeTier tier)
        {
            if (minutesLeft <= 1) return null;
            foreach (string shellId in new[] { "skinfrieze", "skin", "mirror3", "out3", "mirror2", "out2", "mirror1", "out1" })
            {
                if (!byId.TryGetValue(shellId, out Recipe shell)) continue;
                Recipe c = shell.Clone();
                c.id = id;
                c.inner = 0;
                c.innerHi = -1;
                c.innerHiCount = 0;
                c.carveAll = false;
                Scenario s = Evaluate(q, r, c, carved, scale, false);
                if (s.minutes > minutesLeft) continue;

                // as many of the next inside bricks in gold as the spare time pays for
                long room = s.jobs.Sum(j => (long)j.inner[0]), lo = 0, hi = room;
                c.innerHi = 3;
                while (lo < hi)
                {
                    long mid = (lo + hi + 1) / 2;
                    c.innerHiCount = mid;
                    if (Evaluate(q, r, c, carved, scale, false).minutes <= minutesLeft) lo = mid; else hi = mid - 1;
                }
                c.innerHiCount = lo;
                if (lo == 0) c.innerHi = -1;
                string window = $"{tier.title} (x{tier.multiplier:0.##})";
                c.title = $"{shell.title}, in time for x{tier.multiplier:0.##}";
                c.blurb = room == 0 ? $"{shell.title}: it fits before {window} runs out."
                    : lo >= room ? $"{shell.title} with the best brick you can make in every inside cell: all of it still fits before {window} runs out."
                    : lo > 0 ? $"{shell.title}; the next {lo:N0} inside bricks as good as you can make them (golden once you can), the last {room - lo:N0} plain. The most that still crowns inside {window}."
                    : $"{shell.title} with plain bricks inside: what fits before {window} runs out.";
                return c;
            }
            return null;
        }

        /// <summary>Bricks of a kind per minute in a stage of the run: the team's own rate, and for the stages ahead at least the usual pace.</summary>
        private static double RateOf(LabInput q, int k, int stage, out bool rough)
        {
            int crew = Math.Max(1, q.inputs.CrewSize);
            double usual = StagePace[stage] * Math.Pow(crew / 2.0, 0.75) * Rel[k];
            double own = q.ratePerMin[k];
            rough = own <= 0.01;
            if (rough)
            {
                for (int j = 0; j < 4; j++)
                    if (q.ratePerMin[j] > 0.01) own = Math.Max(own, q.ratePerMin[j] / Rel[j] * Rel[k]);
                if (own <= 0.01 && q.anyRatePerMin > 0.01) own = q.anyRatePerMin / Rel[Math.Min(3, Math.Max(0, q.baselineKind))] * Rel[k];
            }
            if (own <= 0.01) return usual;
            return stage <= Stage(q.placed) ? own : Math.Max(own, usual);
        }

        /// <summary>Every time tier that still has an end ahead, with the active seconds left in it for this crew.</summary>
        private static List<KeyValuePair<PrestigeTimeTier, double>> Deadlines(PrestigeRules r, double activeSeconds, int crew, double scale)
        {
            var list = new List<KeyValuePair<PrestigeTimeTier, double>>();
            if (r.timeTiers == null) return list;
            double perActiveHour = Math.Pow(Math.Max(1, crew) / Math.Max(1.0, r.crewReference), r.crewExponent) / scale;
            if (perActiveHour <= 0) return list;
            for (int i = 0; i + 1 < r.timeTiers.Count; i++)
            {
                PrestigeTimeTier t = r.timeTiers[i];
                if (t == null) continue;
                double left = t.maxHours / perActiveHour * 3600 - activeSeconds;
                if (left > 0) list.Add(new KeyValuePair<PrestigeTimeTier, double>(t, left));
            }
            return list;
        }

        /// <summary>The kind most of the layer in work is made of (the layer below while it is still empty).</summary>
        private static int Dominant(LabInput q)
        {
            for (int l = Math.Min(q.half.Length - 1, Math.Max(0, q.currentLayer)); l >= 0; l--)
            {
                int[] count = new int[4];
                foreach (byte k in q.cells[l]) if (k <= 3) count[k]++;
                if (count.Sum() > 0) return Array.IndexOf(count, count.Max());
            }
            return 0;
        }

        private static double R(float f) => Math.Round(f, 3);

        private static void Rules(PrestigeRules r, PrestigeView v, double scale)
        {
            var rv = new RulesView
            {
                kindPoints = r.kindPoints, ringPerCell = new[] { r.ringPolishedPerCell, r.ringGlazedPerCell, r.ringGoldenPerCell },
                ringFlat = r.ringFlat, skinPoints = r.goldenSkinPoints, skinMult = R(r.goldenSkinMultiplier), mirrorPoints = r.mirrorPoints,
                mirrorMult = R(r.mirrorMultiplier), tipPoints = r.goldenTipPoints, tipMult = R(r.goldenTipMultiplier), tipLayers = r.goldenTipLayers,
                capPoints = r.gildedCapPoints, plainCapPoints = r.plainCapPoints, galleryPerQuality = r.galleryPerQuality,
                carvedRingPerCell = r.carvedRingPerCell, friezeFactor = R(r.friezeRingFactor), friezeRunPerCell = r.friezeRunPerCell,
            };
            if (r.timeTiers != null)
            {
                double perActiveHour = Math.Pow(Math.Max(1, v.crew) / Math.Max(1.0, r.crewReference), r.crewExponent) / scale;
                for (int i = 0; i < r.timeTiers.Count; i++)
                {
                    PrestigeTimeTier t = r.timeTiers[i];
                    if (t == null) continue;
                    var tv = new TierView { title = t.title, mult = R(t.multiplier), now = t.title == v.tier };
                    if (i + 1 < r.timeTiers.Count && perActiveHour > 0)
                    {
                        tv.endsAtHours = t.maxHours / perActiveHour;
                        tv.left = Math.Max(0, tv.endsAtHours * 3600 - v.activeSeconds);
                    }
                    rv.tiers.Add(tv);
                }
            }
            if (r.ranks != null)
                foreach (PrestigeRankDef d in r.ranks.Where(x => x != null).OrderBy(x => x.minPrestige))
                    rv.ranks.Add(new RankView { grade = d.grade, title = d.title, at = (long)Math.Round(d.minPrestige * scale) });
            v.rules = rv;
        }
    }
}
