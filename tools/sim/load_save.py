import base64
import json
import math
import os

from prestige import new_grid

SAVE = os.path.join(os.path.expanduser("~"), "AppData", "LocalLow", "PattezGames", "How They Built the Pyramids", "Saves", "Worlds", "slot_1.json")


def ring_walk(h):
    if h == 0:
        return [(0, 0)]
    w = []
    w += [(i, -h) for i in range(-h, h)]
    w += [(h, j) for j in range(-h, h)]
    w += [(i, h) for i in range(h, -h, -1)]
    w += [(-h, j) for j in range(h, -h, -1)]
    return w


def load(path=SAVE, tile=12):
    d = json.load(open(path, encoding="utf-8"))
    size = d["baseSize"]

    def cut(frm, length, n):
        out = []
        cur = frm
        for i in range(n):
            l = length // n + (1 if i < length % n else 0)
            out.append((cur, l))
            cur += l
        return out

    coord = {}
    cell = 0
    for i in range((size + 1) // 2):
        half = (size - 1) // 2 - i
        side = 2 * half + 1
        n = max(1, math.ceil(side / tile))
        c = cut(-half, side, n)
        rects = []
        for j in range(n):
            for k in range(n):
                rects.append((c[k][0], c[k][0] + c[k][1] - 1, c[j][0], c[j][0] + c[j][1] - 1))
        rects.sort(key=lambda r: ((r[0] + (r[1] - r[0]) * 0.5) ** 2 + (r[2] + (r[3] - r[2]) * 0.5 - half) ** 2, r[0], r[2]))
        for r in rects:
            sx = r[1] - r[0] + 1
            for m in range(sx * (r[3] - r[2] + 1)):
                coord[cell] = (i, r[0] + m % sx, r[2] + m // sx)
                cell += 1
    bits = base64.b64decode(d["pyramidBits"])
    kinds = {}
    for part in d["pyramidKinds"].split(";"):
        if part:
            a, b = part.split(":")
            kinds[int(a)] = int(b)
    g = new_grid(size)
    idx = {}
    for L, l in enumerate(g):
        for i, (x, z) in enumerate(ring_walk(l["half"])):
            idx[(L, x, z)] = i

    def filled(c):
        return (bits[c >> 3] >> (c & 7)) & 1

    for c, (L, x, z) in coord.items():
        if not filled(c):
            continue
        k = kinds.get(c, 0)
        l = g[L]
        if (L, x, z) in idx:
            l["ring"][idx[(L, x, z)]] = k
        else:
            l["inner"][k] += 1
            l["inner_empty"] -= 1
    carv = {}
    inner = []
    e = json.loads(d["engravings"]) if d.get("engravings") else {"entries": []}
    for x in e["entries"]:
        c = x.get("cell", -1)
        if c is None or c < 0 or c not in coord or not filled(c):
            continue
        L, cx, cz = coord[c]
        if (L, cx, cz) in idx:
            key = (L, idx[(L, cx, cz)])
            if key not in carv or carv[key][0] < x["quality"]:
                carv[key] = (x["quality"], x.get("pattern", 0) >= 8, x.get("pattern"))
        else:
            inner.append(x["quality"])
    end = json.loads(d["ending"]) if d.get("ending") else {}
    return d, g, carv, inner, end


if __name__ == "__main__":
    import collections

    from prestige import score

    d, g, carv, inner, end = load()
    st = end.get("stats", {})
    print("sources", st.get("counts"), "golden", st.get("golden"), "active", round(st.get("active", 0)))
    n = len(carv) + len(inner)
    print("carved on pyramid: ring", len(carv), "inner", len(inner), "avg q", (sum(v[0] for v in carv.values()) + sum(inner)) / max(1, n))
    print("patterns on ring", collections.Counter(v[2] for v in carv.values()).most_common(8))
    for crew in (1, 2):
        t = score(g, {k: (v[0], v[1]) for k, v in carv.items()}, inner, active_s=st.get("active", 0), crew=crew,
                  sources=st.get("counts"), detail=True)
        print("crew", crew, t[0], t[1], "pts", t[2], "mult", round(t[3], 4))
    for l in t[4]:
        print("  ", l)
