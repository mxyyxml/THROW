using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using Microsoft.Win32;

namespace MacroHub;

public partial class MainWindow
{
    ICollectionView? _logView;

    void BuildActivity()
    {
        _logView = CollectionViewSource.GetDefaultView(_log.Entries);
        LogListBox.ItemsSource = _logView;
        ApplyLogFilter();
    }

    void LogFilter_Changed(object s, RoutedEventArgs e) => ApplyLogFilter();

    void ApplyLogFilter()
    {
        if (_logView == null) return;
        LogSearchHint.Visibility = LogSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var min = LogErr.IsChecked == true ? LogLevel.Error : LogWarn.IsChecked == true ? LogLevel.Warning : LogLevel.Info;
        var q = LogSearch.Text.Trim();
        _logView.Filter = o => o is LogEntry e
            && (min == LogLevel.Info || e.Level == LogLevel.Error || (min == LogLevel.Warning && e.Level == LogLevel.Warning))
            && (q.Length == 0 || e.Message.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Source.Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    void ClearLog_Click(object s, RoutedEventArgs e)
    {
        _log.Clear();
        RefreshRecent();
    }

    void ExportLog_Click(object s, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "Text file (*.txt)|*.txt", FileName = $"macrohub-activity-{DateTime.Now:yyyyMMdd-HHmm}.txt" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            _log.Export(dlg.FileName);
            Notify(LogLevel.Success, "Exported", "Activity log saved.");
        }
        catch (Exception ex) { Notify(LogLevel.Error, "Export failed", ex.Message); }
    }
}
