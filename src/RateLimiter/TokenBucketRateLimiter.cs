using System;
using System.Threading;

namespace RateLimiter;

/// <summary>
/// Constant-rate limiter with bounded bursts. The bucket holds up to
/// <c>capacity</c> tokens and refills at <c>refillPerSecond</c>; a request
/// consumes tokens or is rejected. Thread-safe; all state transitions happen
/// under a single lock.
/// </summary>
public sealed class TokenBucketRateLimiter
{
    private readonly IClock _clock;
    private readonly double _capacity;
    private readonly double _refillPerSecond;
    private readonly object _gate = new();
    private double _tokens;
    private DateTimeOffset _lastRefill;

    /// <summary>
    /// Creates a limiter whose bucket starts full.
    /// </summary>
    /// <param name="capacity">Maximum tokens the bucket can hold; also the maximum burst.</param>
    /// <param name="refillPerSecond">Tokens added per second.</param>
    /// <param name="clock">Time source; defaults to the system clock.</param>
    public TokenBucketRateLimiter(double capacity, double refillPerSecond, IClock? clock = null)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");
        if (refillPerSecond <= 0)
            throw new ArgumentOutOfRangeException(nameof(refillPerSecond), refillPerSecond, "Refill rate must be positive.");

        _capacity = capacity;
        _refillPerSecond = refillPerSecond;
        _clock = clock ?? SystemClock.Instance;
        _lastRefill = _clock.UtcNow;
        _tokens = capacity;
    }

    /// <summary>Maximum tokens the bucket can hold.</summary>
    public double Capacity => _capacity;

    /// <summary>Tokens added per second.</summary>
    public double RefillPerSecond => _refillPerSecond;

    /// <summary>Tokens available right now, after applying elapsed refill.</summary>
    public double AvailableTokens
    {
        get
        {
            lock (_gate)
            {
                Refill();
                return _tokens;
            }
        }
    }

    /// <summary>
    /// Consumes <paramref name="tokens"/> if enough are available.
    /// </summary>
    /// <returns><c>true</c> when the tokens were consumed; <c>false</c> when the caller should back off.</returns>
    public bool TryAcquire(int tokens = 1)
    {
        if (tokens <= 0)
            throw new ArgumentOutOfRangeException(nameof(tokens), tokens, "Token count must be positive.");
        if (tokens > _capacity)
            return false; // a request this large can never be served

        lock (_gate)
        {
            Refill();
            if (_tokens < tokens)
                return false;
            _tokens -= tokens;
            return true;
        }
    }

    /// <summary>
    /// Time until <paramref name="tokens"/> will be available. Zero when they
    /// already are; <see cref="Timeout.InfiniteTimeSpan"/> when the request is
    /// larger than the bucket can ever hold.
    /// </summary>
    public TimeSpan GetDelay(int tokens = 1)
    {
        if (tokens <= 0)
            throw new ArgumentOutOfRangeException(nameof(tokens), tokens, "Token count must be positive.");
        if (tokens > _capacity)
            return Timeout.InfiniteTimeSpan;

        lock (_gate)
        {
            Refill();
            if (_tokens >= tokens)
                return TimeSpan.Zero;
            var missing = tokens - _tokens;
            return TimeSpan.FromSeconds(missing / _refillPerSecond);
        }
    }

    private void Refill()
    {
        var now = _clock.UtcNow;
        var elapsed = (now - _lastRefill).TotalSeconds;
        if (elapsed <= 0)
            return; // a stalled or backwards clock adds nothing
        _tokens = Math.Min(_capacity, _tokens + elapsed * _refillPerSecond);
        _lastRefill = now;
    }
}
