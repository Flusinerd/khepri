using System.Collections.Generic;
using System.Linq;

namespace Khepri
{
    /// <summary>Where a cell sits in its layer, as far as placing cares.</summary>
    internal enum Zone { Inner = 0, Ring = 1, Hole = 2 }

    /// <summary>One brick in the hands, as the rules see it.</summary>
    internal struct HeldBrick
    {
        public int kind;            // 0 plain, 1 polished, 2 glazed, 3 golden
        public bool carved, frieze;
    }

    /// <summary>What the followed plan asks of the cells of one layer, boiled down for placing.</summary>
    internal sealed class LayerWant
    {
        public int innerMask;       // kinds the plan puts inside this layer, one bit per kind (0 = it says nothing)
        public int[] innerLeft = new int[4];   // inside bricks of each kind the plan still places here, as it was scored
        public bool innerCarved;    // the plan carves the inside bricks of this layer
        public int ringMin = -1;    // lowest kind a new edge brick may be (-1 = the plan places none)
        public int ringBest;        // the kind the edge has in the end
        public int holeMin = -1;    // lowest kind a refilled hole may be (-1 = the plan swaps nothing here)
        public bool ringFrieze;     // edge bricks carry a frieze
    }

    /// <summary>
    /// The followed plan as a rule for placing by hand: does this brick belong in that cell? Plain data and no game
    /// types, so the offline harness runs the same code.
    /// </summary>
    internal sealed class PlacePlan
    {
        private static readonly string[] Kind = { "plain", "polished", "glazed", "golden" };

        public string title;
        public bool canCarve;
        public bool strictInside = true;
        public bool friezeOnly;             // a frieze edge takes nothing but friezes (off: friezes first, the plan's kind without one passes)
        public bool goldEdgeOnly;           // edges and their holes take golden bricks only (a glazed frieze stays off); gold still goes inside
        public int friezeKind = -1;         // frieze bricks of this kind or better are kept for an edge (-1 = no edge wants friezes)
        public int usedMask;                // kinds the plan has a cell for somewhere, one bit per kind
        public int bestNow = 3;             // the best kind the crew can make right now
        public LayerWant[] layers;          // by layer index; null = the plan asks nothing more of that layer
        /// <summary>
        /// Inside bricks of a kind placed in a layer since the plan was scored (layer, kind) → count; null = none
        /// counted. With Strict the plan's counts hold: once a kind's count is used up, that kind stays out.
        /// </summary>
        public System.Func<int, int, int> spent;

        /// <summary>Null while there is no plan to follow.</summary>
        public static PlacePlan From(PrestigeView pv, bool strictInside, bool friezeOnly = false, bool goldEdgeOnly = false)
        {
            Scenario best = pv != null && pv.ready ? pv.scenarios.FirstOrDefault(x => x.best) : null;
            if (best == null || best.jobs == null || pv.layers <= 0) return null;
            var p = new PlacePlan { title = best.title, canCarve = pv.canCarve, strictInside = strictInside, friezeOnly = friezeOnly, goldEdgeOnly = goldEdgeOnly, layers = new LayerWant[pv.layers] };
            if (pv.canMake != null && pv.canMake.Length >= 4)
                while (p.bestNow > 0 && !pv.canMake[p.bestNow]) p.bestNow--;
            foreach (LayerJob j in best.jobs)
            {
                if (j.layer < 0 || j.layer >= p.layers.Length) continue;
                var w = new LayerWant { ringBest = j.ringKind, ringFrieze = j.ringCarve > 0, innerCarved = j.innerCarve > 0 };
                for (int k = 0; k < 4; k++) { w.innerLeft[k] = j.inner[k]; if (j.inner[k] > 0) w.innerMask |= 1 << k; }
                if (j.ringNew > 0) w.ringMin = System.Math.Max(0, j.ringNow);
                p.usedMask |= w.innerMask;
                if (j.ringNew > 0) p.usedMask |= 1 << w.ringMin;
                if (j.ringNew + j.ringSwap + j.ringLater > 0) p.usedMask |= 1 << System.Math.Min(3, System.Math.Max(0, j.ringKind));
                // A hole is refilled with the plan's edge kind where it swaps now; where the swap has to wait (kind or
                // carving still locked) or the ring is still being laid, with what its new edge bricks go in as.
                if (j.ringSwap > 0) w.holeMin = j.ringKind;
                else if (j.ringNew + j.ringLater > 0) w.holeMin = System.Math.Max(0, j.ringNow);
                if (w.ringFrieze)
                {
                    int need = w.ringMin >= 0 ? w.ringMin : w.holeMin;
                    if (need >= 0 && (p.friezeKind < 0 || need < p.friezeKind)) p.friezeKind = need;
                }
                p.layers[j.layer] = w;
            }
            return p;
        }

