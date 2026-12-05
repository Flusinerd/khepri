"""Whole-run strategy simulation for a fresh standard pyramid.

Throughput is calibrated on the team's own session logs (duo with Khepri bots):
  bricks placed -> plain bricks/min: <300: 10, <1000: 28, <2600: 75, <5000: 82, later: 105
Gold measured late game: 27/min. Other kinds: assumptions marked below.
Scores come from the port of the game's PrestigeScorer (prestige.py).
"""
import math
from prestige import new_grid, score, ring_count

UNLOCK = {1: 300, 2: 2601, 3: 5002}      # polished, glazed, golden (bricks placed)
CARVE_AT = 1500                           # Scribe's Bench; Printing Press at 6000
CHISEL_S = 8.0

def plain_rate(b, crew):
    base = 10 if b < 300 else 28 if b < 1000 else 75 if b < 2600 else 82 if b < 5000 else 105
    return base * {1: 0.6, 2: 1.0, 4: 1.7}[crew]

def rate(kind, b, crew):
    r = plain_rate(b, crew)
    if kind == 0: return r
    if kind == 1: return r * 0.85                       # scrubbing is fast (bot: 168/min per player)
    if kind == 2: return min(r * 0.85, 20 * (2 if b < 5000 else 4 if b < 9000 else 6))   # 20/min per kiln
    g = (12 if b < 9236 else 27) * {1: 0.7, 2: 1.0, 4: 1.6}[crew]                          # trays, then cradles
    return g

def carve_rate(b, crew):
    if b < CARVE_AT: return 0
    hand = 6 * crew                                     # 6/min per player (first 600 only)
    press = 0 if b < 6000 else 24                       # two presses at 32 rpm
    return hand + press

def simulate(name, crew, ring_kind, inner_kind, retro, tip, carve_ring, carve_inner, gold_inner_from=None):
    """ring_kind/inner_kind: wanted kinds (clamped to what is unlocked when the cell is placed)."""
    g = new_grid()
    n = len(g)
    t = 0.0            # minutes
    b = 0
    carv, inner_carv = {}, []
    hand_carved = 0
    for L, l in enumerate(g):
        cells_inner = l["inner_empty"]
        ring = len(l["ring"])
        tipL = tip and L >= n - 5
        # interior first, edge last: by the time the edge goes on, more is unlocked
        for part, count in (("inner", cells_inner), ("ring", ring)):
            want = 3 if tipL else (ring_kind if part == "ring" else inner_kind)
            if part == "inner" and gold_inner_from is not None and L >= gold_inner_from: want = 3
            k = want
            while k > 0 and b < UNLOCK[k]: k -= 1
            if count == 0: continue
            dt = count / rate(k, b, crew)
            do_carve = (carve_ring if part == "ring" else carve_inner) and carve_rate(b, crew) > 0
            if do_carve:
                dt = max(dt, count / carve_rate(b, crew))   # carving is the slower stage
            t += dt
            b += count
            if part == "inner":
                l["inner"][k] += count; l["inner_empty"] -= count
                if do_carve: inner_carv += [97] * count
            else:
                for i in range(ring): l["ring"][i] = k
                if do_carve and L < n - 1:
                    for i in range(ring): carv[(L, i)] = (97, True)
    swaps = 0
    if retro:
        for L, l in enumerate(g):
            for i, k in enumerate(l["ring"]):
                if k < retro:
                    l["ring"][i] = retro
                    swaps += 1
                    if carve_ring and L < n - 1: carv[(L, i)] = (97, True)
        t += swaps * CHISEL_S / 60 + swaps / rate(retro, b, crew)
        if carve_ring: t += 0   # carved while made
    sources = [b + swaps, 0, 0, 0, 0, 0]
    total, grade, pts, mult, lines = score(g, carv, inner_carv, active_s=t * 60, crew=crew, sources=sources, detail=True)
    tm = [m for i, p, m in lines if i == "time"][0]
    return dict(name=name, crew=crew, hours=t / 60, total=total, grade=grade, pts=pts, mult=mult, time_mult=tm, swaps=swaps)

STRATS = [
    ("Plain rush",                         dict(ring_kind=0, inner_kind=0, retro=0, tip=False, carve_ring=False, carve_inner=False)),
    ("Polished edges (Mirror)",            dict(ring_kind=1, inner_kind=0, retro=0, tip=False, carve_ring=False, carve_inner=False)),
    ("Best edge as unlocked, plain inside", dict(ring_kind=3, inner_kind=0, retro=0, tip=True, carve_ring=False, carve_inner=False)),
    ("Golden Skin, plain inside",          dict(ring_kind=3, inner_kind=0, retro=3, tip=True, carve_ring=False, carve_inner=False)),
    ("Golden Skin + friezes, plain inside", dict(ring_kind=3, inner_kind=0, retro=3, tip=True, carve_ring=True, carve_inner=False)),
    ("Golden Skin, glazed inside",         dict(ring_kind=3, inner_kind=2, retro=3, tip=True, carve_ring=False, carve_inner=False)),
    ("Golden Skin + friezes, glazed inside", dict(ring_kind=3, inner_kind=2, retro=3, tip=True, carve_ring=True, carve_inner=False)),
    ("Golden Skin, gold inside from L13",  dict(ring_kind=3, inner_kind=2, retro=3, tip=True, carve_ring=True, carve_inner=False, gold_inner_from=12)),
    ("Golden Skin, all gold",              dict(ring_kind=3, inner_kind=3, retro=3, tip=True, carve_ring=True, carve_inner=False)),
    ("Everything (all gold, all carved)",  dict(ring_kind=3, inner_kind=3, retro=3, tip=True, carve_ring=True, carve_inner=True)),
    ("Plain inside, all carved",           dict(ring_kind=3, inner_kind=0, retro=3, tip=True, carve_ring=True, carve_inner=True)),
]

if __name__ == "__main__":
    for crew in (1, 2, 4):
        print(f"\n=== crew {crew} ===  (x1.5 until {4/math.sqrt(crew/4):.1f} h, x1.25 until {8/math.sqrt(crew/4):.1f} h, x1.0 until {15/math.sqrt(crew/4):.1f} h)")
        rows = [simulate(n, crew, **kw) for n, kw in STRATS]
        for r in rows:
            print(f"{r['name']:<40} {r['hours']:6.1f} h  x{r['time_mult']:<4}  {r['total']:>11,}  {r['grade']}  pts {r['pts']:>10,}  per h {r['total']/max(r['hours'],.1):>10,.0f}")
