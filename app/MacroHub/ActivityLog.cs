using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;

namespace MacroHub;

public enum LogLevel { Info, Success, Warning, Error }

public sealed record LogEntry(DateTime Time, LogLevel Level, string Source, string Message)
{
    public string TimeText => Time.ToString("HH:mm:ss");
    public string Line => $"{Time:yyyy-MM-dd HH:mm:ss}  {Level,-7}  {Source,-24}  {Message}";
}

/// In-app activity log (bounded) with an optional daily log file. Safe to call from any thread.
public sealed class ActivityLog
{
    const int MaxEntries = 1000;
    readonly Dispatcher? _ui;
    readonly object _fileLock = new();

    public ObservableCollection<LogEntry> Entries { get; } = new();
    public bool ToFile { get; set; }
    public event Action<LogEntry>? Added;

    public ActivityLog(Dispatcher? ui) => _ui = ui;

    public void Add(LogLevel level, string source, string message)
    {
        var e = new LogEntry(DateTime.Now, level, source, message);
        if (ToFile) WriteFile(e);
        if (_ui == null || _ui.CheckAccess()) Append(e);
        else _ui.BeginInvoke(() => Append(e));
    }

    void Append(LogEntry e)
    {
        Entries.Add(e);
        while (Entries.Count > MaxEntries) Entries.RemoveAt(0);
        Added?.Invoke(e);
    }

    void WriteFile(LogEntry e)
    {
        try
        {
            lock (_fileLock)
            {
                Directory.CreateDirectory(Paths.Logs);
                File.AppendAllText(System.IO.Path.Combine(Paths.Logs, $"macrohub-{e.Time:yyyy-MM-dd}.log"), e.Line + Environment.NewLine);
            }
        }
        catch { /* a full or locked disk must never take the app down */ }
    }

    public void Clear() => Entries.Clear();

    /// Deletes log and crash files older than `keep`, so the logs folder doesn't grow forever. Returns how many.
    public static int PruneOldFiles(string dir, TimeSpan keep)
    {
        if (!Directory.Exists(dir)) return 0;
        int n = 0;
        foreach (var f in Directory.GetFiles(dir, "macrohub-*.log").Concat(Directory.GetFiles(dir, "crash-*.txt")))
            try { if (File.GetLastWriteTime(f) < DateTime.Now - keep) { File.Delete(f); n++; } }
            catch { /* in use or read-only: try again next start */ }
        return n;
    }

    public void Export(string file) => File.WriteAllLines(file, Entries.Select(e => e.Line));
}
