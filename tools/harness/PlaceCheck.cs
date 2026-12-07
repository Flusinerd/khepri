using System;
using System.Collections.Generic;
using System.Linq;

namespace Khepri
{
    /// <summary>
    /// Offline check of the placing guard's rules (Khepri/PlaceRules.cs): fixed cases with a known answer, then the
    /// rules the followed plan of the loaded state turns into.
    /// </summary>
    internal static class PlaceCheck
    {
        private static readonly HeldBrick Plain = new HeldBrick { kind = 0 };
        private static readonly HeldBrick Polished = new HeldBrick { kind = 1 };
        private static readonly HeldBrick Glazed = new HeldBrick { kind = 2 };
        private static readonly HeldBrick Golden = new HeldBrick { kind = 3 };
        private static readonly HeldBrick GoldenCarved = new HeldBrick { kind = 3, carved = true };
        private static readonly HeldBrick GoldenFrieze = new HeldBrick { kind = 3, carved = true, frieze = true };
        private static readonly HeldBrick PolishedFrieze = new HeldBrick { kind = 1, carved = true, frieze = true };

        private static int _checks, _failed;

        private static void Expect(bool ok, string what)
        {
            _checks++;
            if (ok) return;
            _failed++;
            Console.WriteLine("  FAILED: " + what);
        }

        private static bool _friezeOnly = true;    // the fixed cases below were written for friezes only; F turns it off

        private static PlacePlan Plan(bool canCarve, bool strict, params LayerJob[] jobs) => Plan(canCarve, strict, 3, jobs);

        /// <summary>bestNow = the best kind the crew can make in this test.</summary>
        private static PlacePlan Plan(bool canCarve, bool strict, int bestNow, params LayerJob[] jobs)
        {
            var v = new PrestigeView { ready = true, layers = 10, canCarve = canCarve, canMake = new[] { true, bestNow >= 1, bestNow >= 2, bestNow >= 3 } };
            v.scenarios.Add(new Scenario { id = "other", title = "Not this one" });
            v.scenarios.Add(new Scenario { id = "test", title = "Test plan", best = true, jobs = jobs.ToList() });
            return PlacePlan.From(v, strict, _friezeOnly);
        }

        /// <summary>The best brick for a cell out of the given hands, as the bot picks it (-1 = none belongs there).</summary>
        private static int Pick(PlacePlan p, int layer, Zone zone, params HeldBrick[] hands)
        {
            int best = -1, score = 0;
            for (int i = 0; i < hands.Length; i++)
            {
                int s = p.Fit(layer, zone, hands[i]);
                if (s > score) { score = s; best = i; }
            }
            return best;
        }

