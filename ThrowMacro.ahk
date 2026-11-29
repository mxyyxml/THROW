; Throw Food For Animals - throw loop macro (AutoHotkey v2)
; Sends normal mouse/keyboard input only. All settings live in settings.ini.
#Requires AutoHotkey v2.0
#SingleInstance Force
SendMode "Event"            ; Roblox misses SendInput clicks more often than Event ones
CoordMode "Pixel", "Screen"
CoordMode "Mouse", "Screen"

global INI := A_ScriptDir "\settings.ini"
global S := Map()
global State := "Stopped"   ; Stopped | Running | Paused
global Looping := false
global Throws := 0, Fails := 0
global G, StatusTxt, InfoTxt

; [section, key, default]. A numeric default means the value must be an integer.
global DEFAULTS := [
    ["Keys",   "StartStopKey",       "F6"],
    ["Keys",   "PauseKey",           "F7"],
    ["Keys",   "ExitKey",            "F8"],
    ["Keys",   "CalibrateKey",       "F9"],
    ["Keys",   "ThrowKey",           "LButton"],
    ["Keys",   "StartKey",           ""],
    ["Timing", "MeterMode",          "pixel"],
    ["Timing", "TimedClickDelay",    1200],
    ["Timing", "MeterAppearTimeout", 8000],
    ["Timing", "MeterHitTimeout",    4000],
    ["Timing", "AfterThrowDelay",    2500],
    ["Timing", "BetweenThrowsDelay", 500],
    ["Timing", "KeyHoldMs",          40],
    ["Timing", "PixelPollMs",        5],
    ["Timing", "ColorVariation",     40],
    ["Timing", "MaxFailures",        5],
    ["Timing", "NudgeMouse",         1],
    ["Pixel",  "PixelX",             ""],
    ["Pixel",  "PixelY",             ""],
    ["Pixel",  "PixelColor",         ""],
    ["Window", "RequireRobloxFocus", 1],
    ["Window", "RobloxExe",          "RobloxPlayerBeta.exe"],
]

class StopSignal extends Error {
}

SelfTest()
LoadSettings()
BuildGui()
RegisterHotkeys()
OnExit((*) => ReleaseAll())
SetStatus("Stopped", "Ready. Press " S["StartStopKey"] " in Roblox to start.")

; ---------------------------------------------------------------- settings
LoadSettings() {
    if !FileExist(INI)
        for d in DEFAULTS
            IniWrite d[3], INI, d[1], d[2]
    for d in DEFAULTS {
        v := Trim(IniRead(INI, d[1], d[2], d[3]))
        if IsNumber(d[3]) && !IsInteger(v) {
            MsgBox d[2] " = '" v "' is not a whole number. Using " d[3] ".", "Settings", "Icon!"
            v := d[3]
        }
        S[d[2]] := IsInteger(v) ? Integer(v) : v
    }
    if !(S["MeterMode"] = "pixel" || S["MeterMode"] = "timed") {
        MsgBox "MeterMode must be pixel or timed. Using pixel.", "Settings", "Icon!"
        S["MeterMode"] := "pixel"
    }
}

RegisterHotkeys() {
    try {
        Hotkey S["StartStopKey"], (*) => ToggleRun()
        Hotkey S["PauseKey"], (*) => TogglePause()
        Hotkey S["ExitKey"], (*) => ExitApp()
        Hotkey S["CalibrateKey"], (*) => Calibrate()
    } catch as e {
        MsgBox "Invalid hotkey in settings.ini: " e.Extra, "Settings", "Iconx"
        ExitApp
    }
}

; ---------------------------------------------------------------- GUI
BuildGui() {
    global G, StatusTxt, InfoTxt
    G := Gui("+AlwaysOnTop +ToolWindow", "Throw Macro")
    G.SetFont("s12 bold")
    StatusTxt := G.AddText("w240 Center", "STOPPED")
    G.SetFont("s8 norm")
    InfoTxt := G.AddText("w240 r3", "")
    G.AddText("w240", S["StartStopKey"] " start/stop   " S["PauseKey"] " pause   "
        . S["CalibrateKey"] " calibrate   " S["ExitKey"] " exit`nMode: " S["MeterMode"])
    G.AddButton("w115", "Edit settings").OnEvent("Click", (*) => Run('notepad.exe "' INI '"'))
    G.AddButton("x+10 w115", "Reload settings").OnEvent("Click", (*) => Reload())
    G.OnEvent("Close", (*) => ExitApp())
    G.Show("NoActivate x10 y10")   ; never steal focus from Roblox
}

SetStatus(newState, msg := "") {
    global State
    State := newState
    StatusTxt.Text := StrUpper(newState) "   (throws: " Throws ")"
    StatusTxt.SetFont(newState = "Running" ? "c008000" : newState = "Paused" ? "cD07000" : "cC00000")
    if msg != ""
        SetMsg(msg)
}

SetMsg(msg) => InfoTxt.Text := FormatTime(, "HH:mm:ss") "  " msg

