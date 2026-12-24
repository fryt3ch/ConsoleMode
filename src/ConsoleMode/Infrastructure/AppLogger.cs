using System.Collections.Concurrent;
using System.Text;

namespace ConsoleMode.Infrastructure;

public static class AppLogger
{
    private const long MaxLogBytes = 2 * 1024 * 1024;
    private const int MaxRecentLines = 2000;
    private const int MaxQueuedLines = 10000;
    private const int WriterBatchSize = 512;

    private static readonly UTF8Encoding LogEncoding = new(false);
    private static readonly object BufferGate = new();
    private static readonly Queue<string> RecentLines = new();
    private static readonly ConcurrentQueue<string> PendingLines = new();
    private static readonly SemaphoreSlim QueueSignal = new(0);

    private static int _pendingCount;

    static AppLogger()
    {
        try
        {
            _ = Task.Run(WriterLoop);
        }
        catch
        {
            // Logging must never crash the application.
        }
    }

    public static event Action<string>? LineWritten;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? exception = null)
    {
        if (exception is null)
        {
            Write("ERROR", message);
            return;
        }

        Write("ERROR", $"{message}: {exception.GetType().Name}: {exception.Message}{Environment.NewLine}{exception}");
    }

    public static void Error(Exception exception, string? message = null) =>
        Error(message ?? "Unhandled error", exception);

    public static IReadOnlyList<string> GetRecentLines(int maxLines = 500)
    {
        lock (BufferGate)
        {
            return RecentLines.TakeLast(Math.Max(0, maxLines)).ToArray();
        }
    }

    public static void Flush(TimeSpan timeout)
    {
        try
        {
            var deadline = Environment.TickCount64 + (long)Math.Max(0, timeout.TotalMilliseconds);

            while (Volatile.Read(ref _pendingCount) > 0 && Environment.TickCount64 < deadline)
            {
                Thread.Sleep(5);
            }
        }
        catch
        {
            // Logging must never crash the application.
        }
    }

    private static void SeedFromFile()
    {
        if (!File.Exists(AppPaths.LogPath))
        {
            return;
        }

        var lines = File.ReadLines(AppPaths.LogPath)
            .TakeLast(MaxRecentLines)
            .ToArray();

        lock (BufferGate)
        {
            var combined = lines.Concat(RecentLines).TakeLast(MaxRecentLines).ToArray();
            RecentLines.Clear();
            foreach (var line in combined)
            {
                RecentLines.Enqueue(line);
            }
        }
    }

    private static void Write(string level, string message)
    {
        try
        {
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
            Remember(line);
            EnqueueForFile(line);
            Notify(line);
        }
        catch
        {
            // Logging must never crash the application.
        }
    }

    private static void EnqueueForFile(string line)
    {
        if (Interlocked.Increment(ref _pendingCount) > MaxQueuedLines)
        {
            Interlocked.Decrement(ref _pendingCount);
            return;
        }

        PendingLines.Enqueue(line);
        QueueSignal.Release();
    }

    private static void Remember(string line)
    {
        lock (BufferGate)
        {
            RecentLines.Enqueue(line);
            while (RecentLines.Count > MaxRecentLines)
            {
                RecentLines.Dequeue();
            }
        }
    }

    private static void Notify(string line)
    {
        try
        {
            LineWritten?.Invoke(line);
        }
        catch
        {
            // A log viewer must never break logging.
        }
    }

    private static async Task WriterLoop()
    {
        try
        {
            SeedFromFile();
        }
        catch
        {
            // Logging must never crash the application.
        }

        var buffer = new StringBuilder();

        while (true)
        {
            try
            {
                await QueueSignal.WaitAsync().ConfigureAwait(false);
            }
            catch
            {
                return;
            }

            buffer.Clear();
            var count = 0;

            while (count < WriterBatchSize && PendingLines.TryDequeue(out var line))
            {
                buffer.Append(line).Append(Environment.NewLine);
                count++;
            }

            if (count == 0)
            {
                continue;
            }

            try
            {
                Directory.CreateDirectory(AppPaths.LogDirectory);
                RotateIfNeeded();
                File.AppendAllText(AppPaths.LogPath, buffer.ToString(), LogEncoding);
            }
            catch
            {
                // Logging must never crash the application.
            }
            finally
            {
                Interlocked.Add(ref _pendingCount, -count);
            }
        }
    }

    private static void RotateIfNeeded()
    {
        var file = new FileInfo(AppPaths.LogPath);
        if (!file.Exists || file.Length < MaxLogBytes)
        {
            return;
        }

        var backup = Path.Combine(AppPaths.LogDirectory, "app.old.log");
        File.Move(AppPaths.LogPath, backup, overwrite: true);
    }
}
