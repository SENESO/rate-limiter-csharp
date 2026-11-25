using System;

namespace RateLimiter;

/// <summary>
/// Source of time for the limiters. Production code uses
/// <see cref="SystemClock.Instance"/>; tests inject a controllable clock so
/// refill and window expiry are deterministic.
/// </summary>
public interface IClock
{
    /// <summary>Current UTC time.</summary>
    DateTimeOffset UtcNow { get; }
}
