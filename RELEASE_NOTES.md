# MacroHub 6.2

## Fixed
- **Desktop / taskbar icon still showed the old logo**: Windows caches icons per exe path, so an update in place kept the old picture. The first start of each new version now tells Windows to refresh its icon cache.
- **Rollback was undone at the next start**: going back to the previous version now remembers the version you left and never auto-installs it again (you can still install it by hand from About). The rejected version is deleted instead of becoming the new "previous version".
- **Handle leak in background training**: looking up the Roblox window created process objects every 150 ms and never released them. The window is now remembered while it exists, and lookups clean up after themselves.
- **Logs grew forever**: log and crash files older than 14 days are now deleted at startup (only MacroHub's own files).
- Switching games while a calibration or route recording was pending left it stranded. That's now blocked with a message.

## Accessibility
- The sidebar and segmented buttons (mode, spawn, log filter) now show keyboard focus. The icon-only buttons (minimize, maximize, close, restart, clear) have names for screen readers.

# MacroHub 6.1

## Interface polish (reviewed from screenshots of the running app, two passes)
- The status line says what's actually happening: **Running**, **Paused**, **Calibrating**, **Waiting for Roblox** (Roblox isn't the focused window), **Stopped after an error** (hover for the error) or **Stopped**. The title-bar chip shows calibrating too.
- **Start stays disabled until setup is complete**, with the reason on hover, so a half-configured macro can't start by accident (F6 still checks the same way). Disabled buttons are neutral grey instead of a dimmed accent.
- Each game has a consistent **monogram tile** (TF, Fi, SR) instead of three unrelated icons, and the open game is marked in the Library with a thin accent edge.
- Setup list: the how-to ("Click Calibrate, do it in Roblox, press F6") is said once. Finished steps show just their name, and the next step's instructions aren't repeated under it.
- The chart only appears once there's data. The hotkey hint is shorter, and the activity search has a placeholder.
- At the minimum window size, the game title and status line shorten with an ellipsis instead of being cut off.

No macro, detection, hotkey or settings behaviour changed. The two additions are read-only status flags (waiting for focus, last error).

# MacroHub 6.0.1

## Fixed: hotkeys and calibration stopped working
- Cause: when setting a key in Settings, the next mouse click anywhere was captured as **LButton** and saved as that hotkey. A global hotkey on the left mouse button fires on every click, or is refused, so Start/Stop and calibration broke. A pending capture also left every hotkey switched off.
- Hotkeys (start/stop, pause, emergency, capture, calibrate) are now keyboard-only. Any hotkey saved as a mouse button is **reset to its default automatically** when this version starts.
- A mouse button is only accepted for input settings (like the throw button), and only when you click on the capture button itself. Clicking anywhere else cancels the capture. Leaving the page also cancels it and turns the hotkeys back on.
- Saving macro settings now refuses a calibration hotkey that clashes with a global hotkey.

# MacroHub 6.0

## New: Sol's RNG
- Item collection and the obby, done the way the community macro (dolphSol) does them: by walking set paths. You record a route to each item spot (up to 8) and the obby, each starting right after a character reset (Esc → R → Enter), so every replay starts from spawn.
- Loop: reset → walk to a spot → press the collect key → next spot, then wait for items to respawn. The obby runs every N minutes for its luck buff. Keep the game's own auto roll on while it runs.
- Not included: rare-aura detection (no published way to detect auras, and the wiki was unreachable) and auto-reconnect.

## Security & privacy page
- States what MacroHub can do (input only to the focused Roblox window, screen reading of Roblox only, network only to GitHub for updates, no telemetry, its own data folder only), shows whether it's running as administrator and the SHA-256 of this exe, the last update verification, and **what isn't protected**: malware already on your PC, a compromised repository, and game rules.
- **Rollback**: the version replaced by an update is kept as MacroHub.previous.exe, with a button to go back to it. It won't auto-update straight back.
- Not added, on purpose: module signing and manifests. Every game is compiled into the exe and nothing downloaded is run except a verified update, so per-module signatures would protect nothing.

# MacroHub 5.1

## Calibration without a time limit
- **F6 captures while you calibrate**: after clicking Calibrate, or while recording a route, the start/stop key captures instead of starting the macro. The separate capture key is now an optional extra.
- Fixed: the capture key didn't work. F12 is reserved by Windows, so the hotkey was refused and the key went to Roblox (which records video). The default is now **Home**, F12 is rejected for every hotkey, and existing F12 settings move to Home automatically.
- Fisch works without calibration: reel, fish and SHAKE colours and the reel strip position default to values published by the DeepFish macro (numbers only, not code), scaled to the Roblox window. Recapture any of them if detection fails.
- New **Capture key** (now Home, App settings → Global hotkeys). Click **Calibrate** on a setup step, take as long as you need to hover the spot in the game, then press F12. The 4-second countdown is gone. F12 also finishes a route recording. Each step's instructions now show in the Setup list, and the per-step shortcuts (F9/F10/F11) still work.

