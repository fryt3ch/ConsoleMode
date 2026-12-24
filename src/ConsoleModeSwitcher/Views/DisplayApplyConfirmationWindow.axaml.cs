using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ConsoleModeSwitcher.Localization;

namespace ConsoleModeSwitcher.Views;

public sealed partial class DisplayApplyConfirmationWindow : Window
{
    private readonly TimeSpan _duration;
    private readonly DateTime _deadline;
    private readonly DispatcherTimer _timer;
    private PixelSize _lastCenteredSize;
    private bool _completed;

    public DisplayApplyConfirmationWindow()
        : this(TimeSpan.FromSeconds(10))
    {
    }

    public DisplayApplyConfirmationWindow(TimeSpan duration)
    {
        InitializeComponent();

        _duration = duration;
        _deadline = DateTime.UtcNow + duration;
        CountdownProgress.Maximum = Math.Max(0.1, duration.TotalSeconds);

        TransparencyLevelHint = new[]
        {
            WindowTransparencyLevel.Mica,
            WindowTransparencyLevel.AcrylicBlur,
            WindowTransparencyLevel.Blur,
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += OnTimerTick;

        Opened += OnOpened;
        SizeChanged += (_, _) => CenterOnScreen();
        Closed += (_, _) => _timer.Stop();

        UpdateCountdown();
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        CenterOnScreen();
        Dispatcher.UIThread.Post(CenterOnScreen, DispatcherPriority.Loaded);
        _timer.Start();
        Activate();
        ConfirmButton.Focus();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_deadline <= DateTime.UtcNow)
        {
            Complete(false);
            return;
        }

        UpdateCountdown();
    }

    private void UpdateCountdown()
    {
        var remaining = _deadline - DateTime.UtcNow;
        var seconds = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds));
        CountdownText.Text = Localizer.Format("DisplayApplyCountdown", seconds);
        CountdownProgress.Value = Math.Clamp(
            remaining.TotalSeconds,
            0,
            Math.Max(0.1, _duration.TotalSeconds));
    }

    private void CenterOnScreen()
    {
        try
        {
            if (!IsVisible)
            {
                return;
            }

            var scaling = RenderScaling;
            var width = (int)Math.Round(Bounds.Width * scaling);
            var height = (int)Math.Round(Bounds.Height * scaling);
            if (width <= 0 || height <= 0)
            {
                return;
            }

            var size = new PixelSize(width, height);
            if (size == _lastCenteredSize)
            {
                return;
            }

            var reference = Owner as Window ?? this;
            var screen = Screens.ScreenFromWindow(reference) ??
                         Screens.ScreenFromWindow(this) ??
                         Screens.Primary;
            if (screen is null)
            {
                return;
            }

            var area = screen.WorkingArea;
            var x = Math.Clamp(
                area.X + (area.Width - width) / 2,
                area.X,
                area.X + Math.Max(0, area.Width - width));
            var y = Math.Clamp(
                area.Y + (area.Height - height) / 2,
                area.Y,
                area.Y + Math.Max(0, area.Height - height));

            Position = new PixelPoint(x, y);
            _lastCenteredSize = size;
        }
        catch
        {
            // Keep the current location.
        }
    }

    private void Complete(bool result)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _timer.Stop();
        Close(result);
    }

    private void ConfirmButton_Click(object? sender, RoutedEventArgs e) => Complete(true);

    private void CancelButton_Click(object? sender, RoutedEventArgs e) => Complete(false);

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Complete(false);
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        _completed = true;
        _timer.Stop();
    }
}
