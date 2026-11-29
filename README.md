# Throw Food For Animals – throw macro (AutoHotkey v2)

> **Just want to run it?** Download **[ThrowMacro.exe](https://github.com/mxyyxml/THROW/raw/claude/sweet-shannon-o50ygi/ThrowMacro.exe)**, put it in its own folder and double-click it.
> The `.ahk` file is the source code and the `.yml` file is the build recipe. You don't need either.

Automates the repetitive **throw** step. It uses only normal mouse and keyboard input:
no injection, no memory reading, no client changes.

## What the game loop is (from community guides, Nov 2026)

1. Train **Throw Power** on the pull-up bar at your base. Reps happen on their own while you stand there, so it already works AFK. A bonus pop-up appears every few seconds that you can click for extra reps.
2. Stand on the throwing pad. A **power meter (0–20)** shows, and its cursor moves up and down. **Click** to stop it. A stop in the green zone at the top (about 20) gives "PERFECT" (+~20 power), and just below gives "GREAT".
3. The food flies further with more power, and animals in the zone it lands in come for it and join your collection.
4. Put your best animals in your base pen. They earn cash every second, offline too.
5. Buy better food at the Food Shop (press **EQUIP** after you buy it), buy pen upgrades, and repeat.

Steps 2–3 are the repetitive part, so that's what this macro does. The other steps are occasional menu decisions, and the bar already trains by itself.

**Not confirmed by any source:** the exact PC input for the meter. The guides say "click"/"tap", so the default is a left click, but `ThrowKey` and `StartKey` are configurable. Check in game before you leave it running.

## Setup

1. Either:
   - **Portable exe (no install):** download [ThrowMacro.exe](https://github.com/mxyyxml/THROW/releases/latest/download/ThrowMacro.exe), put it in its own folder (e.g. `Desktop\ThrowMacro`) and double-click it. Windows SmartScreen may warn because the exe is unsigned; choose *More info → Run anyway*.
   - **Script:** install [AutoHotkey v2](https://www.autohotkey.com/) and double-click `ThrowMacro.ahk`. Without AutoHotkey installed, `.ahk` files just open in a text editor; use the exe instead.
2. On first run it creates `settings.ini` next to the exe/script (keep them in the same folder), and a small status window appears top-left.
3. In Roblox, stand on the throwing pad so the meter shows.
4. **Calibrate:** move the mouse over the middle of the green "perfect" zone, at a moment when the moving cursor is *not* on that spot, and press **F9**.
5. Click back into Roblox and press **F6**.

If Roblox runs as administrator, run the script as administrator too, or it won't get the hotkeys.

## Modes

Pick the mode in the dropdown of the status window, while the macro is stopped.

- **Throw (perfect meter):** stand on the throwing pad and calibrate with **F9** (see above). The macro waits for the green zone to show, then clicks the moment the cursor touches it. While it waits for the meter, it clicks once every `SkipClickInterval` ms to get past "tap to skip"/"tap to continue" screens; set that to `0` to turn this off.
- **Train (bar + 2x bonus):** stand on the pull-up bar; reps are automatic. When the 2x bonus pop-up shows, hover its main colour and press **F10** once. After that the macro scans the Roblox window for that colour and clicks it every time it appears. If it clicks things that aren't the pop-up, pick a more unusual part of the pop-up or lower `BonusVariation`. If it misses pop-ups, raise it.

## Hotkeys

| Key | Action |
|-----|--------|
| F6 | Start / stop (stops within about 10 ms and releases any held key) |
| F7 | Pause / resume |
| F8 | Exit the script |
| F9 | Calibrate the meter pixel (while not running) |
| F10 | Calibrate the 2x bonus pop-up colour (while not running) |

The macro also waits by itself whenever Roblox isn't the focused window, so it never clicks into other programs.

## How it decides when to click

- `MeterMode=pixel` (default, the reliable one): it waits until the calibrated pixel shows the green colour (the meter is up), then waits until that colour changes (the cursor is on it), then clicks. This doesn't depend on lag or frame rate.
- `MeterMode=timed`: it clicks a fixed `TimedClickDelay` ms after each cycle starts. Use this only if pixel detection doesn't work for your setup.

## Customising timings

Click **Edit settings** in the status window, change a value, save, then click **Reload settings**. You don't need to restart Roblox. All times are in milliseconds.

| Setting | Default | Meaning |
|---------|---------|---------|
| `AfterThrowDelay` | 2500 | Wait after a throw (food flight, catch, meter reset) |
| `BetweenThrowsDelay` | 500 | Extra pause before the next cycle |
| `MeterAppearTimeout` | 8000 | Max wait for the meter to appear; counts as a miss after |
| `MeterHitTimeout` | 4000 | Max wait for the cursor to reach the green zone |
| `TimedClickDelay` | 1200 | Timed mode only: delay before the click |
| `KeyHoldMs` | 40 | How long each click/key is held down |
| `PixelPollMs` | 0 | Pause between pixel checks; 0 = as fast as possible (best for PERFECT) |
| `SkipClickInterval` | 1000 | Click this often to skip "tap to continue" screens while waiting for the meter; 0 = off |
| `BonusVariation` | 20 | Train mode: colour tolerance for the 2x pop-up |
| `TrainPollMs` | 100 | Train mode: how often the screen is scanned for the pop-up |
| `BonusCooldown` | 800 | Train mode: wait after clicking a pop-up so it isn't clicked twice |
| `ColorVariation` | 40 | Colour tolerance (0–255); raise it if the green flickers |
| `MaxFailures` | 5 | Consecutive misses before it pauses itself |
| `ThrowKey` | LButton | Input that stops the meter |
| `StartKey` | *(empty)* | Optional key pressed before each throw, if your setup needs one |
| `NudgeMouse` | 1 | Moves the mouse 1 px before clicking (Roblox sometimes ignores still-mouse clicks) |
| `RequireRobloxFocus` | 1 | Only act while Roblox is the active window |

**Tuning tips**
- You get "GREAT" instead of "PERFECT" because the click is late. Calibrate a few pixels further along the cursor's path, *before* the green zone's centre.
- It keeps pausing with "Too many misses": recalibrate, because the meter moved, you changed resolution, or the green was captured with the cursor on it. Or raise `MeterAppearTimeout`.
- It throws again before the meter has reset: raise `AfterThrowDelay`.

## Anti-stuck behaviour

- Every wait has a timeout, so it never blocks forever.
- After `MaxFailures` misses in a row it pauses itself and tells you why.
- Any error stops the loop cleanly, shows the message in the window and releases held keys.
- Keys are also released on stop, pause and exit.