## New: Fisch
A second macro in the Library, separate from Throw Food For Animals (which is unchanged).
- **Cast**: holds the cast button for a set time, the same cast every time. Cast power only changes distance (fisch.wiki).
- **Bite**: watches for the reel minigame and clicks **SHAKE** buttons wherever they appear (found by colour). A button still in the same place after two clicks counts as missed.
- **Reel**: reads one line across the minigame track about 60 times a second, finds the white control bar and the grey fish line, and holds or releases to keep the fish in the bar. It steers on where both are *heading* (look-ahead), which beat reacting to current positions in a physics simulation (81–96 % vs 69–87 % of the time inside the bar).
- **Result**: catch or lost is read from the progress bar (if calibrated). "Perfect (as detected)" means MacroHub never saw the fish leave the bar, which isn't the game's own judgement.
- Session numbers: casts, catches, lost, success rate, unknown results, SHAKE clicks and misses, no-bite casts, average reel and cycle time, and a live reel reading.
- Everything on screen is calibrated (no fixed coordinates), and presets are available for erratic fish, small control bars and calm fish.

Not tested in Roblox. See README → Fisch.

# MacroHub 5.0

## Redesign
Reviewed from real screenshots of the running app (rendered by CI) instead of designed blind.
- New identity: graphite neutrals with a single amber accent, matching the new icon. Small corner radii (4 px on controls, 6 px on panels), no gradients, no glows.
- New icon: an "M" monogram whose middle stroke is an amber "press" chevron. Exported at 16–256 px, with a thin rim so it stays visible on dark taskbars.
- Sections and hairline dividers instead of a card around everything. Sentence-case headings instead of upper-case labels.
- Dashboard: a header with mode and profile, then one status strip with Start / Pause / Restart / Emergency stop. A **Next step** prompt shows only the one setup step still needed. Session numbers are a compact label/value list (tiles are gone), and setup is one line per step with its instructions on hover.
- Library is a list, and settings are plain sections. Presets moved next to Save. The activity log has search. The duplicate Start button in the sidebar is gone.
- Fixed: setup labels were clipped behind their buttons, and text in the library and the status line was cut off.

# MacroHub 4.4

## New in 4.4
- Fixed: the screen flashed while training. Background mode now reads Roblox the normal way whenever it's in front and only uses the flicker-prone background capture while Roblox is behind another window.
- Faster meter checks: with the optional meter frame calibrated, the green point and the frame are now read in one screen capture instead of two. Each capture costs about one display refresh (~17 ms measured in CI), so this doubles the check rate. Arrival checks look every 10 ms instead of 50 ms.
- Speed profile (Balanced / Fast / Maximum) in Macro settings scales every 'wait after' delay. Safety timeouts are never shortened.
- Progression dashboard: bars bought and average cycle time (measured).
- Session report in the activity log whenever a macro stops.

# MacroHub 4.3

## New in 4.3
- Progression mode also buys the next pull-up bar: on upgrade cycles, at the bar before training. The bar menu opens from a calibrated on-screen button or a key, and the purchase is confirmed by the buy button changing.

# MacroHub 4.2

## New in 4.2
- Throw Food For Animals: **Progression mode**. Trains for a set time, walks to the line, throws a set number of times, buys upgrades in your priority order, walks back to the bar and repeats. Every arrival is checked on screen and it pauses instead of walking blind. Routes are recorded per spawn, and there's a live phase, timer and progress dashboard.

# MacroHub 4.1

## New in 4.1
- Automatic updates: checks the latest GitHub release at startup and every 6 hours, verifies the download's SHA-256 checksum, installs and restarts. It installs on its own only at startup, before any macro runs; otherwise it asks first. Settings and profiles are kept. Can be turned off in App settings → Updates.

# MacroHub 4.0

## New
- Complete redesign: sidebar navigation, library, dashboard, settings, activity log and About page, with a consistent dark design, accent colours and restrained animations (they turn off when Windows' "Animation effects" setting is off).
- New MacroHub icon, embedded in the exe, the installer, the taskbar and the tray.
- Installer (`MacroHub-Setup.exe`) with Start menu and desktop shortcuts and an uninstaller, plus the portable `MacroHub.exe`.
- System tray: minimize to the tray, start/stop, pause/resume and exit from the tray menu.
- Profiles: several named configurations per macro, with import/export and presets.
- Settings use proper controls (switches, sliders, dropdowns, key capture), validation, an unsaved-changes warning and an Advanced section.
- Activity log with severity levels, filters, export and an optional daily log file. Toasts appear only for important events.
- Global emergency stop (F8) that releases every key and mouse button.

## Throw Food For Animals
- Spawn handling: record the walk-back route once for each of the 5 spawns. MacroHub recognises which spawn you're at from a thumbnail of the view and replays the matching route. It never replays a route for a spawn it doesn't recognise without telling you.
- Throws are confirmed: if the meter doesn't disappear after the click, the click is retried.
- Optional "meter frame" calibration makes meter detection stricter.
- Recovery: after two misses it walks back again, and it pauses itself after the miss limit.
- Training: missed clicks are detected and retried, background mode keeps working while you use your PC, and the time between x2 prompts is measured.
- Guided calibration with a countdown and on-screen instructions.

## Upgrading from 3.x
Settings from the old `settings` folder next to the exe are imported automatically into the "Default" profile. Settings now live in `%LocalAppData%\MacroHub`, so they survive updates. Put a file called `portable.txt` next to the exe to keep them beside it instead.

## Known limits
- Throw mode needs Roblox in front: Roblox only accepts game input while it's focused. Training can run in the background.
- Not tested against the live game by the developers of this build. See README → Testing.
