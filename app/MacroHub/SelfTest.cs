namespace MacroHub;

/// Quick checks of the parsing/matching logic. Runs at startup and in CI (MacroHub.exe --selftest).
/// The full test suite is in tests/MacroHub.Tests.
static class SelfTest
{
    public static void Run()
    {
        Check(Screen.Match(0x20C040, 0x28B848, 10) && !Screen.Match(0x20C040, 0xFFFFFF, 40) && Screen.Match(0, 0, 0), "colour match");
        Check(Screen.TryParseColor("#20C040", out var c) && c == 0x20C040 && !Screen.TryParseColor("#12", out _), "colour parse");
        Check(Screen.ToHex(0x20C040) == "#20C040", "colour format");

        var p = Engine.ParsePath("s:1200, a:300, wait:50");
        Check(p.Count == 3 && p[1].Key == "a" && p[1].Ms == 300 && Engine.ParsePath("").Count == 0, "walk path");
        Check(Throws(() => Engine.ParsePath("s1200")) && Throws(() => Engine.ParsePath("nokey:10")), "bad walk path rejected");

        var route = RouteRecorder.Parse("W+0;W-850;A+900;A-1200");
        Check(route.Count == 4 && RouteRecorder.Serialize(route) == "W+0;W-850;A+900;A-1200", "route round trip");

        Check(Input.TryVk("F6", out var f6) && f6 == 0x75, "F6 key");
        Check(Input.TryVk("s", out var s) && s == 0x53 && Input.TryVk("1", out var one) && one == 0x31, "letter/digit keys");
        Check(Input.TryVk("LButton", out var lb) && lb == 1 && Input.IsMouse("LButton") && !Input.IsMouse("s"), "mouse buttons");
        Check(!Input.TryVk("nope", out _) && !Input.TryVk("65", out _) && !Input.TryVk("", out _), "bad keys rejected");

        var a = new byte[Fingerprint.Cols * Fingerprint.Rows];
        Check(Fingerprint.Similarity(a, a) == 100 && Fingerprint.Similarity(a, Enumerable.Repeat((byte)255, a.Length).ToArray()) == 0, "fingerprint");
    }

    static bool Throws(Action a)
    {
        try { a(); return false; }
        catch { return true; }
    }

    static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Self-test failed: " + what);
    }
}
