using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace RateLimiter;

/// <summary>
/// Exact per-window limiter. Permits are recorded in small time buckets; a
/// bucket stops counting once it falls outside the window. Thread-safe; all
/// state transitions happen under a single lock.
/// </summary>
public sealed class SlidingWindowRateLimiter
{
    private readonly IClock _clock;
    private readonly int _limit;
    private readonly TimeSpan _window;
    private readonly long _bucketSizeTicks;
    private readonly Dictionary<long, int> _buckets = new();
    private readonly object _gate = new();
    private int _count;

    /// <summary>
    /// Creates a limiter allowing <paramref name="limit"/> permits per
    /// <paramref name="window"/>.
    /// </summary>
    /// <param name="limit">Maximum permits inside any sliding window.</param>
    /// <param name="window">Length of the sliding window.</param>
    /// <param name="bucketCount">
    /// Number of buckets the window is split into. More buckets means finer
    /// expiry granularity and more memory; 60 is a good default.
    /// </param>
    /// <param name="clock">Time source; defaults to the system clock.</param>
    public SlidingWindowRateLimiter(int limit, TimeSpan window, int bucketCount = 60, IClock? clock = null)
    {
        if (limit <= 0)
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be positive.");
        if (window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(window), window, "Window must be positive.");
        if (bucketCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(bucketCount), bucketCount, "Bucket count must be positive.");

        _limit = limit;
        _window = window;
        _bucketSizeTicks = Math.Max(1, window.Ticks / bucketCount);
        _clock = clock ?? SystemClock.Instance;
    }

    /// <summary>Maximum permits inside any sliding window.</summary>
    public int Limit => _limit;

    /// <summary>Length of the sliding window.</summary>
    public TimeSpan Window => _window;

    /// <summary>Permits still available inside the current window.</summary>
    public int Remaining
    {
        get
        {
            lock (_gate)
            {
                Prune(_clock.UtcNow);
                return _limit - _count;
            }
        }
    }

    /// <summary>
    /// Consumes <paramref name="permits"/> if the window still has room.
    /// </summary>
    /// <returns><c>true</c> when the permits were consumed; <c>false</c> when the caller should back off.</returns>
    public bool TryAcquire(int permits = 1)
    {
        if (permits <= 0)
            throw new ArgumentOutOfRangeException(nameof(permits), permits, "Permit count must be positive.");
        if (permits > _limit)
            return false; // a request this large can never be served

        lock (_gate)
        {
            var now = _clock.UtcNow;
            Prune(now);
            if (_count + permits > _limit)
                return false;
            var index = BucketIndex(now);
            _buckets[index] = _buckets.TryGetValue(index, out var existing) ? existing + permits : permits;
            _count += permits;
            return true;
        }
    }

    /// <summary>
    /// Time until at least one permit frees up. Zero when the window is not
    /// full; <see cref="Timeout.InfiniteTimeSpan"/> when the request can never
    /// be served.
    /// </summary>
    public TimeSpan GetRetryAfter(int permits = 1)
    {
        if (permits <= 0)
            throw new ArgumentOutOfRangeException(nameof(permits), permits, "Permit count must be positive.");
        if (permits > _limit)
            return Timeout.InfiniteTimeSpan;

        lock (_gate)
        {
            var now = _clock.UtcNow;
            Prune(now);
            if (_count + permits <= _limit)
                return TimeSpan.Zero;
            var oldest = _buckets.Where(kv => kv.Value > 0).Min(kv => kv.Key);
            var freesAtTicks = oldest * _bucketSizeTicks + _window.Ticks;
            var remaining = freesAtTicks - now.UtcTicks;
            return remaining <= 0 ? TimeSpan.Zero : new TimeSpan(remaining);
        }
    }

    private long BucketIndex(DateTimeOffset time) => time.UtcTicks / _bucketSizeTicks;

    private void Prune(DateTimeOffset now)
    {
        var cutoff = now.UtcTicks - _window.Ticks;
        var stale = new List<long>();
        foreach (var (index, count) in _buckets)
        {
            if (index * _bucketSizeTicks + _bucketSizeTicks <= cutoff)
            {
                stale.Add(index);
                _count -= count;
            }
        }
        foreach (var index in stale)
            _buckets.Remove(index);
    }
}
