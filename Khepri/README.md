# Khepri

*The scarab keeps the work rolling.* A BepInEx 5 plugin for *How They Built the Pyramids* that plays the mini-games for you.

## The window

- **Hold Left Alt** to free the mouse while you click in the window; let go to go back to the game. **F4** does the same as a toggle (press again to go back). Either one pauses game input the way the game's own menus do. Drag the title to move the window; the position is saved.
- Four tabs: **Stations**, **Around** (what's in reach), **Build** (placing) and **Slack** (the server's slack). The bar under each tab shows how much of it is on.
- Each bot has a row with a short hint, its hotkey and a switch. Click anywhere on the row to switch it. Options that belong to a bot sit indented under it, such as **Blow** and **Pick up** under **Molds**, and fade while their bot is off. **all on** / **all off** switch a whole tab. Every choice is saved, the tab too.
- **–** collapses the window to the live cards. **F8** hides it.
- The window scales with your screen height. `Overlay.Scale` in the config adjusts it on top of that.
- It can also be moved and clicked while a game menu has the cursor.
- The last card is the guide's next step: what to do now, the plan it belongs to and how long the time bonus lasts (see *Guide* below). `Overlay.Guide` in the config hides it.

Everything runs on your own client through the game's own input paths (the mini-games' test hooks, `UseStation`, and the jar or lounger E action). It behaves the same whether you host or join as a client, and the server applies its usual XP and rate limits either way. *Place by plan* is the one feature that hooks into game methods (see *Placing by plan* below); the world helpers call a few of the game's private actions (see *World helpers*).

## Features

