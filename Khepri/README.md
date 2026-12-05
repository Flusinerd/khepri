# Khepri

*The scarab keeps the work rolling.* A BepInEx 5 plugin for *How They Built the Pyramids* that plays the mini-games for you.

## The window

- Drag it anywhere: press **F4** to free the mouse (this pauses game input, the same way the game's own menus do), drag the title bar, then press **F4** again. The position is saved.
- Click the chips to turn features on or off. They glow green when on, and the choice is saved.
- **–** collapses the window to titles only. **F8** hides it.
- The window scales with your screen height. `Overlay.Scale` in the config adjusts it on top of that.
- It can also be moved and clicked while a game menu has the cursor.
- The last card is the guide's next step: what to do now, the plan it belongs to and how long the time bonus lasts (see *Guide* below). `Overlay.Guide` in the config hides it.

Everything runs on your own client through the game's own input paths (the mini-games' test hooks, `UseStation`, and the jar or lounger E action). It behaves the same whether you host or join as a client, and the server applies its usual XP and rate limits either way.

## Features

| Feature | Key | What it does |
|---|---|---|
| **Treadmill + Mud Wheel** | F6 | Taps at `belt / 1.5 m × 1.25 + 1` taps/s, so you never slip off. **Fast ramp** brings the belt to top speed in 0.25 s instead of 32 s. As host that means full top-speed XP (and mud) right away. As a client the server still caps XP to its own ramp for the first ~30 s. |
| **Weight bench** | F7 | Presses while the needle is in the perfect zone. At high combos it presses on the frame closest to the centre. `SnapMode` uses the game's own auto-perfect hook instead. |
| **Gold sifting** | F9 | Uses the game's auto-perfect hook, which presses only within half the perfect window of each peak. Takes the gold chips when the bowl blocks washing. If your hands are full, it says so and backs off. |
| **Polishing stone** | F10 | Scrubs at a pace the stone accepts (the server rejects faster scrubs). Puts mud bricks from your hands on the stone and takes polished bricks when the pile is full and your hands are empty. **Turbo scrub** (chip, off by default) sends at the server's accepted pace instead of the game client's, about 1.67× faster with the default `TurboMargin` 1.2 (1.0 = 2×). Moving the mouse faster doesn't help: the game finishes at most one brick per stone interval. |
| **Scribe's Bench** | F3 | Traces the glyph on the brick, including a frieze's top and bottom lines, with the chisel that matches each guide stroke, then presses Finish. It keeps going while there are bricks in the in-tray. The server scores the carving itself, so it works as host or client. `Scribe.Noise` adds hand wobble. It never finishes a drawing you started yourself. The archive allows 6 carvings a minute per player (burst of 3). As a client Khepri waits for that, with a countdown. As host `Scribe.HostNoLimit` (on by default) lifts the limit while Khepri scribes and restores it when you leave. |
| **Chisel** | F2 | When you chisel a brick out of the pyramid, strikes every mallet blow in the perfect centre at the pace the server accepts. Once the brick is loose it pries it out, paying the price the game shows from your own coins, and only if you carry enough. `Chisel.AutoPry = false` leaves the paid pry to you. |
| **Tea pour** | F11 | Holds each pour until the predicted final amount (including what still flows after letting go) matches the target ratio and fill line, then presses Done. The quality is the game's own score of that pour. |
| **Heat** | config | Shows your heat. When you're off a station and at 80 or above, it drinks from a water jar in reach. At 92 or above it lies down on a free reed lounger in reach if there's no jar. (You can't faint while on a station.) |
| **Auto re-enter** | config | If you get taken off a training station without leaving yourself (idle kick, lost focus), it steps you back on while you're in reach. Leaving with E, Space, Q or Esc is respected. |
| **All on/off** | F5 | Pauses or resumes every bot. **F4** UI mode, **F8** hides or shows the window. |

You still walk to the station and press E yourself (and bring clay or bricks). The bot takes over from there.

## Guide (second monitor)

While the game runs, open **http://localhost:5280/** in a browser on your second monitor. The address is also shown at the bottom of the Khepri window.

The guide reads the pyramid brick by brick, scores it with the game's own prestige rules, and plays a handful of ways to finish it forward to the capstone. It then tells you which one to follow and what to do next.

Pick a goal at the top. The choice is saved.

| Goal | What it picks |
|---|---|
| **Max prestige** | The highest score this pyramid can still reach, however long it takes. |
| **Keep the time bonus** | The highest score that still crowns inside the time tier you are in. When no plan makes that any more, inside the best tier still within reach. |
| **Best rank** | The least work that still reaches the best grade within reach. |
| **Fastest finish** | The shortest way to the capstone. |

You can also follow any other plan: press **Follow** on its row in *Plans compared*. Everything on the page (Do next, the roadmap, the work per layer) switches to it, and the row the goal would have picked is marked. **Pin** keeps the goal's own pick even when the goal would later move on. A goal button, or *Back to the goal's pick*, hands the choice back. The pick is saved.

What the page shows:

- **The plan**: the picked plan, where your score stands now, where the plan ends, how much work is left and which time tier it is crowned in.
- **Do next**: the ordered list for right now. What goes inside and on the edge of the layer in work, which edge bricks to swap first, how much to carve, what to buy, and warnings (chiselled holes, the Hand-Made budget). When carving is the slow part of the plan, it says how many more Printing Presses would keep pace. **Copy for chat** puts the plan and the list on the clipboard as plain text for your team.
- **The strategy**: the five levers that decide the score, biggest first, each with your current figure.
- **Roadmap**: five stages from the first mold to the crowning. Every step ticks itself off from the game data (what you own, what is placed, what is carved).
- **Prestige now**: score, grade and rank ladder, the time tiers with markers for now and for the end of the plan, and what crowning with one player online would change.
- **Pyramid shell**: every layer's edge and inside by brick kind, with friezes and plain outside bricks. **Work** lists what the followed plan still asks of each layer: inside bricks by kind, edge bricks, swaps now and later, friezes.
- **Plans compared**: every plan with score, grade, work left, time tier, bricks, swaps, carvings and prestige gained per hour.
- **Score sheet**: the lines the game would score now, and what each open bonus is still worth.
- Below that: production line with the bottleneck, shopping list, coming unlocks, team upgrades, standing rules, the inputs the simulation uses, and the blueprint catalog.

Times are also given as clock times (when the plan is done, when the time tier ends, when the capstone is due at the current pace), assuming you play straight through. The browser tab shows grade, score and the time left in the tier.

**Events** (top right) lists what happened while you were looking at the game: a finished layer, a new grade or stage, the line stalling, the Hand-Made budget at risk, the time bonus about to drop (15 and 5 minutes before) or dropped, a shopping-list item coming within reach, a roadmap step done, the plan changing. Each one also pops up on the page. *Sound* adds a short chime, *Desktop notifications* shows them through the browser while the tab is in the background; both are off until you switch them on and are remembered by the browser.

How the numbers come about:

- Scores come from the game's own scorer (the same code the Architect's Table runs), fed with the bricks and carvings Khepri reads.
- Times use your own measured rates per brick kind (kept between sessions in `BepInEx\config\Khepri.rates.txt`). For stages you have not reached, the guide uses a typical pace; those figures are marked with ≈.
- A plan follows the unlock order: polish from 300 bricks, glaze from 2,601, gold from 5,002. Inside bricks get the best kind available when they are placed; edge bricks that had to go in early are counted as swaps with the Mason's Chisel later.
- The time bonus counts the players online at the crowning, so the guide also shows what the plan scores with one player online.

It only reads replicated game state, so it works as a client too. As a client the exact play time and the who-built-it shares come from the Architect's Table; until it answers they are estimates and marked as such. The followed plan, the events and the card in the window are all worked out on your own machine from that state, so they work as a client as well. The server listens on localhost only. Change the port, the goal, the followed plan or turn it off under `[Planner]` in the config.

## Install

1. BepInEx 5.4.23.6 (x64) is already in the game folder.
2. Build and deploy, with the game closed:
   ```powershell
   dotnet build -c Release -p:Deploy=true
   ```

## Settings

`BepInEx\config\local.khepri.cfg` is created on first start. Every feature has `Enabled` plus its own tuning (tap margin, ramp seconds, scrub speed, heat thresholds), and every hotkey can be changed or set to `None`.

## Notes

- Keep the game window focused and don't open menus. Several stations make you leave when gameplay input is inactive.
- If a game update renames internal fields, the weights bot falls back to snap mode and logs a warning in `BepInEx\LogOutput.log`.
- Remove the plugin by deleting `BepInEx\plugins\Khepri`. Remove all mods by also deleting `winhttp.dll`.
