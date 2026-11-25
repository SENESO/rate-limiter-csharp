using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace RateLimiter.Tests;

public class TokenBucketRateLimiterTests
{
    [Fact]
    public void Bucket_starts_full()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 1, clock: new ManualClock());

        Assert.True(limiter.TryAcquire(5));
        Assert.False(limiter.TryAcquire());
    }

    [Fact]
    public void Denies_when_empty()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 2, refillPerSecond: 1, clock: new ManualClock());

        Assert.True(limiter.TryAcquire());
        Assert.True(limiter.TryAcquire());
        Assert.False(limiter.TryAcquire());
    }

    [Fact]
    public void Refills_over_time()
    {
        var clock = new ManualClock();
        var limiter = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 2, clock: clock);
        limiter.TryAcquire(5);

        clock.Advance(TimeSpan.FromSeconds(1.5));

        Assert.True(limiter.TryAcquire(3)); // 1.5s * 2/s = 3 tokens
        Assert.False(limiter.TryAcquire());
    }

    [Fact]
    public void Refill_is_capped_at_capacity()
    {
        var clock = new ManualClock();
        var limiter = new TokenBucketRateLimiter(capacity: 3, refillPerSecond: 10, clock: clock);
        limiter.TryAcquire(3);

        clock.Advance(TimeSpan.FromMinutes(10));

        Assert.True(limiter.TryAcquire(3));
        Assert.False(limiter.TryAcquire());
    }

    [Fact]
    public void Request_larger_than_capacity_is_never_served()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 100, clock: new ManualClock());

        Assert.False(limiter.TryAcquire(6));
    }

    [Fact]
    public void Backwards_clock_adds_no_tokens()
    {
        var clock = new ManualClock();
        var limiter = new TokenBucketRateLimiter(capacity: 2, refillPerSecond: 100, clock: clock);
        limiter.TryAcquire(2);

        clock.Rewind(TimeSpan.FromMinutes(5));

        Assert.False(limiter.TryAcquire());
    }

    [Fact]
    public void GetDelay_is_zero_when_tokens_are_available()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 1, clock: new ManualClock());

        Assert.Equal(TimeSpan.Zero, limiter.GetDelay(5));
    }

    [Fact]
    public void GetDelay_matches_refill_rate()
    {
        var clock = new ManualClock();
        var limiter = new TokenBucketRateLimiter(capacity: 4, refillPerSecond: 2, clock: clock);
        limiter.TryAcquire(4);

        Assert.Equal(TimeSpan.FromSeconds(1.5), limiter.GetDelay(3));
    }

    [Fact]
    public void GetDelay_is_infinite_for_requests_larger_than_capacity()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 1, clock: new ManualClock());

        Assert.Equal(Timeout.InfiniteTimeSpan, limiter.GetDelay(6));
    }

    [Fact]
    public void Survives_concurrent_hammering_without_overspending()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 1_000, refillPerSecond: 1);
        var allowed = 0;

        Parallel.For(0, 20, _ =>
        {
            for (var i = 0; i < 1_000; i++)
            {
                if (limiter.TryAcquire())
                    Interlocked.Increment(ref allowed);
            }
        });

        Assert.Equal(1_000, allowed);
    }

    [Fact]
    public void Constructor_rejects_non_positive_arguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TokenBucketRateLimiter(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TokenBucketRateLimiter(1, 0));
    }
}
