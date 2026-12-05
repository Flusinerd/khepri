"""Serves the guide page against states produced by the offline harness, so the page can be worked on without the game.

Usage: python serve.py [dashboard.html] [states dir] [port]
       (defaults: ../../Khepri/dashboard.html, ./states, 5299)

  /            the page
  /s/<name>    switch the state set, then show the page:
               fresh, early, mid, late   made-up pyramids at 0 / 450 / 3,200 / 7,000 bricks
               save1, save2              the exported save with 1 / 2 players online
               none                      pyramid loaded, first score not in yet
               off                       no pyramid
  /api/state   the current state for the current goal (the goal buttons on the page switch it)

The page's "Follow" buttons work too: a followed plan is scored on demand by the harness (cached in states/pin/).
"""
import http.server
import json
import os
import re
import sys

import make_states

HERE = os.path.dirname(os.path.abspath(__file__))
PAGE = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "Khepri", "dashboard.html")
STATES = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, "states")
PORT = int(sys.argv[3]) if len(sys.argv) > 3 else 5299
GOALS = ("prestige", "tier", "rank", "speed")
cur = {"name": "save1", "goal": "prestige", "plan": ""}


def state():
    if cur["name"] == "off":
        return json.dumps({"ok": False, "why": "Waiting for a pyramid: load a world", "goal": cur["goal"]}).encode()
    name = "early" if cur["name"] == "none" else cur["name"]
    path = os.path.join(STATES, "%s_%s.json" % (name, cur["goal"]))
    if cur["plan"] and name in make_states.STATES and make_states.built():
        pinned = os.path.join(STATES, "pin", "%s_%s_%s.json" % (name, cur["goal"], cur["plan"]))
        if not os.path.isfile(pinned) or os.path.getmtime(pinned) < os.path.getmtime(make_states.DLL):
            os.makedirs(os.path.dirname(pinned), exist_ok=True)
            make_states.make(name, cur["goal"], pinned, cur["plan"])
        path = pinned
    with open(path, encoding="utf-8") as f:
        d = json.load(f)
    d["goal"] = cur["goal"]
    d["pin"] = cur["plan"]
    if cur["name"] == "none":            # the pyramid is loaded but the first score is not in yet
        d["prestige"] = None
        g = d["guide"]
        for k in ("planId", "planGrade", "planRank", "planTier", "planBlocker", "planWaits", "title", "summary"):
            g[k] = None
        g["next"] = g["next"][-3:]
    return json.dumps(d).encode()


class Handler(http.server.BaseHTTPRequestHandler):
    def send(self, body, kind, code=200):
        self.send_response(code)
        self.send_header("Content-Type", kind)
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def page(self):
        with open(PAGE, "rb") as f:
            self.send(f.read(), "text/html; charset=utf-8")

    def do_GET(self):
        if self.path.startswith("/s/"):
            name = self.path[3:].split("?")[0]
            if name in ("off", "none") or os.path.isfile(os.path.join(STATES, "%s_prestige.json" % name)):
                cur["name"] = name
            self.page()
        elif self.path.startswith("/api/state"):
            try:
                self.send(state(), "application/json")
            except OSError as e:
                self.send(json.dumps({"ok": False, "why": "No such state file: %s" % e.filename}).encode(), "application/json")
        else:
            self.page()

    def do_POST(self):
        cmd = self.path.split("c=")[1].split("&")[0] if "c=" in self.path else "goal"
        arg = self.path.split("a=")[1].split("&")[0] if "a=" in self.path else ""
        if cmd == "goal" and arg in GOALS:
            cur["goal"] = arg
            cur["plan"] = ""                 # like the plugin: picking a goal hands the choice back to it
        elif cmd == "plan" and re.fullmatch("[a-z0-9]{0,16}", arg):
            cur["plan"] = "" if arg == "auto" else arg
        self.send(b"{}", "application/json")

    def log_message(self, *a):
        pass


if __name__ == "__main__":
    print("Guide preview on http://127.0.0.1:%d/  (states: %s)" % (PORT, os.path.normpath(STATES)))
    http.server.HTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
