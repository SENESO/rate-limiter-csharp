using System;

namespace RateLimiter.Tests;

/// <summary>Deterministic clock: time only moves when tests advance it.</summary>
public sealed class ManualClock : IClock
{
    private readonly object _gate = new();
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow
    {
        get { lock (_gate) return _now; }
    }

    public void Advance(TimeSpan by)
    {
        lock (_gate) _now += by;
    }

    public void Rewind(TimeSpan by)
    {
        lock (_gate) _now -= by;
    }
}
