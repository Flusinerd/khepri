"""Regenerates the states the mock server serves by running the offline harness for every stage and goal.

Usage: python make_states.py      (build the harness first: dotnet build -c Release in ../harness)
"""
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
HARNESS = os.path.join(HERE, "..", "harness")
DLL = os.path.join(HARNESS, "bin", "Release", "net9.0", "Harness.dll")
SAVE = os.path.join(HARNESS, "save.json")
OUT = os.path.join(HERE, "states")

# name: (mode, bricks or save file, players online, bricks a minute: plain, polished, glazed, golden)
STATES = {
    "fresh": ("fresh", "0", 1, "0,0,0,0"),
    "early": ("fresh", "450", 2, "22,10,0,0"),
    "mid": ("fresh", "3200", 2, "75,60,20,0"),
    "late": ("fresh", "7000", 3, "90,80,60,12"),
    "save1": ("save", SAVE, 1, "100,100,100,27"),
    "save2": ("save", SAVE, 2, "100,100,100,27"),
}
GOALS = ("prestige", "tier", "rank", "speed")

if not os.path.isfile(DLL):
    sys.exit("Harness not built: run  dotnet build -c Release  in " + os.path.normpath(HARNESS))
os.makedirs(OUT, exist_ok=True)
for name, (mode, what, crew, rates) in STATES.items():
    if mode == "save" and not os.path.isfile(what):
        print("skipped", name, "(no save.json: export one with tools/sim/export_lab.py)")
        continue
    for goal in GOALS:
        out = os.path.join(OUT, "%s_%s.json" % (name, goal))
        subprocess.run(["dotnet", DLL, mode, what, out, str(crew), rates, goal], check=True, stdout=subprocess.DEVNULL)
    print("made", name)
