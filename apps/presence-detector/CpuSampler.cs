namespace FluxerPresenceDetector;

/// <summary>
/// Tracks per process CPU time between two ticks so that "is this app actually doing
/// something" can be answered. A running game keeps burning CPU, an idle editor does not.
///
/// The CPU time comes straight from GetProcessTimes, because Process.TotalProcessorTime in
/// .NET keeps returning the value that was cached when the process object was created.
/// </summary>
internal sealed class CpuSampler
{
    private readonly Dictionary<int, (long CpuMs, long TimestampMs)> _previous = new();
    private readonly Dictionary<int, double> _percent = new();
    private readonly Dictionary<int, double> _ema = new();
    private readonly Dictionary<int, (long AbsoluteMs, long WallMs, long DeltaMs)> _delta = new();

    public void Sample(IEnumerable<Native.ProcessInfo> processes)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var alive = new HashSet<int>();

        foreach (var process in processes)
        {
            var pid = (int)process.Id;
            alive.Add(pid);

            if (_previous.TryGetValue(pid, out var previous))
            {
                var wall = now - previous.TimestampMs;
                var used = process.CpuMs - previous.CpuMs;
                var instant = wall > 0 ? Math.Max(0, used * 100.0 / wall) : 0;

                // Smooth the value so a single idle sample does not drop a running game.
                var smoothed = _ema.TryGetValue(pid, out var previousEma)
                    ? (previousEma * 0.6) + (instant * 0.4)
                    : instant;

                _ema[pid] = smoothed;
                _percent[pid] = smoothed;
                _delta[pid] = (process.CpuMs, wall, used);
            }
            else
            {
                _percent[pid] = 0;
                _ema[pid] = 0;
                _delta[pid] = (process.CpuMs, 0, 0);
            }

            _previous[pid] = (process.CpuMs, now);
        }

        foreach (var key in _previous.Keys.Where(p => !alive.Contains(p)).ToList())
        {
            _previous.Remove(key);
            _percent.Remove(key);
            _ema.Remove(key);
            _delta.Remove(key);
        }
    }

    public double PercentOf(int pid) => _percent.TryGetValue(pid, out var value) ? value : 0;

    /// <summary>Raw sample details, used by the diagnostic dump.</summary>
    public (long CpuMs, long WallMs, long DeltaMs) DetailOf(int pid)
    {
        if (!_delta.TryGetValue(pid, out var delta))
            return (0, 0, 0);

        return (delta.AbsoluteMs, delta.WallMs, delta.DeltaMs);
    }
}