; ---------------------------------------------------------------- hotkeys
ToggleRun() {
    global Looping, Fails
    if State != "Stopped" {
        SetStatus("Stopped", "Stopped.")
        ReleaseAll()
        return
    }
    if S["MeterMode"] = "pixel" && S["PixelColor"] = "" {
        SetMsg("Not calibrated: show the meter, hover its green zone, press " S["CalibrateKey"] ".")
        return
    }
    Fails := 0
    SetStatus("Running", "Running.")
    if !Looping                     ; an interrupted loop thread just carries on
        SetTimer RunLoop, -1
}

TogglePause() {
    if State = "Running" {
        SetStatus("Paused", "Paused. Press " S["PauseKey"] " to resume.")
        ReleaseAll()
    } else if State = "Paused"
        SetStatus("Running", "Resumed.")
}

Calibrate() {
    if State = "Running" {
        SetMsg("Pause or stop before calibrating.")
        return
    }
    MouseGetPos &x, &y
    c := PixelGetColor(x, y)
    IniWrite x, INI, "Pixel", "PixelX"
    IniWrite y, INI, "Pixel", "PixelY"
    IniWrite c, INI, "Pixel", "PixelColor"
    S["PixelX"] := x, S["PixelY"] := y, S["PixelColor"] := c
    SetMsg("Calibrated " x "," y " colour " c)
}

; ---------------------------------------------------------------- main loop
RunLoop() {
    global Looping, Throws, Fails
    Looping := true
    try {
        loop {
            if DoThrow() {
                Throws++, Fails := 0
                SetStatus(State, "Throw #" Throws " done.")
            } else {
                Fails++
                SetMsg("Meter not seen in time (" Fails "/" S["MaxFailures"] "). Retrying.")
                if Fails >= S["MaxFailures"] {
                    Fails := 0
                    SetStatus("Paused", "Too many misses. Check calibration/timeouts, then resume.")
                }
            }
            Wait(S["BetweenThrowsDelay"])
        }
    } catch StopSignal {
        ; normal stop
    } catch as e {
        SetStatus("Stopped", "Error: " e.Message)
    } finally {
        ReleaseAll()
        Looping := false
    }
}

; Returns true if a throw was sent, false if the meter timed out.
DoThrow() {
    if S["StartKey"] != ""
        Tap(S["StartKey"])
    if S["MeterMode"] = "timed" {
        Wait(S["TimedClickDelay"])
    } else {
        ; 1) wait for the meter to show (target pixel = its green colour)
        ; 2) wait for the moving cursor to cover it (pixel stops matching)
        if !WaitPixel(true, S["MeterAppearTimeout"]) || !WaitPixel(false, S["MeterHitTimeout"])
            return false
    }
    Tap(S["ThrowKey"])
    Wait(S["AfterThrowDelay"])
    return true
}

WaitPixel(wantMatch, timeout) {
    end := A_TickCount + timeout
    while A_TickCount < end {
        CheckState()
        if ColorMatch(PixelGetColor(S["PixelX"], S["PixelY"]), S["PixelColor"], S["ColorVariation"]) = wantMatch
            return true
        Sleep S["PixelPollMs"]
    }
    return false
}

; ---------------------------------------------------------------- helpers
; Sleep in small slices so stop/pause take effect within ~10 ms.
Wait(ms) {
    end := A_TickCount + ms
    while A_TickCount < end {
        CheckState()
        Sleep Min(10, end - A_TickCount)
    }
    CheckState()
}

; Throws StopSignal when stopped; blocks while paused or Roblox is not focused.
CheckState() {
    told := false
    loop {
        if State = "Stopped"
            throw StopSignal()
        if State = "Running" && RobloxFocused()
            return
        if State = "Running" && !told {
            SetMsg("Waiting for the Roblox window to be focused...")
            told := true
        }
        Sleep 50
    }
}

RobloxFocused() => !S["RequireRobloxFocus"] || WinActive("ahk_exe " S["RobloxExe"])

Tap(key) {
    if S["NudgeMouse"] && InStr(key, "Button") {
        MouseMove 1, 0, 0, "R"      ; Roblox can ignore clicks from a mouse that hasn't moved
        MouseMove -1, 0, 0, "R"
    }
    Send "{" key " down}"
    Sleep S["KeyHoldMs"]            ; plain Sleep: the key must always be released
    Send "{" key " up}"
}

ReleaseAll() {
    for k in ["ThrowKey", "StartKey"]
        if S.Has(k) && S[k] != "" && GetKeyState(S[k])
            Send "{" S[k] " up}"
}

ColorMatch(c1, c2, tol) {
    c1 := Integer(c1), c2 := Integer(c2)
    loop 3 {
        shift := 8 * (A_Index - 1)
        if Abs(((c1 >> shift) & 0xFF) - ((c2 >> shift) & 0xFF)) > tol
            return false
    }
    return true
}

SelfTest() {
    if !ColorMatch("0x20C040", "0x28B848", 10) || ColorMatch("0x20C040", "0xFFFFFF", 40)
        || !ColorMatch(0x000000, 0x000000, 0)
        throw Error("ColorMatch self-test failed")
}
