using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace RateLimiter.Tests;

public class SlidingWindowRateLimiterTests
{
    [Fact]
    public void Allows_up_to_the_limit_then_denies()
    {
        var limiter = new SlidingWindowRateLimiter(limit: 3, window: TimeSpan.FromSeconds(10), clock: new ManualClock());

        Assert.True(limiter.TryAcquire());
        Assert.True(limiter.TryAcquire());
        Assert.True(limiter.TryAcquire());
        Assert.False(limiter.TryAcquire());
    }

    [Fact]
    public void Permits_free_up_after_the_window_slides()
    {
        var clock = new ManualClock();
        var limiter = new SlidingWindowRateLimiter(limit: 2, window: TimeSpan.FromSeconds(10), clock: clock);
        limiter.TryAcquire(2);

        clock.Advance(TimeSpan.FromSeconds(11));

        Assert.True(limiter.TryAcquire());
    }

    [Fact]
    public void Old_permits_expire_while_recent_ones_still_count()
    {
        var clock = new ManualClock();
        var limiter = new SlidingWindowRateLimiter(limit: 5, window: TimeSpan.FromSeconds(10), bucketCount: 10, clock: clock);

        limiter.TryAcquire(3);
        clock.Advance(TimeSpan.FromSeconds(9));
        limiter.TryAcquire(2); // window now holds all 5
        Assert.False(limiter.TryAcquire());

        clock.Advance(TimeSpan.FromSeconds(2)); // first 3 permits are 11s old, expired

        Assert.True(limiter.TryAcquire(3));
        Assert.False(limiter.TryAcquire());
    }

    [Fact]
    public void Request_larger_than_limit_is_never_served()
    {
        var limiter = new SlidingWindowRateLimiter(limit: 5, window: TimeSpan.FromMinutes(1), clock: new ManualClock());

        Assert.False(limiter.TryAcquire(6));
    }

    [Fact]
    public void GetRetryAfter_is_zero_under_the_limit()
    {
        var limiter = new SlidingWindowRateLimiter(limit: 5, window: TimeSpan.FromSeconds(10), clock: new ManualClock());
        limiter.TryAcquire(4);

        Assert.Equal(TimeSpan.Zero, limiter.GetRetryAfter());
    }

    [Fact]
    public void GetRetryAfter_points_at_the_oldest_expiring_permits()
    {
        var clock = new ManualClock();
        var limiter = new SlidingWindowRateLimiter(limit: 2, window: TimeSpan.FromSeconds(10), bucketCount: 10, clock: clock);

        limiter.TryAcquire();
        clock.Advance(TimeSpan.FromSeconds(4));
        limiter.TryAcquire();
        clock.Advance(TimeSpan.FromSeconds(2));

        // oldest permit was taken 6s ago; it frees up 4s from now
        Assert.InRange(limiter.GetRetryAfter().TotalSeconds, 3.9, 4.1);
    }

    [Fact]
    public void Remaining_tracks_consumed_and_expired_permits()
    {
        var clock = new ManualClock();
        var limiter = new SlidingWindowRateLimiter(limit: 5, window: TimeSpan.FromSeconds(10), clock: clock);

        Assert.Equal(5, limiter.Remaining);
        limiter.TryAcquire(3);
        Assert.Equal(2, limiter.Remaining);

        clock.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(5, limiter.Remaining);
    }

    [Fact]
    public void Survives_concurrent_hammering_without_overspending()
    {
        var limiter = new SlidingWindowRateLimiter(limit: 500, window: TimeSpan.FromMinutes(1));
        var allowed = 0;

        Parallel.For(0, 20, _ =>
        {
            for (var i = 0; i < 500; i++)
            {
                if (limiter.TryAcquire())
                    Interlocked.Increment(ref allowed);
            }
        });

        Assert.Equal(500, allowed);
    }

    [Fact]
    public void Constructor_rejects_non_positive_arguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlidingWindowRateLimiter(0, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlidingWindowRateLimiter(1, TimeSpan.Zero));
    }
}
