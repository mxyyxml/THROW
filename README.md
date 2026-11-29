# Macro Hub

A small Windows app that runs Roblox macros, starting with **Throw Food For Animals**.
It only sends normal keyboard and mouse input and reads the screen. It doesn't inject code,
read game memory or change the Roblox client.

> **Download:** **[MacroHub.exe](https://github.com/mxyyxml/THROW/releases/latest/download/MacroHub.exe)**. Put it in its own folder (e.g. `Desktop\MacroHub`) and double-click it. There's nothing to install.
> Windows SmartScreen may warn because the exe isn't code-signed: click *More info → Run anyway*.

Settings are saved in a `settings` folder next to the exe, so keep the exe in a folder you can write to.

## Using it

1. Start the app. A loader runs, then the **Library** shows the available games.
2. Click **Open** on Throw Food For Animals.
3. Pick a mode, do the one-time setup (the **Setup** box shows what's missing), then press **F6** in Roblox.

| Key | Action |
|-----|--------|
| F6 | Start / stop. It stops within about 10 ms and releases every held key. |
| F7 | Pause / resume |
| F8 | Close the app |
| F9 | Calibrate the throw meter |
| F10 | Calibrate the 2x bonus pop-up |

All keys can be changed in **Settings**. The macro only acts while Roblox is the focused window. If you click away, it lets go of keys and waits.

## Throw Food For Animals

**Throw mode** (stand on the throw line):
1. Let the power meter show, hover the middle of the green zone while the moving cursor isn't on it, and press **F9**.
2. Press **F6**. On every cycle the macro:
   - holds the **walk key** (default `S`) until the meter shows, which means you're back on the line;
   - waits for the cursor to touch green and clicks at once for PERFECT;
   - waits for the food to land, then runs the optional extra walk steps and repeats.

   While it waits for the meter, it also clicks once a second to get past "tap to skip / continue" screens.
3. If the walk goes the wrong way, change **Walk key** in Settings (usually `w` or `s`, depending on where you end up after a throw and where the camera faces). For a fixed route, use **Extra walk after each throw**, e.g. `s:1200, a:300, wait:500`.

**Train mode** (stand on the pull-up bar; reps happen on their own):
1. When a 2x bonus pop-up appears, hover its main colour and press **F10**.
2. Press **F6**. The macro scans the Roblox window every 100 ms. When it finds a patch of that colour big enough to be the pop-up, it moves the mouse to the centre and clicks.
3. The log shows how far apart the pop-ups actually are ("5.1 s since last, avg 4.9 s"), so you can tune **Wait after a click** to match.

**Tuning**
- You get GREAT instead of PERFECT: press F9 a little before the green zone, along the cursor's path.
- It keeps auto-pausing with "Too many misses": recalibrate (the meter moved, or the resolution changed), or check the walk key.
- Train mode clicks the wrong thing: press F10 on a more unusual part of the pop-up, or raise **Min pop-up size**.

If Roblox runs as administrator, run Macro Hub as administrator too.

## Adding another game

1. Copy `app/MacroHub/Macros/ThrowFoodForAnimals.cs` to a new class that implements `IGameMacro`. It declares its modes, settings, calibrations and `Step()`.
2. Add it to the `_macros` list at the top of `MainWindow.xaml.cs`.

The library, settings page, hotkeys, start/stop/pause and the safety checks work for it automatically.

## Building

Every push builds the exe on GitHub Actions (`.github/workflows/build-exe.yml`) and runs its self-test (`MacroHub.exe --selftest`). The result is published to the `latest` release. To build locally, use the .NET 8 SDK:

```
dotnet publish app/MacroHub/MacroHub.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```
