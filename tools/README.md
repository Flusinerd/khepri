# Tools

Offline tools for working on the guide without the game running. None of them is needed to build or use the plugin.

| Folder | What it is |
|---|---|
| `harness/` | Runs the plugin's own strategy engine (`PrestigeLab`, `Planner`, `Strategy`, compiled from `../Khepri`) and the game's own prestige scorer against an exported save or a made-up pyramid. Prints the plans and writes the same JSON the plugin serves at `/api/state`. |
| `mock/` | A small web server that serves `Khepri/dashboard.html` against states written by the harness, so the page can be changed and checked in a browser. |
| `sim/` | Python scripts: the save exporter the harness needs, a Python port of the scoring rules, and the whole-run strategy simulation behind the guide's five levers. |

Needs the .NET SDK (9.0 or newer), Python 3, and the game installed: the harness loads the game's assemblies from its folder and ships none of them.

## Harness

```powershell
cd tools\harness
dotnet build -c Release
dotnet bin\Release\net9.0\Harness.dll save save.json out.json 1 100,100,100,27 prestige
dotnet bin\Release\net9.0\Harness.dll fresh 450 out.json 2 22,10,0,0 rank
dotnet bin\Release\net9.0\Harness.dll save save.json out.json 1 100,100,100,27 prestige skin
```

Arguments: `save <exported save>` or `fresh <bricks placed>`, the output file, players online, bricks a minute by kind (plain, polished, glazed, golden; `0` means not measured), the goal (`prestige`, `tier`, `rank`, `speed`), and optionally the id of a plan to follow instead of the goal's pick (`skin`, `max`, `fast`, ...: the `id` of a scenario in the output).

After the plans it prints a `PLACING` section: the rules *Place by plan* (`Khepri/PlaceRules.cs`) derives from the followed plan, per layer and for inside, edge and hole, with the sample bricks that fit. It first runs fixed cases with a known answer; a failed check is listed and the exit code is 1.

If the game is not in the default Steam folder, pass it to the build with `-p:GameDir="X:\path\to\How They Built the Pyramids"` and set the environment variable `PYRAMIDS_GAME_DIR` to the same folder before running.

`save.json` is an export of a world save: bricks per cell, carvings, play time, who placed what and what is owned. It holds no player names. To export your own (world slot 1 by default, the save is only read):

```powershell
python tools\sim\export_lab.py tools\harness\save.json
```

## Mock server

```powershell
python tools\mock\serve.py
```

Then open http://127.0.0.1:5299/. Switch the state with `/s/<name>`:

| Name | State |
|---|---|
| `fresh`, `early`, `mid`, `late` | made-up pyramids at 0, 450, 3,200 and 7,000 bricks |
| `save1`, `save2` | the exported save with one or two players online |
| `none` | pyramid loaded, first score not in yet |
| `off` | no pyramid |

The goal buttons and the Follow buttons on the page work: a followed plan is scored by the harness on demand and cached in `mock/states/pin/` (not committed). To see the page's events fire without the game, open one state and switch to a later one from the browser console without reloading, e.g. `fetch('/s/late')` while `/s/mid` is open.

After changing the engine, rebuild the harness and regenerate the states:

```powershell
python tools\mock\make_states.py
```

## Simulation

```powershell
cd tools\sim
python run_sim.py
python load_save.py
```

`run_sim.py` plays whole runs of a fresh pyramid under different strategies and crew sizes and scores them. `load_save.py` scores your current save with the Python port in `prestige.py`, which is a quick cross-check of the port against the game.
