namespace ConsoleMode.UI.Tray;

internal readonly record struct Win32TrayMenuEntry(
    string Text,
    int CommandId,
    bool IsChecked = false,
    bool IsSeparator = false,
    bool IsEnabled = true);
