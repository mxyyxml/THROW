using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace MacroHub;

public sealed record UpdateInfo(string Version, string ExeUrl, string? ExeSha256, string SetupUrl, string? SetupSha256);

/// Checks the project's latest GitHub release and installs a newer build.
/// Portable / per-user installs: the running exe is renamed (Windows allows that) and replaced, then restarted.
/// Read-only installs (e.g. Program Files): the installer runs silently instead.
/// Every download is checked against the SHA-256 that GitHub lists for the file.
public static class Updater
{
    const string LatestApi = "https://api.github.com/repos/mxyyxml/THROW/releases/latest";

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("MacroHub-Updater");   // GitHub requires a user agent; nothing personal is sent
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "MacroHub.exe");
    static string PreviousPath => Path.Combine(Path.GetDirectoryName(ExePath)!, "MacroHub.previous.exe");

    /// What the last download was checked against, for the Security page.
    public static string LastVerification { get; private set; } = "No update downloaded this session.";

    public static bool CanRollBack => File.Exists(PreviousPath);

    /// The newer release, or null if this build is current.
    public static async Task<UpdateInfo?> Check(CancellationToken ct = default)
    {
        var json = await Http.GetStringAsync(LatestApi, ct);
        var (versionUrl, info) = ParseRelease(json);
        var remote = (await Http.GetStringAsync(versionUrl, ct)).Trim();
        return IsNewer(remote, AppInfo.Build) ? info with { Version = remote } : null;
    }

    /// Reads the asset links (and their SHA-256 digests) from a GitHub "release" JSON document.
    public static (string VersionUrl, UpdateInfo Info) ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var assets = doc.RootElement.GetProperty("assets").EnumerateArray()
            .ToDictionary(a => a.GetProperty("name").GetString() ?? "", a => a, StringComparer.OrdinalIgnoreCase);
        string Url(string name) => assets.TryGetValue(name, out var a)
            ? a.GetProperty("browser_download_url").GetString()!
            : throw new InvalidDataException($"The release has no {name}.");
        string? Sha(string name) => assets.TryGetValue(name, out var a) && a.TryGetProperty("digest", out var d)
            && d.ValueKind == JsonValueKind.String && d.GetString()!.StartsWith("sha256:") ? d.GetString()![7..] : null;
        return (Url("version.txt"), new UpdateInfo("", Url("MacroHub.exe"), Sha("MacroHub.exe"), Url("MacroHub-Setup.exe"), Sha("MacroHub-Setup.exe")));
    }

    /// Builds look like "4.1.0+abc1234". Newer = higher version, or same version from a different CI commit.
    public static bool IsNewer(string remote, string local)
    {
        static (Version V, string Sha) Split(string s)
        {
            var parts = s.Trim().Split('+', 2);
            return (Version.TryParse(parts[0], out var v) ? v : new Version(0, 0), parts.Length > 1 ? parts[1] : "");
        }
        var (rv, rs) = Split(remote);
        var (lv, ls) = Split(local);
        if (rv != lv) return rv > lv;
        return rs != "" && ls != "" && !rs.Equals(ls, StringComparison.OrdinalIgnoreCase);
    }

    /// Downloads and installs the update, then starts the new version. The caller must exit the app afterwards.
    public static async Task Install(UpdateInfo u, IProgress<double> progress, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(ExePath)!;
        if (CanWrite(dir))
        {
            var fresh = ExePath + ".new";
            await Download(u.ExeUrl, fresh, u.ExeSha256, progress, ct);
            var old = ExePath + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(ExePath, old);            // a running exe can be renamed, not overwritten
            try { File.Move(fresh, ExePath); }
            catch { File.Move(old, ExePath); throw; }   // put the working version back
            Process.Start(new ProcessStartInfo(ExePath, $"--after-update {Environment.ProcessId}") { UseShellExecute = false });
        }
        else
        {
            var setup = Path.Combine(Path.GetTempPath(), "MacroHub-Setup.exe");
            await Download(u.SetupUrl, setup, u.SetupSha256, progress, ct);
            Process.Start(new ProcessStartInfo(setup, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS") { UseShellExecute = true });
        }
    }

    static async Task Download(string url, string path, string? sha256, IProgress<double> progress, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? 0, read = 0;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(path))
        {
            var buf = new byte[81920];
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                read += n;
                if (total > 0) progress.Report((double)read / total);
            }
        }
        if (sha256 == null)
            LastVerification = $"{Path.GetFileName(path)}: GitHub listed no checksum, so it couldn't be verified ({DateTime.Now:g}).";
        else
        {
            await using var f = File.OpenRead(path);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(f, ct));
            if (!hash.Equals(sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                LastVerification = $"{Path.GetFileName(path)}: REJECTED, checksum mismatch ({DateTime.Now:g}).";
                throw new InvalidDataException("The download was damaged (checksum mismatch). Nothing was changed.");
            }
            LastVerification = $"{Path.GetFileName(path)}: SHA-256 matched GitHub's ({hash[..12]}…, {DateTime.Now:g}).";
        }
    }

    static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".macrohub-write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    /// Keeps the exe replaced by the last update as MacroHub.previous.exe (the rollback copy).
    public static void CleanupOld()
    {
        try { if (File.Exists(ExePath + ".old")) File.Move(ExePath + ".old", PreviousPath, true); } catch { /* still in use: next start */ }
        try { File.Delete(ExePath + ".new"); } catch { }
        try { File.Delete(ExePath + ".rolledback"); } catch { }
    }

    /// Swaps back to the rollback copy and starts it (without auto-updating straight back). The caller exits.
    public static void RollBack()
    {
        if (!CanRollBack) throw new InvalidOperationException("There's no previous version to go back to.");
        var bad = ExePath + ".rolledback";   // deleted on the next start, never offered as "previous"
        if (File.Exists(bad)) File.Delete(bad);
        File.Move(ExePath, bad);
        try { File.Move(PreviousPath, ExePath); }
        catch { File.Move(bad, ExePath); throw; }
        Process.Start(new ProcessStartInfo(ExePath, $"--after-update {Environment.ProcessId} --no-auto-update --rolled-back {AppInfo.Build}") { UseShellExecute = false });
    }

    public static async Task<string> HashOfSelf()
    {
        await using var f = File.OpenRead(ExePath);
        return Convert.ToHexString(await SHA256.HashDataAsync(f));
    }
}