        /// <summary>Returns the number of failed checks.</summary>
        public static int Run(PrestigeView view)
        {
            _checks = _failed = 0;

            // A: golden edges with friezes, polished inside, carving unlocked
            var frieze = new LayerJob { layer = 5, ringNew = 10, ringNow = 3, ringKind = 3, ringCarve = 10 };
            frieze.inner[1] = 40;
            // D: a finished layer whose edge is swapped to gold
            var swap = new LayerJob { layer = 2, ringSwap = 8, ringKind = 3, ringNow = 3 };
            // C: golden edge planned, gold still locked: polished goes in now and is swapped later
            var locked = new LayerJob { layer = 6, ringNew = 10, ringNow = 1, ringKind = 3, ringLater = 10 };
            locked.inner[0] = 30;

            PlacePlan a = Plan(true, true, frieze, swap, locked);
            Expect(a != null && a.title == "Test plan", "the plan marked best is the one followed");
            Expect(a.friezeKind == 3, "golden friezes are kept for the edge");
            Expect(a.Fit(5, Zone.Ring, Plain) == 0, "A edge rejects plain");
            Expect(a.Fit(5, Zone.Ring, Golden) == 0, "A edge rejects uncarved golden");
            Expect(a.Fit(5, Zone.Ring, GoldenCarved) == 0, "A edge rejects a golden carving that is no frieze");
            Expect(a.Fit(5, Zone.Ring, GoldenFrieze) > 0, "A edge takes a golden frieze");
            Expect(a.Fit(5, Zone.Inner, Polished) > 0, "A inside takes polished");
            Expect(a.Fit(5, Zone.Inner, GoldenFrieze) == 0, "A inside rejects a golden frieze (kept for an edge)");
            Expect(a.Fit(5, Zone.Inner, Golden) == 0, "A inside rejects golden while strict");
            Expect(a.Fit(5, Zone.Inner, Plain) == 0, "A inside rejects plain: strict follows the plan exactly");
            Expect(Pick(a, 5, Zone.Inner, Plain, Polished) == 1, "A inside picks the plan's polished before plain");
            Expect(a.Fit(5, Zone.Inner, PolishedFrieze) > 0, "A inside takes a polished frieze (no edge wants it)");
            Expect(a.Fit(5, Zone.Inner, Glazed) == 0, "A inside rejects glazed: not in the plan");
            Expect(Pick(a, 5, Zone.Inner, Glazed, Polished) == 1, "A inside still picks the plan's kind before a spare one");
            Expect(a.Fit(6, Zone.Inner, Polished) == 0, "C inside rejects polished: the plan lays it on that edge");
            Expect(Pick(a, 5, Zone.Ring, Golden, GoldenFrieze, Polished) == 1, "A edge picks the frieze out of the hands");
            Expect(Pick(a, 5, Zone.Inner, Golden, GoldenFrieze, Polished) == 2, "A inside picks the polished brick out of the hands");
            Expect(Pick(a, 5, Zone.Ring, Golden, Polished) == -1, "A edge holds back without a frieze");
            Expect(a.Wants(5, Zone.Ring) == "golden frieze bricks", "A edge in words: " + a.Wants(5, Zone.Ring));
            Expect(a.Wants(5, Zone.Inner) == "40 more polished bricks, no friezes", "A inside in words: " + a.Wants(5, Zone.Inner));

            PlacePlan loose = Plan(true, false, frieze, swap, locked);
            Expect(loose.Fit(5, Zone.Inner, Golden) > 0, "not strict: inside takes golden");
            Expect(loose.Fit(5, Zone.Inner, GoldenFrieze) == 0, "not strict: a golden frieze still stays out of the inside");
            Expect(Pick(loose, 5, Zone.Inner, Golden, Polished) == 1, "not strict: the plan's kind is still picked first");
            Expect(loose.Fit(5, Zone.Inner, Plain) > 0, "not strict: inside takes plain");

            PlacePlan noCarve = Plan(false, true, frieze, swap, locked);
            Expect(noCarve.Fit(5, Zone.Ring, Golden) > 0, "B before carving unlocks, the edge takes uncarved golden");
            Expect(noCarve.Fit(5, Zone.Ring, Polished) == 0, "B the edge still rejects polished");

            Expect(a.Fit(6, Zone.Ring, Polished) > 0, "C edge takes polished while gold is locked");
            Expect(a.Fit(6, Zone.Ring, Plain) == 0, "C edge rejects plain");
            Expect(a.Fit(6, Zone.Hole, Polished) > 0, "C a hole takes polished while gold is locked");
            Expect(Pick(a, 6, Zone.Ring, Glazed, Polished) == 1, "C edge picks the kind the plan lays now, not a better one");
            Expect(a.Fit(6, Zone.Inner, Plain) > 0, "C inside takes plain");

            Expect(a.Fit(2, Zone.Hole, Golden) > 0, "D a swap hole takes golden");
            Expect(a.Fit(2, Zone.Hole, Polished) == 0, "D a swap hole rejects polished");
            Expect(a.Fit(2, Zone.Inner, Plain) > 0, "D nothing asked inside: plain passes");
            Expect(a.Fit(2, Zone.Inner, GoldenFrieze) == 0, "D a golden frieze stays out of any inside");

            Expect(a.Fit(9, Zone.Ring, Plain) > 0 && a.Fit(9, Zone.Inner, Plain) > 0, "E a layer the plan asks nothing of takes anything");

            // G: the plan counts on gold nobody can make yet (the station is not bought)
            var gold = new LayerJob { layer = 4, ringNew = 8, ringNow = 3, ringKind = 3 };
            gold.inner[3] = 50;
            PlacePlan g = Plan(true, true, 1, gold);
            Expect(g.bestNow == 1, "G polished is the best the crew can make");
            Expect(g.Fit(4, Zone.Inner, Polished) == 0 && g.Fit(4, Zone.Inner, Plain) == 0, "G strict: inside waits for the plan's gold");
            PlacePlan gLoose = Plan(true, false, 1, gold);
            Expect(gLoose.Fit(4, Zone.Inner, Polished) > 0 && gLoose.Fit(4, Zone.Inner, Plain) > 0, "G not strict: inside takes what there is");
            Expect(Pick(gLoose, 4, Zone.Inner, Plain, Polished) == 1, "G not strict: polished before plain");
            Expect(g.Fit(4, Zone.Ring, Polished) == 0, "G the edge stays strict");
            Expect(g.Wants(4, Zone.Ring) == "golden bricks (cannot be made yet)", "G edge in words: " + g.Wants(4, Zone.Ring));
            Expect(g.Wants(4, Zone.Inner) == "50 more golden bricks", "G inside in words: " + g.Wants(4, Zone.Inner));
            Expect(Pick(Plan(true, true, 3, gold), 4, Zone.Inner, Polished, Golden) == 1, "G once gold can be made, it is picked before polished");
            // H: polishing researched, the plan puts polished inside layer one
            var first = new LayerJob { layer = 0, ringNew = 12, ringNow = 1, ringKind = 1 };
            first.inner[1] = 60;
            PlacePlan h = Plan(false, true, 1, first);
            Expect(h.Fit(0, Zone.Inner, Plain) == 0, "H strict: layer one inside keeps to the plan's polished");
            Expect(Plan(false, false, 1, first).Fit(0, Zone.Inner, Plain) > 0, "H not strict: layer one inside takes plain");
            Expect(h.Fit(0, Zone.Ring, Plain) == 0, "H layer one edge still wants polished");
            // Q: the plan's counts. Layer one: 300 plain until polishing unlocks, polished after; fast placing must not run over.
            var count = new LayerJob { layer = 0, ringNew = 200, ringNow = 1, ringKind = 1 };
            count.inner[0] = 3;
            count.inner[1] = 2000;
            PlacePlan q = Plan(false, true, 0, count);
            int spentPlain = 0;
            q.spent = (l, k) => l == 0 && k == 0 ? spentPlain : 0;
            Expect(q.Fit(0, Zone.Inner, Plain) > 0, "Q plain goes in while the plan has plain cells left");
            Expect(q.Fit(0, Zone.Inner, Plain, 3) == 0, "Q a glove's extra bricks count against the plan too");
            spentPlain = 3;
            Expect(q.Fit(0, Zone.Inner, Plain) == 0, "Q the 300th plain brick is the last");
            Expect(q.Fit(0, Zone.Inner, Polished) > 0, "Q polished still goes in");
            Expect(q.Wants(0, Zone.Inner) == $"{2000:N0} more polished bricks", "Q inside in words: " + q.Wants(0, Zone.Inner));
            spentPlain = 1;
            Expect(q.Wants(0, Zone.Inner) == $"{2000:N0} more polished or 2 more plain bricks", "Q inside with plain left: " + q.Wants(0, Zone.Inner));
            Expect(Plan(false, false, 0, count).Fit(0, Zone.Inner, Plain) > 0, "Q not strict: plain still passes");

            // F: friezes first, not only (the default): chiselled holes on a frieze edge take the plan's kind without one
            _friezeOnly = false;
            var bottom = new LayerJob { layer = 0, ringNew = 51, ringSwap = 138, ringCarve = 189, ringKind = 3, ringNow = 3 };
            PlacePlan f = Plan(true, true, bottom);
            Expect(f.Fit(0, Zone.Hole, Golden) > 0, "F a hole on a frieze edge takes uncarved golden");
            Expect(f.Fit(0, Zone.Ring, Golden) > 0, "F the frieze edge takes uncarved golden");
            Expect(f.Fit(0, Zone.Hole, Polished) == 0, "F the hole still rejects polished");
            Expect(Pick(f, 0, Zone.Hole, Golden, GoldenFrieze) == 1, "F a golden frieze goes first");
            Expect(Pick(f, 0, Zone.Hole, Polished, Golden) == 1, "F golden goes in without a frieze in the hands");
            Expect(f.Wants(0, Zone.Hole) == "golden bricks, friezes first", "F hole in words: " + f.Wants(0, Zone.Hole));
            _friezeOnly = true;
            Expect(Plan(true, true, bottom).Fit(0, Zone.Hole, Golden) == 0, "F friezes only: uncarved golden stays out");

            // E: gold edges, alone and with friezes only. The plan's edge here is glazed, so a glazed frieze would pass without it.
            var glazedEdge = new LayerJob { layer = 0, ringNew = 51, ringCarve = 51, ringKind = 2, ringNow = 2, inner = new[] { 0, 0, 40, 60 }, innerCarve = 0 };
            var ge = new PrestigeView { ready = true, layers = 10, canCarve = true, canMake = new[] { true, true, true, true } };
            ge.scenarios.Add(new Scenario { id = "test", title = "Test plan", best = true, jobs = new List<LayerJob> { glazedEdge } });
            var GlazedFrieze = new HeldBrick { kind = 2, carved = true, frieze = true };
            PlacePlan e0 = PlacePlan.From(ge, true, false, false), e1 = PlacePlan.From(ge, true, true, true), e2 = PlacePlan.From(ge, true, false, true);
            Expect(e0.Fit(0, Zone.Ring, GlazedFrieze) > 0, "E off: a glazed frieze goes on a glazed edge");
            Expect(e2.Fit(0, Zone.Ring, GlazedFrieze) == 0 && e2.Fit(0, Zone.Hole, GlazedFrieze) == 0, "E on: no glazed frieze on the edge or in a hole");
            Expect(e2.Fit(0, Zone.Ring, Glazed) == 0, "E on: no glazed brick on the edge");
            Expect(e2.Fit(0, Zone.Ring, Golden) > 0 && e2.Fit(0, Zone.Ring, GoldenFrieze) > 0, "E on: golden and golden friezes go on the edge");
            Expect(Pick(e2, 0, Zone.Ring, Golden, GoldenFrieze) == 1, "E on: a golden frieze goes first");
            Expect(e2.Fit(0, Zone.Inner, Golden) > 0, "E on: golden still goes inside where the plan puts it");
            Expect(e0.Fit(0, Zone.Inner, GlazedFrieze) == 0 && e2.Fit(0, Zone.Inner, GlazedFrieze) > 0, "E on: a glazed frieze is no longer kept for the edge, it may go inside");
            Expect(e2.Fit(0, Zone.Inner, GoldenFrieze) == 0, "E on: golden friezes are still kept for the edge");
            Expect(e1.Fit(0, Zone.Ring, Golden) == 0 && e1.Fit(0, Zone.Ring, GoldenFrieze) > 0, "E on with friezes only: golden friezes only on the edge");
            Expect(e2.Fit(5, Zone.Ring, Glazed) == 0 && e2.Fit(5, Zone.Ring, Golden) > 0, "E on: a layer the plan asks nothing of has golden edges too");
            Expect(e1.Wants(0, Zone.Ring) == "golden frieze bricks", "E edge in words: " + e1.Wants(0, Zone.Ring));
            Expect(e2.Wants(0, Zone.Inner).EndsWith(", no golden friezes"), "E inside in words: " + e2.Wants(0, Zone.Inner));

            Expect(Plan(true, true) != null && Plan(true, true).Fit(0, Zone.Ring, Plain) > 0, "an empty plan holds nothing back");
            Expect(PlacePlan.From(null, true) == null && PlacePlan.From(new PrestigeView(), true) == null, "no view, no plan");

            Console.WriteLine($"PLACING  fixed cases: {_checks - _failed}/{_checks} ok");

            // ---- the loaded state
            PlacePlan p = PlacePlan.From(view, true);
            if (p == null) { Console.WriteLine("  no plan to follow in this state"); return _failed; }
            Console.WriteLine($"  following \"{p.title}\"  carving {(p.canCarve ? "unlocked" : "locked")}  friezes kept from kind {p.friezeKind}");
            HeldBrick[] hands = { Plain, Polished, Glazed, Golden, GoldenCarved, GoldenFrieze };
            string[] names = { "plain", "polished", "glazed", "golden", "golden carved", "golden frieze" };
            var shown = new HashSet<string>();
            for (int l = 0; l < p.layers.Length; l++)
            {
                LayerWant w = p.layers[l];
                if (w == null) continue;
                foreach (Zone z in new[] { Zone.Inner, Zone.Ring, Zone.Hole })
                {
                    if (z == Zone.Inner && w.innerMask == 0 || z == Zone.Ring && w.ringMin < 0 || z == Zone.Hole && w.holeMin < 0) continue;
                    var fits = new List<string>();
                    for (int i = 0; i < hands.Length; i++) if (p.Fit(l, z, hands[i]) > 0) fits.Add(names[i]);
                    int pick = Pick(p, l, z, hands);
                    string line = $"{PlacePlan.ZoneName(z),-6} takes {p.Wants(l, z)}  |  fits: {string.Join(", ", fits)}  |  first pick: {(pick < 0 ? "none" : names[pick])}";
                    if (shown.Add(line)) Console.WriteLine($"  from layer {l + 1,2}: {line}");

                    // Whatever the plan is, these hold.
                    Expect(fits.Count > 0, $"layer {l + 1} {z}: something fits");
                    if (z != Zone.Inner && w.ringFrieze && p.canCarve && p.friezeOnly) Expect(p.Fit(l, z, Golden) == 0, $"layer {l + 1} {z}: no uncarved brick on a frieze edge");
                    if (z != Zone.Inner && w.ringFrieze && p.canCarve && (z == Zone.Hole ? w.holeMin : w.ringMin) == 3) Expect(pick < 0 || hands[pick].frieze, $"layer {l + 1} {z}: a frieze goes first on a frieze edge");
                    if (z == Zone.Inner && p.friezeKind >= 0) Expect(p.Fit(l, z, GoldenFrieze) == 0, $"layer {l + 1}: no golden frieze inside");
                    if (z != Zone.Inner) Expect(p.Fit(l, z, new HeldBrick { kind = (z == Zone.Hole ? w.holeMin : w.ringMin) - 1 }) == 0 || (z == Zone.Hole ? w.holeMin : w.ringMin) == 0, $"layer {l + 1} {z}: nothing below the plan's kind");
                }
            }
            Console.WriteLine($"  all checks: {_checks - _failed}/{_checks} ok");
            return _failed;
        }
    }
}
