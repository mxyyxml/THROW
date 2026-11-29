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
