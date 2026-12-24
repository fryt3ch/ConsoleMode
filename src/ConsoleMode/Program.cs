using System;
using System.Threading;
using Avalonia;
using ConsoleMode.Hosting;

namespace ConsoleMode;

internal static class Program
{
    private static Mutex? _instanceMutex;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Any(argument =>
                string.Equals(argument, "--install", StringComparison.OrdinalIgnoreCase)))
        {
            return SetupService.Install();
        }

        if (args.Any(argument =>
                string.Equals(argument, "--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            return SetupService.Uninstall();
        }

        _instanceMutex = new Mutex(true, @"Local\ConsoleMode.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            var hidden = args.Any(argument =>
                string.Equals(argument, "--hidden", StringComparison.OrdinalIgnoreCase));

            if (!hidden)
            {
                _ = SingleInstanceActivation.TrySignal();
            }

            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
