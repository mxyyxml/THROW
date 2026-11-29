# MacroHub

A Windows app that runs macros for Roblox games, starting with **Throw Food For Animals**.
It only sends normal keyboard and mouse input and reads the screen. It doesn't inject code, read or change
game memory, modify the Roblox client or touch anti-cheat.

## Download

| File | What it is |
|------|-----------|
| **[MacroHub-Setup.exe](https://github.com/mxyyxml/THROW/releases/latest/download/MacroHub-Setup.exe)** | Installer with Start menu and desktop shortcuts and an uninstaller. Recommended. |
| [MacroHub.exe](https://github.com/mxyyxml/THROW/releases/latest/download/MacroHub.exe) | Portable: one file, nothing to install. |
| [MacroHub-portable.zip](https://github.com/mxyyxml/THROW/releases/latest/download/MacroHub-portable.zip) | Portable exe with this README and the release notes. |

The files aren't code-signed, so Windows SmartScreen may warn the first time: click *More info → Run anyway*.
Requires 64-bit Windows 10 or 11. Nothing else is needed; .NET is built in.

## The app

- **Library**: every macro as a card, with search and category filters. A macro that fails to load shows as *Unavailable* with the reason; it doesn't crash the app.
- **Dashboard**: status, controls (Start, Pause/Resume, Restart, Emergency stop), live statistics, a chart, setup progress, the current configuration and recent activity. Every number shown is actually measured; nothing is made up.
- **Macro settings**: profiles (new, rename, delete, switch), presets, import/export, and grouped settings with switches, sliders, dropdowns and key capture. *Show advanced* reveals the technical options. Nothing changes until you click **Save**, and you're warned before leaving with unsaved changes.
- **Activity**: a timestamped log with Info/Success/Warning/Error levels, filters, Clear and Export. It can also write a daily file in the logs folder.
- **Security**: what MacroHub can access, this exe's SHA-256, update verification, rollback to the previous version, and what isn't protected.
- **App settings**: global hotkeys, theme (Dark/Midnight), accent colour (amber by default), animations (follows Windows by default), start minimized, minimize to tray, notifications, logging and updates.
- **Automatic updates**: MacroHub checks this project's latest release at startup and every 6 hours. A newer build is downloaded and checked against its SHA-256 checksum. At startup it installs straight away (before any macro runs) and restarts; otherwise you get a notification and an *Update* button in the sidebar. The portable exe updates itself in place; an install in Program Files updates through the installer. Your settings and profiles are kept. You can turn both off in App settings → Updates, and *About → Check for updates* checks on demand.
- **System tray**: open, start/stop, pause/resume and exit. Closing the window always stops a running macro first; it never keeps running unseen.

**Global hotkeys** (work while Roblox is in front, and can be changed in App settings):
- **F6**: start / stop
- **F7**: pause / resume
- **F8**: emergency stop (stops and releases every key and mouse button)

Each macro also has its own calibration hotkeys.

Settings are stored in `%LocalAppData%\MacroHub` (profiles, app settings, logs), so they survive updates and uninstalling. To keep everything next to the exe instead, create an empty file called `portable.txt` beside `MacroHub.exe`. Settings from 3.x (the old `settings` folder next to the exe) are imported automatically the first time.

## Throw Food For Animals

### What the game does (research)
From community guides (bloxodes.com, ofzenandcomputing.com, axeetech.com, throwfoodforanimals.net, November 2026):
1. You stand on the throwing pad at your plot. A power meter (0–20) appears and its cursor moves up and down. Clicking stops it: green at the top is PERFECT (about +20 power).
2. The food flies by power, animals in that zone come for it, and caught animals go to your backpack. You then put them in your plot's pen.
3. Training on your plot's pull-up bar is automatic. A **purple x2 prompt** pops up every few seconds and gives bonus reps when clicked.

The guides don't document the plot or spawn layout: not where each of the 5 spawns is, nor the walk from each one to the line. So MacroHub doesn't guess routes. You record each route once and it recognises which spawn you're at.

### Throw mode
1. **Calibrate the meter**: on the Dashboard, under Setup → *Meter green zone* → **Calibrate**. You get a 4-second countdown to hover the middle of the green zone while the moving cursor isn't on it. Or hover it and press **F9**.
2. *Optional*: **Meter frame**. Capture a part of the meter that never changes colour. This makes detection stricter.
3. **Record the walk-back route**: pick the spawn number (1–5), go to where you spawn after a throw, click **Record** (or press **F11**), walk to the throw line in Roblox, then click **Stop recording** (or press F11 again). Do this once for each spawn you get. When you start recording, MacroHub saves a small thumbnail of the view so it can recognise that spawn later.
4. Stand on the line and press **F6**. Each cycle, it:
   - waits for the meter and clicks the moment the cursor reaches green;
   - checks that the meter disappeared, and clicks again if the game didn't take the click;
   - waits for the catch, recognises your spawn and replays that spawn's route;
   - stops walking as soon as the meter appears.

   After two misses it walks back again. After the miss limit (default 5) it pauses itself and tells you why.

Turn off *Recognise my spawn automatically* in Settings to always use the spawn picked on the dashboard.

### Train mode
1. Stand on the pull-up bar. When the purple x2 prompt appears, click **Calibrate** under *Purple x2 prompt* and hover its purple area. Or hover it and press **F10**.
2. Press **F6**. MacroHub looks for the prompt every 150 ms, moves the mouse to its centre and clicks. If the prompt is still there, it clicks again and counts a miss. The dashboard charts the measured time between prompts.

### Progression mode
Repeats a full loop: **train → walk to the line → throw → walk to the shop → buy upgrades → walk back to the bar**.

Setup (Dashboard → Setup, for each spawn you get):
1. Calibrate the **meter green zone**, the **training STOP button** and (optional) the **purple x2 prompt**.
2. Record the four routes for the spawn: walk-back (spawn → line), bar → line, line → shop, shop → bar.
3. For bar upgrades (optional): calibrate the **bar menu**: its window, close button and the next bar's buy button, plus its open button if it opens from an on-screen button (otherwise the open-bar-menu key, default E, is pressed at the bar). On upgrade cycles it buys the next bar at the bar, before training; the new bar replaces the old one automatically.
4. For food upgrades: calibrate the **shop window**, its **close button**, and up to 4 **buy buttons**. Capture each one while it shows as buyable. In Macro settings → Progression, set **Upgrade priority** (e.g. `2,1,4`).

Then stand at the pull-up bar and press F6. Every arrival is checked on screen: training starts (STOP visible), the meter appears, the shop opens. If a check fails, the macro **pauses and tells you** what to do; it never wanders. After you fix it and resume, it carries on from that phase. The dashboard shows the phase, training time left, throws this cycle, successes and failures, upgrades bought, the cycle number and an estimate of the next shop visit.

Settings (Macro settings → Progression): training time, throws per cycle, max throwing time, wait after a failed throw, what to do when throws keep failing (pause or continue), pause between phases, automatic upgrades on/off, shop visit every N cycles, upgrade priority, max purchases per visit, and Equip-after-buy. Save different setups as profiles.

How upgrades are judged: MacroHub can't read prices (that would need text recognition). A buy button is treated as affordable when it shows the colour you captured. A purchase only counts if the button changes after the click. Each slot is tried at most once per visit, so an unaffordable or unconfirmed one is skipped until the next visit. Upgrades that appear later need their button calibrated.

Not automated: putting caught animals in your pen. That's your choice and isn't reliably detectable.

### Using your PC while it runs
Roblox only accepts game input while its window is focused, and it pauses itself when minimized.
- **Train mode works in the background** (on by default): MacroHub reads the Roblox window even behind other windows. When a prompt appears, it switches to Roblox for about 0.2 s to click, then puts your window and cursor back. You'll see a brief flicker; keystrokes typed in that instant can go to Roblox. Don't minimize Roblox.
- **Throw mode needs Roblox in front.** It holds movement keys for seconds and times clicks to the millisecond, which isn't possible in the background with normal input. If you click away, it pauses itself and carries on when Roblox is back in front. The best legitimate alternative is to let it throw while you're away, or run Roblox on a second PC or virtual machine.

### Tuning
- **Speed profile** (Macro settings → Speed): Balanced uses your delays as set, Fast uses 70 % of them and Maximum 50 %. Only the waits after actions are scaled; timeouts that protect against getting stuck are not.
- Getting GREAT instead of PERFECT: calibrate a few pixels before the green zone's centre, along the cursor's path.
- "Couldn't recognise the spawn": lower *Spawn match needed* (Advanced), or re-record that spawn's route from where you actually appear.
- Laggy game: apply the **Laggy PC / server** preset in Macro settings.

## Fisch

How the game works (fisch.wiki, Sept–Nov 2026): hold to cast and release; SHAKE buttons appear at random spots while you wait (they only speed up the bite, and aren't needed with 100 %+ lure speed); then the reel minigame shows a white **control bar** and a dark-grey **fish line**. Holding moves the bar right and it drifts left on its own. Keep the fish in the bar until the progress bar below fills; if progress empties the line snaps. A higher **Control** stat makes the bar wider; MacroHub measures the bar on screen, so it adapts to any rod.

Setup: **none needed to start.** The reel bar (#F1F1F1), fish line (#434B5B) and SHAKE button (white) colours, and the reel strip's position (30–70 % across, 85.5 % down the Roblox window, so any resolution), use the values published by the open-source [DeepFish](https://github.com/yatonomacro/DeepFish) Fisch macro. Only the numbers are used, not its code. If something isn't detected, recapture that item in Dashboard → Setup. Optional: calibrate the **progress bar** (hover its filled part during a reel) so catches and lost fish can be told apart.

Then equip your rod (or set *Rod hotbar key*), face the water and press F6.

Tuning (Macro settings → Reel): *Look ahead* (raise for erratic fish, lower if the bar overshoots) and *Dead zone* (lower = tighter, busier steering), or use a preset.

Not built: OpenCV (a colour scan along one line is enough and adds no dependency), an AI screen assistant (it would send screenshots off your PC), separate rod-stat profiles (the bar is measured, so rod stats don't change the steering; use settings profiles for different setups), a bestiary and a live debug page (left for separate requests; the dashboard shows a live reel reading).

## Sol's RNG

Collects items and runs the obby by walking routes you record. Each route must start right after a character reset (Esc, R, Enter) and once you've respawned, because that's the only spot it can reliably start from.
1. Dashboard → Setup → **Item route 1** → Record, then walk to an item spot and stop on it. Press **F6** to finish. Repeat for up to 8 spots.
2. Optional: **Obby route**, and in Macro settings → Obby, how often to run it.
3. Turn on the game's auto roll, then press F6 to start.

## Adding another game
1. Add a class implementing `IGameMacro` in `app/MacroHub/Macros/`. Use `ThrowFoodForAnimals.cs` as the example: it declares its settings, calibrations, pickers, presets, statistics and `Step()`.
2. List it in `MacroCatalog.cs`.

The library, dashboard, settings, profiles, hotkeys, tray and safety checks then work for it automatically.

## Building and testing
Every push runs on GitHub Actions (`.github/workflows/build-exe.yml`) on Windows:
1. The unit tests (`tests/MacroHub.Tests`) cover settings validation, profiles and migration, import/export, routes, screen detection, the macro catalog, and engine start/stop/pause/error recovery/key release.
2. `dotnet publish` builds the single-file exe, with the icon and version info embedded.
3. `MacroHub.exe --selftest` runs, then `MacroHub.exe --smoketest`, which opens the real window, visits every page, opens the macro, switches modes, saves a setting and exits.
4. Inno Setup builds the installer, and the zip is packaged.
5. Everything is published to the `latest` release.

Build locally with the .NET 8 SDK:
```
dotnet test tests/MacroHub.Tests/MacroHub.Tests.csproj
dotnet publish app/MacroHub/MacroHub.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```
The icon is generated by `app/MacroHub/Assets/make_icon.py` (Python + Pillow).

**Not tested automatically:** anything that needs the real game. That covers meter timing and PERFECT rate, spawn recognition, route replay, x2 prompt detection, background clicks, and how the tray and toasts look on a real desktop. Check those in-game.
