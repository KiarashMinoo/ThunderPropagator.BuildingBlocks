using System.Diagnostics;

namespace ThunderPropagator.UnitTests.SystemResourceMonitor.Integration.LoadGenerators;

/// <summary>
/// Generates CPU load for testing CPU metrics.
/// </summary>
public sealed class CpuLoadGenerator : IDisposable
{
    private CancellationTokenSource? _cts;
    private readonly List<Task> _tasks = new();
    private volatile bool _isRunning;

    /// <summary>
    /// Starts generating CPU load with specified parameters.
    /// </summary>
    /// <param name="threadCount">Number of threads to spawn (default: number of processors)</param>
    /// <param name="targetUtilizationPercent">Target CPU utilization percent (0-100, default: 80)</param>
    public void Start(int? threadCount = null, int targetUtilizationPercent = 80)
    {
        if (_isRunning)
            throw new InvalidOperationException("Load generator is already running");

        _cts = new CancellationTokenSource();
        _isRunning = true;

        var threads = threadCount ?? Environment.ProcessorCount;
        var busyMsPerInterval = CalculateBusyMilliseconds(targetUtilizationPercent);

        for (var i = 0; i < threads; i++)
        {
            var task = Task.Factory.StartNew(
                () => GenerateLoad(busyMsPerInterval, _cts.Token),
                _cts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
            
            _tasks.Add(task);
        }
    }

    /// <summary>
    /// Stops the CPU load generation and waits for all threads to complete.
    /// </summary>
    public async Task StopAsync(TimeSpan? timeout = null)
    {
        if (!_isRunning || _cts == null)
            return;

        _isRunning = false;
        _cts.Cancel();

        var timeoutTs = timeout ?? TimeSpan.FromSeconds(5);
        await Task.WhenAny(
            Task.WhenAll(_tasks),
            Task.Delay(timeoutTs));

        _tasks.Clear();
    }

    private const int IntervalMs = 100;

    private static void GenerateLoad(int busyMsPerInterval, CancellationToken cancellationToken)
    {
        var sw = new Stopwatch();

        while (!cancellationToken.IsCancellationRequested)
        {
            sw.Restart();

            // Busy-spin for the target fraction of the interval. Timing the spin (instead of
            // running a fixed iteration count) keeps the duty cycle independent of CPU speed.
            var dummy = 0.0;
            var i = 0;
            while (sw.ElapsedMilliseconds < busyMsPerInterval && !cancellationToken.IsCancellationRequested)
            {
                dummy += Math.Sqrt(i++);
            }

            // Prevent optimization
            if (dummy < 0)
                Console.WriteLine(dummy);

            // Sleep for the rest of the interval to hold the desired utilization
            var sleepTime = IntervalMs - sw.ElapsedMilliseconds;
            if (sleepTime > 0)
            {
                Thread.Sleep((int)sleepTime);
            }
        }
    }

    private static int CalculateBusyMilliseconds(int targetPercent)
    {
        return IntervalMs * Math.Clamp(targetPercent, 0, 100) / 100;
    }

    public void Dispose()
    {
        StopAsync().GetAwaiter().GetResult();
        _cts?.Dispose();
    }
}

