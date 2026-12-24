using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ConsoleMode.Features.Audio;
using ConsoleMode.Features.Display.Monitors;
using ConsoleMode.Features.Display.Profiles;
using ConsoleMode.Features.Launchers;
using ConsoleMode.Infrastructure;
using ConsoleMode.Localization;
using ConsoleMode.UI;
using ConsoleMode.UI.Dialogs;
using ConsoleMode.UI.Settings;

namespace ConsoleMode.UI.Views;

public sealed partial class SettingsWindow : Window
{
    private void SubscribeLog()
    {
        if (_logSubscribed)
        {
            return;
        }

        AppLogger.LineWritten += OnLogLine;
        _logSubscribed = true;

        _logBuffer.Seed(AppLogger.GetRecentLines(500));
        UpdateLogView(scrollToEnd: true);
    }

    private void OnLogLine(string line)
    {
        _logBuffer.Enqueue(line);
    }

    private void FlushLogBuffer()
    {
        if (_isClosed || !_sessionActive)
        {
            return;
        }

        if (!_logBuffer.Flush())
        {
            return;
        }

        if (Tabs.SelectedItem == LogTab)
        {
            UpdateLogView(scrollToEnd: true);
        }
    }

    private void UpdateLogView(bool scrollToEnd)
    {
        if (_isClosed)
        {
            return;
        }

        LogTextBox.Text = _logBuffer.Lines.Count == 0
            ? Localizer.Get("NoLogEntries")
            : string.Join(Environment.NewLine, _logBuffer.Lines);

        if (scrollToEnd)
        {
            LogTextBox.CaretIndex = LogTextBox.Text?.Length ?? 0;
            LogTextBox.SelectionStart = LogTextBox.CaretIndex;
            LogTextBox.SelectionEnd = LogTextBox.CaretIndex;
        }
    }

    private async void ExportLog_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var target = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Localizer.Get("ExportLogTitle"),
                SuggestedFileName = $"ConsoleMode-log-{DateTime.Now:yyyyMMdd-HHmmss}.log",
                DefaultExtension = "log",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("Log") { Patterns = new[] { "*.log", "*.txt" } },
                },
                ShowOverwritePrompt = true,
            });

            if (target is null)
            {
                return;
            }

            var content = File.Exists(AppPaths.LogPath)
                ? await File.ReadAllTextAsync(AppPaths.LogPath)
                : string.Join(Environment.NewLine, _logBuffer.Lines);

            await File.WriteAllTextAsync(target.Path.LocalPath, content);
            SetStatus(Localizer.Get("LogExported"), isError: false);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to export log", ex);
            SetStatus(Localizer.Format("LogExportError", ex.Message), isError: true);
        }
    }

}
