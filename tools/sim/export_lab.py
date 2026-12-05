"""Export a world save as plain JSON for the offline Khepri harness (cells per layer, carvings, clock, sources).
Player names are left out.

Usage: python export_lab.py <out.json> [save file, default: world slot 1]
"""
import base64
import collections
import json
import math
import os
import sys

SAVE = os.path.join(os.path.expanduser("~"), "AppData", "LocalLow", "PattezGames", "How They Built the Pyramids", "Saves", "Worlds", "slot_1.json")
VALUES = [1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 9, 10, 100]


def coords(size, tile=12):
    def cut(frm, length, n):
        out, cur = [], frm
        for i in range(n):
            l = length // n + (1 if i < length % n else 0)
            out.append((cur, l))
            cur += l
        return out

    coord, cell = {}, 0
    for i in range((size + 1) // 2):
        half = (size - 1) // 2 - i
        side = 2 * half + 1
        n = max(1, math.ceil(side / tile))
        c = cut(-half, side, n)
        rects = [(c[k][0], c[k][0] + c[k][1] - 1, c[j][0], c[j][0] + c[j][1] - 1) for j in range(n) for k in range(n)]
        rects.sort(key=lambda r: ((r[0] + (r[1] - r[0]) * 0.5) ** 2 + (r[2] + (r[3] - r[2]) * 0.5 - half) ** 2, r[0], r[2]))
        for r in rects:
            sx = r[1] - r[0] + 1
            for m in range(sx * (r[3] - r[2] + 1)):
                coord[cell] = (i, r[0] + m % sx, r[2] + m // sx)
                cell += 1
    return coord


def main(out, save=SAVE):
    d = json.load(open(save, encoding="utf-8"))
    size = d["baseSize"]
    coord = coords(size)
    bits = base64.b64decode(d["pyramidBits"])
    kinds = {}
    for part in d["pyramidKinds"].split(";"):
        if part:
            a, b = part.split(":")
            kinds[int(a)] = int(b)
    n = (size + 1) // 2
    half = [(size - 1) // 2 - i for i in range(n)]
    cells = [[255] * ((2 * h + 1) ** 2) for h in half]
    filled = [0] * n
    for c, (L, x, z) in coord.items():
        if (bits[c >> 3] >> (c & 7)) & 1:
            h = half[L]
            cells[L][(x + h) * (2 * h + 1) + (z + h)] = kinds.get(c, 0)
            filled[L] += 1
    carv = []
    e = json.loads(d["engravings"]) if d.get("engravings") else {"entries": []}
    for x in e["entries"]:
        c = x.get("cell", -1)
        if c is None or c < 0 or c not in coord or not ((bits[c >> 3] >> (c & 7)) & 1):
            continue
        L, cx, cz = coord[c]
        carv.append({"layer": L, "x": cx, "z": cz, "quality": x["quality"], "pattern": x.get("pattern", 0)})
    end = json.loads(d["ending"]) if d.get("ending") else {}
    st = end.get("stats", {})
    current = next((i for i in range(n) if filled[i] < len(cells[i])), n - 1)
    owned = collections.Counter(o["itemId"] for o in d.get("objects", []) if o.get("itemId"))
    bought = {s["id"]: s.get("bought", 0) for s in d.get("shop", [])}
    shabti = json.loads(d["shabti"]) if d.get("shabti") else {}
    roster = shabti.get("roster") or shabti.get("entries") or shabti.get("shabti") or []
    res = {
        "half": half, "cells": cells, "carvings": carv, "active": st.get("active", d.get("playSeconds", 0)),
        "sources": st.get("counts", [0] * 6), "placed": d["placed"], "totalCells": d["totalCells"], "coins": d.get("teamCoins", 0),
        "currentLayer": current, "layers": [{"index": i, "cells": len(cells[i]), "filled": filled[i], "value": VALUES[i] if i < len(VALUES) else 1} for i in range(n)],
        "owned": owned, "bought": bought, "shabti": len(roster) if isinstance(roster, list) else 0,
        "shabtiKeys": list(shabti.keys())[:12],
        "players": [{"bucket": p.get("bucket", 0), "reach": p.get("reach", 0)} for p in d.get("players", [])],
        "teamUpgrades": d.get("teamUpgrades", []),
    }
    json.dump(res, open(out, "w", encoding="utf-8"))
    print("placed", d["placed"], "current layer", current + 1, "carvings", len(carv), "owned", dict(owned), "shabti", res["shabti"], res["shabtiKeys"])
    print("bought", bought)


if __name__ == "__main__":
    main(*sys.argv[1:3])
