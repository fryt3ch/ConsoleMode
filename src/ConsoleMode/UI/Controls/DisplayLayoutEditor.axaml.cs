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
    private readonly ObservableCollection<LayoutMonitorItem> _items = new();
    private readonly Dictionary<LayoutMonitorItem, Border> _borders = new();

    private List<MonitorOption> _connected = new();
    private LayoutMonitorItem? _selected;
    private bool _suppressItemEvents;
    private bool _suppressModeEvents;

    private double _scale = 1;
    private int _originX;
    private int _originY;
    private double _renderPad = 20;

    private bool _dragging;
    private LayoutMonitorItem? _dragItem;
    private Border? _dragBorder;
    private Point _dragStart;
    private int _dragStartX;
    private int _dragStartY;
    private double _dragScale = 1;
    private int _dragOriginX;
    private int _dragOriginY;
    private double _dragPad = 20;

    public DisplayLayoutEditor()
    {
        InitializeComponent();
        MonitorChips.ItemsSource = _items;
    }

    public event EventHandler? Changed;

    public void SetMonitors(IReadOnlyList<MonitorOption> monitors)
    {
        _connected = monitors.ToList();

        foreach (var item in _items)
        {
            var match = _connected.FirstOrDefault(monitor =>
                MonitorMatcher.IsSameMonitor(item.Monitor, monitor));

            if (match is null)
            {
                continue;
            }

            item.Device = match;
            item.IsConnected = true;
            item.DisplayName = match.DisplayName;
        }

        foreach (var monitor in _connected)
        {
            if (_items.Any(item => MonitorMatcher.IsSameMonitor(item.Monitor, monitor)))
            {
                continue;
            }

            var item = CreateItemFromMonitor(monitor);
            AttachItem(item);
            _items.Add(item);
        }

        if (_selected is null || !_items.Contains(_selected))
        {
            _selected = _items.FirstOrDefault(item => item.Enabled) ?? _items.FirstOrDefault();
        }

        RebuildCanvas();
        UpdateSelectionPanel();
    }

    public void LoadProfile(MonitorProfileFile profile)
    {
        _suppressItemEvents = true;

        try
        {
            _items.Clear();
            _borders.Clear();

            var used = new HashSet<MonitorOption>();
            foreach (var config in profile.Monitors ?? new List<MonitorConfigFile>())
            {
                var match = _connected.FirstOrDefault(monitor =>
                    MonitorMatcher.IsSameMonitor(config.Monitor, monitor));

                if (match is not null)
                {
                    used.Add(match);
                }

                var item = new LayoutMonitorItem
                {
                    Monitor = config.Monitor,
                    DisplayName = match?.DisplayName ?? BuildDisplayName(config.Monitor),
                    IsConnected = match is not null,
                    Device = match,
                    Width = config.Width,
                    Height = config.Height,
                    RefreshHz = config.RefreshHz,
                    X = config.X,
                    Y = config.Y,
                    Primary = config.Primary,
                    Enabled = config.Enabled,
                    HdrEnabled = config.HdrEnabled ?? (match?.Identity.HdrEnabled ?? false),
                };

                AttachItem(item);
                _items.Add(item);
            }

            foreach (var monitor in _connected.Where(monitor => !used.Contains(monitor)))
            {
                var item = CreateItemFromMonitor(monitor);
                AttachItem(item);
                _items.Add(item);
            }
        }
        finally
        {
            _suppressItemEvents = false;
        }

        NormalizeAroundPrimary();
        _selected = _items.FirstOrDefault(item => item.Primary && item.Enabled) ??
                    _items.FirstOrDefault(item => item.Enabled) ??
                    _items.FirstOrDefault();

        RebuildCanvas();
        UpdateSelectionPanel();
    }

    public void LoadCurrent()
    {
        if (MonitorLayoutCapture.TryCaptureCurrent(out var draft) && draft is not null)
        {
            LoadProfile(draft);
            return;
        }

        Clear();
    }

    public void Clear()
    {
        _suppressItemEvents = true;

        try
        {
            _items.Clear();
            _borders.Clear();

            foreach (var monitor in _connected)
            {
                var item = CreateItemFromMonitor(monitor);
                AttachItem(item);
                _items.Add(item);
            }
        }
        finally
        {
            _suppressItemEvents = false;
        }

        var primary = _items.FirstOrDefault(item => item.Device?.IsActive == true) ?? _items.FirstOrDefault();

        if (primary is not null)
        {
            primary.Enabled = true;
            MakePrimaryInternal(primary);
        }

        _selected = primary;
        RebuildCanvas();
        UpdateSelectionPanel();
    }

    public bool TryBuild(out List<MonitorConfigFile> monitors, out string error)
    {
        monitors = new List<MonitorConfigFile>();
        error = string.Empty;

        var enabled = _items.Where(item => item.Enabled).ToList();

        if (enabled.Count == 0)
        {
            error = Localizer.Get("NoEnabledDisplays");
            return false;
        }

        var primary = enabled.FirstOrDefault(item => item.Primary);

        if (primary is null)
        {
            error = Localizer.Get("PrimaryRequired");
            return false;
        }

        if (enabled.Count(item => item.Primary) > 1)
        {
            error = Localizer.Get("PrimaryRequired");
            return false;
        }

        if (LayoutGeometry.HasOverlap(enabled))
        {
            error = Localizer.Get("LayoutOverlap");
            return false;
        }

        if (!LayoutGeometry.IsLayoutConnected(enabled))
        {
            error = Localizer.Get("LayoutDisconnected");
            return false;
        }

        var offsetX = primary.X;
        var offsetY = primary.Y;

        foreach (var item in _items)
        {
            monitors.Add(new MonitorConfigFile
            {
                Monitor = item.Monitor,
                Width = item.Width,
                Height = item.Height,
                RefreshHz = item.RefreshHz,
                X = item.X - offsetX,
                Y = item.Y - offsetY,
                Primary = item.Enabled && ReferenceEquals(item, primary),
                Enabled = item.Enabled,
                HdrEnabled = item.HdrSupported ? item.HdrEnabled : null,
            });
        }

        return true;
    }

    private LayoutMonitorItem CreateItemFromMonitor(MonitorOption monitor)
    {
        var mode = ResolveInitialMode(
            monitor,
            monitor.CurrentWidth,
            monitor.CurrentHeight,
            monitor.CurrentRefreshHz);

        return new LayoutMonitorItem
        {
            Monitor = monitor.Identity,
            DisplayName = monitor.DisplayName,
            IsConnected = true,
            Device = monitor,
            Width = mode.Width,
            Height = mode.Height,
            RefreshHz = mode.RefreshHz,
            Enabled = false,
            X = 0,
            Y = 0,
            HdrEnabled = monitor.Identity.HdrEnabled == true,
        };
    }

    private static DisplayModeOption ResolveInitialMode(
        MonitorOption monitor,
        uint width,
        uint height,
        uint refresh)
    {
        if (width >= 640 && height >= 480)
        {
            var exact = monitor.Modes.FirstOrDefault(mode =>
                mode.Width == width && mode.Height == height && mode.RefreshHz == refresh);

            if (exact is not null)
            {
                return exact;
            }

            var sameResolution = monitor.Modes.FirstOrDefault(mode =>
                mode.Width == width && mode.Height == height);

            if (sameResolution is not null)
            {
                return sameResolution;
            }
        }

        return monitor.Modes.FirstOrDefault() ?? new DisplayModeOption
        {
            Width = 1920,
            Height = 1080,
            RefreshHz = 60,
        };
    }

    private void AttachItem(LayoutMonitorItem item) =>
        item.PropertyChanged += Item_PropertyChanged;
    private static string BuildDisplayName(DisplayMonitorModel monitor)
    {
        if (!string.IsNullOrWhiteSpace(monitor.FriendlyName))
        {
            return monitor.FriendlyName;
        }

        return !string.IsNullOrWhiteSpace(monitor.DevicePath)
            ? monitor.DevicePath
            : Localizer.Get("MonitorLabel");
    }
}
