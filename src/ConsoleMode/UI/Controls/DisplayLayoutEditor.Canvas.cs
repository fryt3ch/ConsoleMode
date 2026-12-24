using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ConsoleMode.Features.Display.Layout;
using ConsoleMode.Features.Display.Monitors;
using ConsoleMode.Localization;

namespace ConsoleMode.UI.Controls;

public sealed partial class DisplayLayoutEditor : UserControl
{
    private void NormalizeAroundPrimary()
    {
        var primary = _items.FirstOrDefault(item => item.Primary && item.Enabled) ??
                      _items.FirstOrDefault(item => item.Enabled);

        if (primary is null)
        {
            _suppressItemEvents = true;
            try
            {
                foreach (var item in _items)
                {
                    item.Primary = false;
                }
            }
            finally
            {
                _suppressItemEvents = false;
            }

            return;
        }

        MakePrimaryInternal(primary);
    }

    private void MakePrimary(LayoutMonitorItem item)
    {
        if (!item.Enabled)
        {
            item.Enabled = true;
        }

        MakePrimaryInternal(item);
        _selected = item;
        RaiseChanged();
        RebuildCanvas();
        UpdateSelectionPanel();
    }

    private void MakePrimaryInternal(LayoutMonitorItem primary)
    {
        _suppressItemEvents = true;

        try
        {
            var offsetX = primary.X;
            var offsetY = primary.Y;

            foreach (var item in _items)
            {
                item.Primary = ReferenceEquals(item, primary);
                item.X -= offsetX;
                item.Y -= offsetY;
            }
        }
        finally
        {
            _suppressItemEvents = false;
        }
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private void LayoutCanvas_SizeChanged(object? sender, SizeChangedEventArgs e) => RebuildCanvas();

    private void RebuildCanvas()
    {
        LayoutCanvas.Children.Clear();
        _borders.Clear();

        var enabled = _items.Where(item => item.Enabled).ToList();
        if (enabled.Count == 0)
        {
            return;
        }

        var minX = enabled.Min(item => item.X);
        var minY = enabled.Min(item => item.Y);
        var maxX = enabled.Max(item => (long)item.X + Math.Max(1, item.Width));
        var maxY = enabled.Max(item => (long)item.Y + Math.Max(1, item.Height));

        var canvasWidth = LayoutCanvas.Bounds.Width;
        var canvasHeight = LayoutCanvas.Bounds.Height;

        if (canvasWidth < 40)
        {
            canvasWidth = 520;
        }

        if (canvasHeight < 40)
        {
            canvasHeight = 200;
        }

        const double padding = 18;
        var contentWidth = Math.Max(1, maxX - minX);
        var contentHeight = Math.Max(1, maxY - minY);
        var scale = Math.Min(
            (canvasWidth - padding * 2) / contentWidth,
            (canvasHeight - padding * 2) / contentHeight);
        scale = Math.Clamp(scale, 0.01, 1.0);

        _scale = scale;
        _originX = minX;
        _originY = minY;
        _renderPad = padding;

        foreach (var item in enabled)
        {
            var border = CreateMonitorVisual(item, scale);
            var left = padding + (item.X - minX) * scale;
            var top = padding + (item.Y - minY) * scale;
            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            LayoutCanvas.Children.Add(border);
            _borders[item] = border;
        }
    }

    private Border CreateMonitorVisual(LayoutMonitorItem item, double scale)
    {
        var width = Math.Max(40, item.Width * scale);
        var height = Math.Max(30, item.Height * scale);

        var border = new Border
        {
            Width = width,
            Height = height,
            Padding = new Thickness(6),
            ClipToBounds = true,
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Tag = item,
        };

        border.Classes.Add("layoutMonitor");

        if (item.Primary)
        {
            border.Classes.Add("primary");
        }

        if (ReferenceEquals(item, _selected))
        {
            border.Classes.Add("selected");
        }

        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(new TextBlock
        {
            Text = item.DisplayName,
            FontWeight = FontWeight.SemiBold,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        stack.Children.Add(new TextBlock
        {
            Text = $"{item.Width} × {item.Height} @ {item.RefreshHz} Hz",
            FontSize = 10,
            Opacity = 0.8,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        if (item.Primary)
        {
            stack.Children.Add(new TextBlock
            {
                Text = Localizer.Get("ProfileTooltipPrimary"),
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                Foreground = this.FindResource("SystemControlForegroundAccentBrush") as IBrush,
            });
        }

        border.Child = stack;
        border.PointerPressed += MonitorBorder_PointerPressed;
        border.PointerMoved += MonitorBorder_PointerMoved;
        border.PointerReleased += MonitorBorder_PointerReleased;
        border.PointerCaptureLost += MonitorBorder_PointerCaptureLost;

        return border;
    }

    private void SelectItem(LayoutMonitorItem item, bool rebuild)
    {
        _selected = item;

        if (rebuild)
        {
            RebuildCanvas();
        }
        else
        {
            ApplySelectionClasses();
        }

        UpdateSelectionPanel();
    }

    private void ApplySelectionClasses()
    {
        foreach (var child in LayoutCanvas.Children)
        {
            if (child is not Border border || border.Tag is not LayoutMonitorItem item)
            {
                continue;
            }

            border.Classes.Set("selected", ReferenceEquals(item, _selected));
        }
    }

    private void UpdateSelectionPanel()
    {
        SelectionPanel.IsVisible = true;
        var item = _selected;

        _suppressModeEvents = true;

        try
        {
            if (item is null)
            {
                SelectedName.Text = Localizer.Get("SelectMonitor");
                ResolutionCombo.ItemsSource = null;
                RefreshCombo.ItemsSource = null;
                ResolutionCombo.IsEnabled = false;
                RefreshCombo.IsEnabled = false;
                HdrCheck.IsChecked = false;
                HdrCheck.IsEnabled = false;
                PrimaryCheck.IsChecked = false;
                PrimaryCheck.IsEnabled = false;
                SelectionHint.Text = string.Empty;
                return;
            }

            var suffix = item.Primary ? $" — {Localizer.Get("ProfileTooltipPrimary")}" : string.Empty;
            var disconnected = item.IsConnected ? string.Empty : $" — {Localizer.Get("DisplayNotConnected")}";
            SelectedName.Text = item.DisplayName + suffix + disconnected;

            var modes = GetModeOptions(item);
            var resolutions = modes
                .GroupBy(mode => (mode.Width, mode.Height))
                .Select(group => group.First())
                .OrderByDescending(mode => mode.Width)
                .ThenByDescending(mode => mode.Height)
                .ToList();

            ResolutionCombo.ItemsSource = resolutions;
            ResolutionCombo.SelectedItem = resolutions.FirstOrDefault(mode =>
                mode.Width == item.Width && mode.Height == item.Height) ?? resolutions.FirstOrDefault();

            var refreshes = modes
                .Where(mode => mode.Width == item.Width && mode.Height == item.Height)
                .OrderByDescending(mode => mode.RefreshHz)
                .ToList();

            RefreshCombo.ItemsSource = refreshes;
            RefreshCombo.SelectedItem = refreshes.FirstOrDefault(mode =>
                mode.RefreshHz == item.RefreshHz) ?? refreshes.FirstOrDefault();

            HdrCheck.IsChecked = item.HdrEnabled;
            HdrCheck.IsEnabled = item.HdrSupported;
            PrimaryCheck.IsChecked = item.Primary;
            PrimaryCheck.IsEnabled = item.Enabled && !item.Primary;
            ResolutionCombo.IsEnabled = item.IsConnected && resolutions.Count > 0;
            RefreshCombo.IsEnabled = item.IsConnected && refreshes.Count > 0;
            SelectionHint.Text = item.IsConnected ? string.Empty : Localizer.Get("DisplayNotConnected");
        }
        finally
        {
            _suppressModeEvents = false;
        }
    }

    private static IReadOnlyList<DisplayModeOption> GetModeOptions(LayoutMonitorItem item)
    {
        if (item.Modes.Count > 0)
        {
            return item.Modes;
        }

        return new[]
        {
            new DisplayModeOption
            {
                Width = item.Width,
                Height = item.Height,
                RefreshHz = item.RefreshHz,
            },
        };
    }

    private void ResolutionCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressModeEvents || _selected is null ||
            ResolutionCombo.SelectedItem is not DisplayModeOption resolution)
        {
            return;
        }

        var item = _selected;
        _suppressModeEvents = true;

        try
        {
            item.Width = resolution.Width;
            item.Height = resolution.Height;

            var refreshes = GetModeOptions(item)
                .Where(mode => mode.Width == resolution.Width && mode.Height == resolution.Height)
                .OrderByDescending(mode => mode.RefreshHz)
                .ToList();

            RefreshCombo.ItemsSource = refreshes;
            var current = refreshes.FirstOrDefault(mode => mode.RefreshHz == item.RefreshHz) ??
                          refreshes.FirstOrDefault();
            RefreshCombo.SelectedItem = current;

            if (current is not null)
            {
                item.RefreshHz = current.RefreshHz;
            }
        }
        finally
        {
            _suppressModeEvents = false;
        }

        LayoutGeometry.EnsureNoOverlap(item, _items);
        RaiseChanged();
        RebuildCanvas();
        UpdateSelectionPanel();
    }

    private void RefreshCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressModeEvents || _selected is null ||
            RefreshCombo.SelectedItem is not DisplayModeOption refresh)
        {
            return;
        }

        _selected.RefreshHz = refresh.RefreshHz;
        RaiseChanged();
        UpdateSelectionPanel();
    }

    private void HdrCheck_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            return;
        }

        _selected.HdrEnabled = HdrCheck.IsChecked == true;
        RaiseChanged();
    }

    private void PrimaryCheck_Click(object? sender, RoutedEventArgs e)
    {
        if (_selected is null || _selected.Primary)
        {
            PrimaryCheck.IsChecked = true;
            return;
        }

        if (PrimaryCheck.IsChecked == true)
        {
            MakePrimary(_selected);
        }
        else
        {
            PrimaryCheck.IsChecked = true;
        }
    }

}
