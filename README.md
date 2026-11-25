# rate-limiter-csharp

Thread-safe, dependency-free rate limiters for .NET: a token bucket and a sliding window log, both with an injectable clock so every test is deterministic.

[![ci](https://github.com/SENESO/rate-limiter-csharp/actions/workflows/ci.yml/badge.svg)](https://github.com/SENESO/rate-limiter-csharp/actions/workflows/ci.yml)

## What's inside

- **`TokenBucketRateLimiter`** — constant-rate refill with bounded bursts. Smooths traffic: the caller can spend the whole bucket at once, but the average rate never exceeds the refill rate.
- **`SlidingWindowRateLimiter`** — exact per-window counting. Records permits in small time buckets and stops counting each one as it slides out of the window, so the limit holds over any interval of window length.

Both are single-object and lock-based. The token bucket is allocation-free on the hot path; the sliding window keeps a small dictionary of active buckets.

## Quick start

```csharp
using RateLimiter;

var limiter = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 2);

if (limiter.TryAcquire())
{
    // handle the request
}
else
{
    TimeSpan retryAfter = limiter.GetDelay();
    // reject with 429 + Retry-After
}
```

```csharp
var window = new SlidingWindowRateLimiter(limit: 100, window: TimeSpan.FromMinutes(1));

if (!window.TryAcquire())
{
    TimeSpan retryAfter = window.GetRetryAfter();
}
```

Inject `SystemClock.Instance` in production (the default) and a controllable `IClock` in tests:

```csharp
var clock = new ManualClock();
var limiter = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 2, clock: clock);
clock.Advance(TimeSpan.FromSeconds(1)); // deterministic refill
```

## How they work

### Token bucket

The bucket holds up to `capacity` tokens and earns `refillPerSecond` tokens per second of elapsed time, capped at capacity. A request takes tokens if it can, otherwise it is rejected and `GetDelay` says how long until it fits: `missing tokens / refill rate`. The refill is lazy — computed from elapsed time when the limiter is touched — so idle limiters cost nothing.

### Sliding window log

The window is split into `bucketCount` buckets (default 60). Each accepted permit is recorded in its time bucket. A bucket stops counting once its whole span is older than the window, and is dropped. This is exact: the limit holds over any sliding interval of window length, unlike fixed-window counters that allow 2x bursts at boundaries. `GetRetryAfter` looks at the oldest active bucket and reports when its permits expire.

## Guarantees and limits

- **Thread-safe.** All state transitions happen under a single lock; stress-tested with 20 threads hammering one limiter — no overspending.
- **Single process only.** State is in-memory and per-instance. For a limit shared across nodes, put the counters in Redis or similar.
- **No persistence.** A restart resets the bucket to full and the window to empty.
- **Clock-tolerant.** A stalled or backwards clock adds no tokens and expires nothing; the limiter degrades to "stricter", never "looser".
- **No queuing.** These limiters accept or reject; they don't park callers. For pacing, read `GetDelay` / `GetRetryAfter` and schedule the retry yourself.

## Demo

```
dotnet run --project demo/RateLimiter.Demo
```

Simulates traffic arriving faster than the refill rate and prints each decision:

![demo](docs/rate-limiter-demo.png)

## Tests

```
dotnet test
```

Deterministic end to end: every time-based assertion runs against a manually advanced clock.

![tests](docs/rate-limiter-tests.png)

## License

MIT — see [LICENSE](LICENSE).
