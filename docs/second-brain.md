# Second brain: MacroHub

Living notes on what MacroHub is, how it's built, and what was learned building it.
Last updated: 2026-11-30 (version 6.2).

## What it is
A Windows desktop app (C# / WPF, .NET 8, single portable exe + installer) that runs macros for Roblox games using
only normal keyboard/mouse input and screen reading: no injection, no memory reading, no client changes.
Repo: `mxyyxml/THROW`. Every push builds on GitHub Actions and publishes the `latest` release; the app updates itself.

| Game | What the macro does | Calibration |
|---|---|---|
| Throw Food For Animals | Throw (PERFECT meter timing + walk back), Train (click the x2 prompt, works in background), Progression (train → throw → buy food + bar upgrades → repeat) | Meter pixel, x2 prompt colour, STOP button, shop/bar menus, routes per spawn (5 spawns) |
| Fisch | Cast (timed hold), click SHAKE, reel minigame with a predictive controller, catch/lost from the progress bar | None needed: defaults from the open-source DeepFish macro's published values; optional overrides |
| Sol's RNG | Reset character → walk recorded route to each item spot → collect; obby every N minutes | Record up to 8 item routes + obby route |

## Architecture (where things live)
- `app/MacroHub/Engine.cs`: runs one macro on a background thread; `Wait`/`CheckState` make stop/pause act within ~10 ms; held keys always released; only sends input while Roblox is focused. Shared helpers: `PlayRoute`, `CaptureCursorPoint`, `FindInRoblox`, `RobloxClientRect`.
- `Macros/*.cs`: one class per game implementing `IGameMacro` (settings, calibrations, pickers, presets, stats, `Step`). Register in `MacroCatalog.cs`.
- `Settings.cs`: JSON settings in `%LocalAppData%\MacroHub`, profiles per macro, write-then-rename saves, damaged files backed up, unknown keys kept, invalid values reset to defaults on load (this is also how bad settings get auto-repaired).
- `Screen.cs` / `Input.cs` / `Native.cs`: GDI capture, colour matching, SendInput with scan codes, Win32 hotkeys.
- `RouteRecorder.cs`: low-level keyboard hook records movement keys with timing; `Engine.PlayRoute` replays and can stop early when an "arrived" check passes.
- UI: `MainWindow.*.cs` partials per page; design tokens in `App.xaml` (graphite + one amber accent, 4/6 px radii, sections with dividers).
- `Updater.cs`: checks GitHub release, verifies SHA-256 from GitHub's asset digest, refuses downgrades, keeps `MacroHub.previous.exe` for rollback.
- CI (`.github/workflows/build-exe.yml`): unit tests → publish → `--selftest` → `--smoketest` (opens real window, visits every page, saves PNG screenshots as an artifact) → installer → release.

## Lessons learned

### Process
- **Look at the real thing before designing.** The UI was "redesigned" twice blind and still looked generic. Making CI save screenshots of every page (and reviewing them) found real bugs immediately: clipped labels, text under buttons, a disabled button that looked enabled.
- **Measure before optimising.** A "faster pixel read" (cached GDI objects) measured ~17 ms both ways: the cost is one display refresh, not object creation. Reverted it. The real win was reading two pixels in one capture.
- **A flaky timing test is a coin flip.** Asserting "new < old" on near-equal timings failed randomly; removed it.
- **Research the game first, and say what sources don't state.** Wikis often lack exact controls/positions; when unknown, make it a calibration or a setting instead of guessing.
- **Borrow published constants, not code.** Open-source macros (e.g. DeepFish for Fisch) publish colours and screen fractions; using the numbers (with credit) removed all Fisch calibration. Their licences forbid redistributing code, so only values are used.
- **Ask when the answer changes the build.** "Where do you buy bars?" and "which game first?" saved building the wrong thing.
- **Push back on scope that adds nothing real**: module signing for compiled-in code, AI vision sending screenshots off-PC, OpenCV for a one-line colour scan.

### Windows / technical gotchas
- **F12 can't be a global hotkey**: Windows reserves it for debuggers; `RegisterHotKey` refuses silently and the key goes to the game (Roblox records video).
- **Never let a mouse click become a global hotkey.** Key-capture UI that accepts "next mouse click" saved LButton as Start/Stop and broke everything. Hotkeys are keyboard-only; capture cancels on outside clicks or page change.
- **`PrintWindow` makes DirectX games flicker.** Only use it when the game is behind another window; read the screen directly when it's in front.
- **Explorer caches icons per exe path.** After an in-place update, call `SHChangeNotify(SHCNE_ASSOCCHANGED)` or the old icon stays.
- **Dispose `Process` objects / don't enumerate processes in a loop**: it leaked handles every 150 ms. Cache the window handle while `IsWindow` says it exists.
- **A running exe can be renamed but not overwritten**: that's how self-update and rollback swap files.
- **Rollback must remember what it rolled back from**, or auto-update reinstalls it at the next start.
- **XAML resource keys share one dictionary**: a brush and a style both called `Card` breaks the build (happened twice).
- **WPF `RenderTargetBitmap` of the window** is enough for CI screenshots; no external tooling needed.
- **Roblox pauses when minimized**: background work needs it un-minimized (behind other windows is fine).

### Game mechanics notes
- Fisch: hold to cast; SHAKE is a white button at random spots (optional, only speeds the bite); reel = keep grey fish line inside the white bar (hold = right, release = drift left); progress bar below fills → catch, empties → line snaps. Steering on *predicted* positions (≈150 ms ahead, fish + bar velocity) beat reacting: 81–96 % vs 69–87 % in simulation.
- Throw Food For Animals: power meter 0–20, green top = PERFECT; 5 spawn plots; bars bought at a separate stand and replace automatically; food bought then EQUIP.
- Sol's RNG: community macro (dolphSol) collects items and does the obby by walking timed paths from a reset; reset = Esc → R → Enter.

## Still unverified in-game
All game behaviour (timings, detection, routes, upgrades, Fisch reel, Sol's routes) has only been tested in code, simulation and CI; none has been run against live Roblox by the developer.