| Feature | Key | What it does |
|---|---|---|
| **Treadmill + Mud Wheel** | F6 | Taps at `belt / 1.5 m × 1.25 + 1` taps/s, so you never slip off. **Fast ramp** brings the belt to top speed in 0.25 s instead of 32 s. As host that means full top-speed XP (and mud) right away. As a client the server still caps XP to its own ramp for the first ~30 s. |
| **Weight bench** | F7 | Presses while the needle is in the perfect zone. At high combos it presses on the frame closest to the centre. `SnapMode` uses the game's own auto-perfect hook instead. |
| **Gold sifting** | F9 | Uses the game's auto-perfect hook, which presses only within half the perfect window of each peak. Takes the gold chips when the bowl blocks washing. If your hands are full, it says so and backs off. |
| **Polishing stone** | F10 | Scrubs at a pace the stone accepts (the server rejects faster scrubs). Puts mud bricks from your hands on the stone and takes polished bricks when the pile is full and your hands are empty. **Turbo scrub** (chip, off by default) sends at the server's accepted pace instead of the game client's, about 1.67× faster with the default `TurboMargin` 1.2 (1.0 = 2×). Moving the mouse faster doesn't help: the game finishes at most one brick per stone interval. |
| **Scribe's Bench** | F3 | Traces the glyph on the brick, including a frieze's top and bottom lines, with the chisel that matches each guide stroke, then presses Finish. It keeps going while there are bricks in the in-tray. The server scores the carving itself, so it works as host or client. `Scribe.Noise` adds hand wobble. It never finishes a drawing you started yourself. When the bench's out-tray is full, **Take carved** (on by default) takes the carved bricks into your hands while your stack has room, so the next carving can finish. You stay seated: the server only checks the tray is in reach. The archive allows 6 carvings a minute per player (burst of 3). As a client Khepri waits for that, with a countdown. As host `Scribe.HostNoLimit` (on by default) raises it to 6000 a minute for every player for as long as you host, so your co-op clients scribe without waiting too. Khepri then also drops its own pauses: it finishes on the frame after tracing and traces the next glyph as soon as it arrives. |
| **Chisel** | F2 | When you chisel a brick out of the pyramid, strikes every mallet blow perfect (with **Fast chisel**, without charging it; see *Server's slack*). Once the brick is loose it pries it out, paying the price the game shows from your own coins, and only if you carry enough. `Chisel.AutoPry = false` leaves the paid pry to you. |
| **Place by plan** | chip | While you place bricks by hand, the plan the guide follows decides what goes where. The aim skips cells nothing in your hands belongs in, and the brick the plan wants for the aimed cell goes in, whatever is on top of your stack. A card names what the aimed cell takes, or why Khepri holds back. See *Placing by plan* below. |
| **Molds** | chip | Where you stand, never moving you: at a clay pit with the pot out it scoops at the pace the server accepts until the pot is full. Near molds it pours into each filling mold in reach, collects ready bricks while your stack has room (switch that off with the **Pick up** chip), and (with **Blow**) blows on the drying mold closest to ready, or fans as many as the Hand Fan reaches, closest to ready first. It steps aside while you do it by hand. See *World helpers* below. |
| **Crucible** | chip | Standing within blowing range of a Goldsmith's Crucible that has chips or bricks, blows into its fire to hold it just above white-hot (a quarter fewer chips per golden brick). It leaves the crucible to Pot Bellows that blow on it. Without the Hand Fan the crucible gets your one mouth blow before any mold. |
| **Whip** | chip | With the Overseer Whip in hand, cracks it at each Shabti crew in reach as its +50% boost runs out. That is one crack per boost, at most 3 in the 14 s window where 5 start a protest; Khepri also counts its own cracks to stay under. |
| **Horn** / **Cat** | chips | Standing by Pharaoh's Horn, sounds it as soon as the Pharaoh has recovered. Standing by Bastet, pets her when her purr runs out, never more than once in 7 s, so she never hisses. |
| **Trebuchet** | chip, off | Standing at a loaded trebuchet with empty hands, launches a volley each time the arm is wound back (2.5 s). Trebuchet bricks don't count as Hand-Made, so it stops before the guide's Hand-Made budget runs out and waits while the guide has no budget (`Trebuchet.IgnoreHandMade` overrides). The trebuchet picks its own cells and may not follow an edge plan. |
| **Tea pour** | F11 | Holds each pour until the predicted final amount (including what still flows after letting go) matches the target ratio and fill line, then presses Done. The quality is the game's own score of that pour. |
| **Heat** | chip | Shows your heat once it reaches 40. When you're off a station and at 80 or above, it drinks from a water jar in reach. At 92 or above it lies down on a free reed lounger in reach if there's no jar. (You can't faint while on a station.) |
| **Auto re-enter** | config | If you get taken off a training station without leaving yourself (idle kick, lost focus), it steps you back on while you're in reach. Leaving with E, Space, Q or Esc is respected. |
| **All on/off** | F5 | Pauses or resumes every bot. Hold **Left Alt** (or press **F4**) for the mouse, **F8** hides or shows the window. |

You still walk to the station and press E yourself (and bring clay or bricks). The bot takes over from there.

## Placing by plan

You carry a mixed stack to the pyramid and hold the place button as always. Khepri reads the plan the guide follows (the goal's pick, or the one you chose with **Follow**) and steers two things on your own client: which cell the aim settles on, and which of your bricks goes into it.

- **Edges** take the kind the plan lays there, or better. Where the plan carves the edge, a frieze brick goes first once carving is unlocked; without one in your hands a brick of the plan's kind still goes in (it is recut later). **Friezes only** (chip, off by default) keeps everything but friezes off such an edge. A chiselled hole takes what the plan swaps in.
- **Gold edges** (chip, off by default): edges and their chiselled holes take golden bricks only, so a glazed frieze stays off the edge even where the plan would allow it. Golden bricks still go inside where the plan puts them, and a glazed frieze can then go inside. With **Friezes only** on as well, a frieze edge takes golden frieze bricks only.
- **Inside** takes the kinds the plan puts inside that layer, up to the plan's count of each (see **Strict inside** below). Frieze bricks the plan needs for an edge stay out of the inside.
- With several bricks that fit, the one closest to the plan goes first: no gold where the plan asks for polished while you also carry polished.
- **Gloves**: a click spreads only to as many neighbouring cells as its bricks fit, and places a single brick otherwise.
- If nothing you carry belongs in the cells in front of you, nothing is placed and the card says what they take.
- **Trolley**: the trolley always places its best brick, and nobody can pick another one. So the aim skips cells that brick does not belong in, and the card names the trolley's next brick.
- The capstone is never held back.

**Strict inside** (chip, on by default) makes the inside of a layer follow the plan exactly: only the kinds the plan puts there, and no more of each than it places there. If the plan lays 300 plain bricks before polishing and polished after, the 301st plain brick stays out until you switch Strict off. The count includes the bricks you place between two scorings, so fast placing and gloves can't run over it. A kind the plan can't be made yet also holds the inside back; the card says how many of each kind are left. Edges are always held to the plan, because a wrong edge brick has to be chiselled out again; the card says when the edge's kind cannot be made yet. With **Strict inside** off, any brick goes inside unless the plan keeps it for an edge.

What it does not do:

- It needs the guide (`Planner.Enabled`). Without a plan, bricks go where you aim. The rules follow the guide's last calculation, which is a few seconds behind the bricks you place.
- It steers your own hands and the trolley you push, but nothing that workers or pigeons place.
- If another player fills the cell you aimed at first, the server puts your brick into the nearest free cell. Khepri cannot steer that.

It changes only what your client asks for; the server checks range and the cell as always, so it works the same as host or client. It is the first feature that patches game code: hooks (HarmonyX, which ships with BepInEx) on the game's own aim and place routines, added the first time the feature is on. If a game update moves those routines, Khepri logs it and bricks go where you aim. An error inside a hook switches the feature off until the next start. `Hotkeys.TogglePlace` gives it a key (none by default).

## Server's slack

The server checks some things only against a cap, not how you got there. Khepri uses that slack, through the game's own requests from your own player, so it works the same as host or client. Each part is a chip under **Server's slack** (all on by default) and an `[Edge]` setting.

| Chip | What the server checks | What Khepri does |
|---|---|---|
| **Fast place** | Range, the cell and that you hold a brick. The place interval (8 a second) exists only on the client. | Placing by hand, placing from the trolley, and moving bricks in and out of the trolley and stores repeat every `Edge.PlaceInterval` (0.04 s). Gloves still place only as many bricks as the server allows. |
| **Sift cap** | The tray reports how much it washed; the server accepts up to the fever rate x1.3. | While Khepri sifts, it reports the whole batch and the server washes as much as its cap allows: about 60% more than perfect panning outside a fever, 30% more in one. The bowl still has to be emptied. |
| **XP cap** | Training stations report their XP; the server accepts up to x1.35 the station's best rate. | While you train (treadmill, Mud Wheel, weights, sift seat), Khepri asks for more and the server grants its cap: 35% more than perfect play. On the treadmill the cap still follows the belt's ramp (see **Fast ramp**). |
| **Blow all** | Only that each mold is in range. One mold by mouth, and the Hand Fan's 6 or 8, are the client's limits. | The mold helper blows (or fans) on every drying mold in range at once, and on the crucible at the same time. |
| **Perfect tea** | The pour game is scored on the client; the server takes the number. | Brews go in at 100% quality (boost x1.25, lasting x1.3) without the pour game. |
| **No faint** | The client says whether you are busy (on a station, climbing); the server only starts a faint when you are not. | Khepri always says busy. You still turn woozy when hot, and the server cools you down after a while. |
| **Fast scoop** | One scoop per 0.8 of the scoop interval. | The mold helper scoops with a margin of 1.03 over that instead of `Mold.ScoopMargin` (1.15): about 12% faster. |
| **Fast chisel** | The server takes each blow's grade as sent and only spaces blows (0.22 s); the pry must wait 0.55 s a joint. | Each perfect blow is struck as soon as the next one is allowed, without charging it, and the pry starts once the minimum time is up: about 30% faster. |

Polishing at the server's pace is the older **Turbo** chip (one scrub per half interval). Scribing has no such slack: the server scores the drawing itself and limits carvings per connection (6 a minute). Only the host can lift that, for everyone while it hosts (`Scribe.HostNoLimit`).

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

You can also follow any other plan: press **Follow** on its row in *Plans compared*. Everything on the page (Do next, the stages, the work per layer) switches to it, and the row the goal would have picked is marked. **Pin** keeps the goal's own pick even when the goal would later move on. A goal button, or *Back to the goal's pick*, hands the choice back. The pick is saved.

What the page shows, in four tabs (the one you pick is remembered). Your coins and coin income sit in the top bar.

**Now** fits one screen:

- **The plan**: the picked plan, where it ends, how much work is left and which time tier it is crowned in, how much of its score is already on the pyramid, and the five stages from the first mold to the crowning with the one you're in.
- **Do next**: the only ordered list on the page. What goes inside and on the edge of the layer in work, which edge bricks to swap first, how much to carve, what to buy, and warnings (chiselled holes, the Hand-Made budget). When carving is the slow part of the plan, it says how many more Printing Presses would keep pace. Below it, the next three unlocks with their times. **Copy for chat** puts the plan and the list on the clipboard as plain text for your team.
- **Production line**: molds filling, drying and ready, the refiners, and the bottleneck.

**Plans**: every plan with score, grade, work left, time tier and prestige gained per hour, plus the bricks, swaps and carvings it takes. *What the simulation uses* folds out below the table: players online, play time, the Hand-Made share and your measured rates.

**Score**:

- **Prestige now**: score, grade and rank ladder, the time tiers with markers for now and for the end of the plan, and what crowning with one player online would change.
- **Score sheet**: the lines the game would score now, and what each open bonus is still worth.
- **Pyramid shell**: every layer's edge and inside by brick kind, with friezes and plain outside bricks. **Work** lists what the followed plan still asks of each layer: inside bricks by kind, edge bricks, swaps now and later, friezes.

**Machines**: the power grid as it turns right now, read from the game (as host or client):

- **Upgrade first**: what gains the most output, best first. The stage the production line waits on counts double and is marked *bottleneck*. Each entry says what to do (set a Speed Cogs box to a ratio, upgrade the cogs first, add a source, put a machine on a shaft) and what it changes in rpm and speed.
- **Machines**: every machine on a socket with the rpm it turns at, the rpm where it reaches its top speed, its speed now against its most (×1 without power for machines power only boosts), and its state: top speed, a share of it, past its top (more stress, no more speed), on an overloaded shaft, or not on a shaft at all.
- **Shafts**: each network with its sources, its load against what the sources carry, and every Speed Cogs box with its level, ratio range, rpm in and out, and the ratio it should be set to.
- **Speed Cogs calculator**: pick a source (its rpm and capacity come from the game, a treadwheel runner is assumed at 28 rpm), tenders or crew, a machine and how many. It gives the cog ratio, the cog level it needs and what that costs, the rpm, the speed, the load, and how many of those machines one source drives at full speed.

The game's rules behind it: a machine's speed is min(rpm, top rpm) / its reference rpm (a booster adds that to ×1), each machine uses its stress per rpm times its rpm, a shaft stops when its sources cannot carry that, and Speed Cogs multiply the rpm on their out side in steps of 0.25 (up to ×3, ×5 or ×8 by level). So the best ratio puts each machine at its top rpm, as far as the sources carry it.

Times are also given as clock times (when the plan is done, when the time tier ends), assuming you play straight through. The browser tab shows grade, score and the time left in the tier.

**Events** (top right) lists what happened while you were looking at the game: a finished layer, a new grade or stage, the line stalling, the Hand-Made budget at risk, the time bonus about to drop (15 and 5 minutes before) or dropped, something to buy coming within reach, a stage step done, the plan changing. Each one also pops up on the page. *Sound* adds a short chime, *Desktop notifications* shows them through the browser while the tab is in the background; both are off until you switch them on and are remembered by the browser.

How the numbers come about:

- Scores come from the game's own scorer (the same code the Architect's Table runs), fed with the bricks and carvings Khepri reads.
- Times use your own measured rates per brick kind (kept between sessions in `BepInEx\config\Khepri.rates.txt`). For stages you have not reached, the guide uses a typical pace; those figures are marked with ≈.
- A plan follows the unlock order: polish from 300 bricks, glaze from 2,601, gold from 5,002. Inside bricks get the best kind available when they are placed; edge bricks that had to go in early are counted as swaps with the Mason's Chisel later.
- The time bonus counts the players online at the crowning, so the guide also shows what the plan scores with one player online.

It only reads replicated game state, so it works as a client too. As a client the exact play time and the who-built-it shares come from the Architect's Table; until it answers they are estimates and marked as such. The followed plan, the events and the card in the window are all worked out on your own machine from that state, so they work as a client as well. The server listens on localhost only. Change the port, the goal, the followed plan or turn it off under `[Planner]` in the config.

## Install

You need BepInEx 5 (x64) in the game folder (5.4.23.6 is what Khepri is tested with).

**From a release:** download `Khepri-<version>.zip` from the repository's Releases page, close the game and extract the zip into the game folder. It holds only `BepInEx\plugins\Khepri\Khepri.dll`.

**From source:** build and deploy, with the game closed:
   ```powershell
   dotnet build -c Release -p:Deploy=true
   ```

## World helpers

*Molds*, *Crucible*, *Whip*, *Horn*, *Cat* and *Trebuchet* act only on things within the game's normal reach of where you stand, and only while you're not on a station. They never walk, turn or buy anything for you.

Each step is the game's own call for that key: scoop, pour and collect (`DoScoop`, `DoPour`, `DoCollect`, pointed at the mold in reach for that one call), the blow heartbeat you send while holding RMB, the whip's crack, the horn's E tap, and `UseStation` for Bastet and the trebuchet. The server applies its usual range, phase, cooldown and rate checks, so they work the same as host or client. Blowing keeps the game's limits (one target with your mouth; the Hand Fan's count and range), but it doesn't need you to face the mold. If a game update renames one of these calls, the card says so and that helper stays off.

Tuning in the config: `Mold.Scoop/Pour` (each part on its own; `Mold.Collect` is the **Pick up** chip), `Mold.ScoopMargin` (safety factor on the server's scoop allowance, 1.15), `Crucible.Margin` (how far above white-hot to hold, 0.04), `Whip.Lead` and `Cat.Lead` (seconds of boost or purr left when Khepri renews it).

## Settings

`BepInEx\config\local.khepri.cfg` is created on first start. Every feature has `Enabled` plus its own tuning (tap margin, ramp seconds, scrub speed, heat thresholds), and every hotkey can be changed or set to `None`.

## Notes

- Keep the game window focused and don't open menus. Several stations make you leave when gameplay input is inactive.
- If a game update renames internal fields, the weights bot falls back to snap mode and logs a warning in `BepInEx\LogOutput.log`.
- Remove the plugin by deleting `BepInEx\plugins\Khepri`. Remove all mods by also deleting `winhttp.dll`.