        /// <summary>
        /// How well a brick fits a cell: 0 = it does not belong there, otherwise higher is the better choice among the
        /// bricks in the hands.
        /// </summary>
        public int Fit(int layer, Zone zone, HeldBrick b, int extra = 0)
        {
            if (goldEdgeOnly && zone != Zone.Inner && b.kind < 3) return 0;    // edges are golden only
            LayerWant w = layers != null && layer >= 0 && layer < layers.Length ? layers[layer] : null;
            if (w == null) return 10 + b.kind;                                  // nothing asked there: anything goes
            if (zone != Zone.Inner)
            {
                int min = zone == Zone.Hole ? w.holeMin : w.ringMin;
                if (min < 0) return 10 + b.kind;
                if (b.kind < min) return 0;
                // The edge is all friezes in the end. Friezes only: nothing else goes on. Otherwise a brick of the
                // plan's kind without one still fills the hole (it is recut later); a frieze in the hands goes first.
                if (w.ringFrieze && canCarve && !b.frieze && friezeOnly) return 0;
                // The kind the plan names first: no gold where polished is asked while something closer is in the hands.
                int score = 100 - 10 * (b.kind - min);
                if (b.frieze) score += 5; else if (b.carved) score += 2;       // a carving pays more on the edge than inside
                return score;
            }

            if (Reserved(b)) return 0;                                          // kept for an edge
            if (w.innerMask == 0) return 10 + b.kind;
            // Strict follows the plan exactly: its kinds, and no more of each than it places here.
            bool listed = (w.innerMask & (1 << b.kind)) != 0 && Left(layer, w, b.kind) - extra > 0;
            if (!listed && strictInside) return 0;
            int s = listed ? 100 : 40 + b.kind;
            if (w.innerCarved == b.carved) s += 5;                              // carved inside only where the plan carves it
            return s;
        }

        /// <summary>Inside bricks of this kind the plan still has a cell for in the layer, after what went in since it was scored.</summary>
        public int Left(int layer, LayerWant w, int kind) => w.innerLeft[kind] - (spent != null ? System.Math.Max(0, spent(layer, kind)) : 0);

        /// <summary>A frieze brick the plan needs on an edge: it does not go inside.</summary>
        private bool Reserved(HeldBrick b) => b.frieze && friezeKind >= 0 && b.kind >= (goldEdgeOnly ? 3 : friezeKind);

        /// <summary>What a cell takes, in words: "golden frieze bricks", "glazed or golden bricks".</summary>
        public string Wants(int layer, Zone zone)
        {
            LayerWant w = layers != null && layer >= 0 && layer < layers.Length ? layers[layer] : null;
            if (w == null) return zone != Zone.Inner && goldEdgeOnly ? "golden bricks" : "any brick";
            if (zone != Zone.Inner)
            {
                int min = zone == Zone.Hole ? w.holeMin : w.ringMin;
                if (goldEdgeOnly) min = 3;
                if (min < 0) return "any brick";
                string frieze = w.ringFrieze && canCarve && friezeOnly ? " frieze" : "";
                string edge = min >= 3 ? $"golden{frieze} bricks" : $"{Kind[min]}{frieze} bricks or better";
                if (w.ringFrieze && canCarve && !friezeOnly) edge += ", friezes first";
                return min > bestNow ? edge + " (cannot be made yet)" : edge;
            }
            if (w.innerMask == 0) return "any brick";
            var kinds = new List<string>();
            for (int k = 3; k >= 0; k--)
            {
                if ((w.innerMask & (1 << k)) == 0) continue;
                int left = Left(layer, w, k);
                if (!strictInside) kinds.Add(Kind[k]);
                else if (left > 0) kinds.Add($"{left:N0} more {Kind[k]}");
            }
            if (kinds.Count == 0) return "nothing more: the plan's bricks for this inside are in";
            string list = string.Join(" or ", kinds) + " bricks";
            if (!strictInside) list += " (others pass)";
            return friezeKind >= 0 ? list + (goldEdgeOnly ? ", no golden friezes" : ", no friezes") : list;
        }

        public static string ZoneName(Zone z) => z == Zone.Ring ? "edge" : z == Zone.Hole ? "hole" : "inside";

        public static string Describe(HeldBrick b) => Kind[System.Math.Min(3, System.Math.Max(0, b.kind))] + (b.frieze ? " frieze" : b.carved ? " carved" : "");
    }
}
