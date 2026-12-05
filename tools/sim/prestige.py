"""Port of Pyramid.Ending.PrestigeScorer (rules defaults).

Grid: layers[L] = {'half': h, 'ring': [kind...] in RingWalk order, 'inner': [plain, pol, glz, gold] counts,
'inner_empty': n}. kind: -1 empty, 0 plain, 1 polished, 2 glazed, 3 golden.
carv: {(L, ringIdx): (quality, frieze)} for ring cells, inner_carv: [quality...] for interior cells.
"""
import math

KIND_PTS = [10, 25, 60, 300]
RING_PER = [0, 15, 45, 160]
RING_FLAT = 500
RANKS = [(0, "D"), (300000, "C"), (450000, "B"), (700000, "A"), (1500000, "S")]
TIME_TIERS = [(4, 1.5), (8, 1.25), (15, 1.0), (1e9, 0.9)]
REF_CELLS = 23426


def ring_count(h):
    return 8 * h if h > 0 else 1


def new_grid(base=51):
    g = []
    for i in range((base + 1) // 2):
        h = (base - 1) // 2 - i
        g.append({"half": h, "ring": [-1] * ring_count(h), "inner": [0, 0, 0, 0],
                  "inner_empty": (2 * h + 1) ** 2 - ring_count(h)})
    return g


def total_cells(g):
    return sum((2 * l["half"] + 1) ** 2 for l in g)


def score(g, carv=None, inner_carv=None, active_s=0, crew=1, sources=None, awards=0, cap_kind=None, detail=False):
    carv = carv or {}
    inner_carv = inner_carv or []
    n = len(g)
    lines = []
    acc = {"pts": 0, "mult": 1.0}

    def add(id_, p, m=1.0):
        acc["pts"] += p
        acc["mult"] *= m
        lines.append((id_, p, m))

    cnt = [0, 0, 0, 0]
    for l in g:
        for k in l["ring"]:
            if k >= 0:
                cnt[k] += 1
        for k in range(4):
            cnt[k] += l["inner"][k]
    add("masonry", cnt[0] * 10 + cnt[1] * 25 + cnt[2] * 60)
    if cnt[3]:
        add("gold_walls", cnt[3] * 300)
    # rings (all but the capstone layer)
    rp = 0
    for L in range(n - 1):
        r = g[L]["ring"]
        mk = min(r)
        if mk >= 1:
            rp += len(r) * RING_PER[mk] + RING_FLAT
    if rp:
        add("rings", rp)
    # carved rings
    cp = 0
    for L in range(n - 1):
        r = g[L]["ring"]
        if all((L, i) in carv and r[i] >= 0 for i in range(len(r))):
            p = len(r) * 120
            if all(carv[(L, i)][1] for i in range(len(r))):
                p = round(p * 1.5)
            cp += p
    if cp:
        add("carved_rings", cp)
    # zebra
    uni = []
    for L in range(n - 1):
        r = g[L]["ring"]
        uni.append(r[0] if (r[0] >= 0 and all(k == r[0] for k in r)) else -1)
    best = run = 0
    for L in range(n - 1):
        if uni[L] < 0:
            run = 0
            continue
        alt = L > 0 and uni[L - 1] >= 0 and uni[L] != uni[L - 1]
        if alt and run >= 1 and (run < 2 or uni[L] == uni[L - 2]):
            run += 1
        elif alt:
            run = 2
        else:
            run = 1
        best = max(best, run)
    if best >= 6:
        add("zebra", best * 2500)
    # shell
    complete = all(k >= 0 for l in g for k in l["ring"])
    if complete and all(k >= 1 for l in g for k in l["ring"]):
        add("mirror", 40000, 1.1)
    if complete and all(k == 3 for l in g for k in l["ring"]):
        add("golden_skin", 100000, 2.0)
    if all(all(k == 3 for k in l["ring"]) and l["inner_empty"] == 0 and l["inner"][0] + l["inner"][1] + l["inner"][2] == 0
           for l in g[n - 5:]):
        add("golden_tip", 40000, 1.15)
    ck = cap_kind if cap_kind is not None else g[n - 1]["ring"][0]
    if ck >= 0:
        add("cap", 7500 if ck == 3 else 1000)
    # gallery + frieze master
    q = sum(v[0] for (L, i), v in carv.items() if g[L]["ring"][i] >= 0) + sum(inner_carv)
    if q:
        add("gallery", q * 3)
    fr = 0
    for L in range(n - 1):
        r = g[L]["ring"]
        c = len(r)
        arr = [(L, i) in carv and carv[(L, i)][1] and r[i] >= 0 for i in range(c)]
        if all(arr):
            m = c
        else:
            m = cur = 0
            for i in range(2 * c):
                if arr[i % c]:
                    cur += 1
                    m = max(m, min(cur, c))
                else:
                    cur = 0
        fr = max(fr, m)
    if fr >= 4:
        add("frieze_master", fr * 250)
    if awards:
        add("awards", awards)
    if sources:
        tot = sum(sources)
        if tot > 0:
            hand = sources[0] + sources[4]
            if hand and hand / tot + 1e-9 >= 0.9:
                add("hand_made", 0, 1.15)
            if sources[1] and sources[1] / tot + 1e-9 >= 0.7:
                add("shabti", 0, 1.05)
            if sources[2] and sources[2] / tot + 1e-9 >= 0.25:
                add("siege", 0, 1.1)
            if sources[3] and sources[3] / tot + 1e-9 >= 0.15:
                add("pigeon", 0, 1.05)
    scale = max(1.0, total_cells(g) / REF_CELLS)
    if active_s > 0:
        eff = active_s / 3600 * math.sqrt(max(1, crew) / 4) / scale
        tm = next(m for h, m in TIME_TIERS if eff <= h)
        add("time", 0, tm)
    total = round(acc["pts"] * round(acc["mult"], 5))
    grade = [gr for mn, gr in RANKS if total / scale >= mn][-1]
    return (total, grade, acc["pts"], acc["mult"], lines) if detail else (total, grade)
