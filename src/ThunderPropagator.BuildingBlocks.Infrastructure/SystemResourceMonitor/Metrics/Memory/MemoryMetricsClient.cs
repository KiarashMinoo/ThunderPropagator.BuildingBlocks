using System.Runtime.InteropServices;

namespace ThunderPropagator.BuildingBlocks.Infrastructure.SystemResourceMonitor.Metrics.Memory;

internal interface IMemoryMetricsClient : IMetricsClient<MemoryMetrics>;

internal sealed class MemoryMetricsClient : IMemoryMetricsClient
{
    public async Task<MemoryMetrics> GetMetricsAsync(CancellationToken cancellationToken = default)
    {
        return IsUnix()
            ? await GetUnixMetricsAsync(cancellationToken).ConfigureAwait(false)
            : await GetWindowsMetricsAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool IsUnix() => RuntimeInformation.IsOSPlatform(OSPlatform.OSX) || RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

    private static Task<MemoryMetrics> GetWindowsMetricsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // GlobalMemoryStatusEx reads the same counters WMI exposed, without spawning
        // an external process (wmic is removed from current Windows 11 builds).
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
            return Task.FromResult(new MemoryMetrics(0, 0));

        const double bytesPerMb = 1024.0 * 1024.0;
        return Task.FromResult(new MemoryMetrics(
            Math.Round(status.TotalPhys / bytesPerMb, 0),
            Math.Round(status.AvailPhys / bytesPerMb, 0)
        ));
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    private static async Task<MemoryMetrics> GetUnixMetricsAsync(CancellationToken cancellationToken)
    {
        // /proc/meminfo is the kernel memory interface — named fields are stable
        // across all Linux distros and procps versions, no column layout assumptions needed.
        const string procMeminfo = "/proc/meminfo";
        if (!File.Exists(procMeminfo))
            return new MemoryMetrics(0, 0);

        var content = await File.ReadAllTextAsync(procMeminfo, cancellationToken).ConfigureAwait(false);
        long totalKb = 0, availableKb = 0, freeKb = 0;

        foreach (var line in content.Split('\n'))
        {
            var sep = line.IndexOf(':');
            if (sep < 0) continue;

            var key = line[..sep].Trim();
            var valueStr = line[(sep + 1)..].Trim();
            // Each value is "<number> kB"; strip the unit before parsing.
            var spaceIdx = valueStr.IndexOf(' ');
            var numStr = spaceIdx > 0 ? valueStr[..spaceIdx] : valueStr;

            if (key == "MemTotal" && long.TryParse(numStr, out var total)) totalKb = total;
            else if (key == "MemAvailable" && long.TryParse(numStr, out var avail)) availableKb = avail;
            else if (key == "MemFree" && long.TryParse(numStr, out var free)) freeKb = free;
        }

        // MemAvailable accounts for reclaimable buffers/cache; fall back to MemFree on older kernels.
        var effectiveFreeKb = availableKb > 0 ? availableKb : freeKb;
        return new MemoryMetrics(
            Math.Round(totalKb / 1024.0, 0),
            Math.Round(effectiveFreeKb / 1024.0, 0)
        );
    }
}