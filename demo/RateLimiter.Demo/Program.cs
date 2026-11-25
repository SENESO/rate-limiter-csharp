using RateLimiter;

Console.WriteLine("== token bucket: capacity 5, refill 2 tokens/sec ==");
Console.WriteLine("25 requests arrive, one every 150 ms (faster than the refill rate)");
Console.WriteLine();

var bucket = new TokenBucketRateLimiter(capacity: 5, refillPerSecond: 2);
var started = DateTimeOffset.UtcNow;
for (var i = 1; i <= 25; i++)
{
    var allowed = bucket.TryAcquire();
    var t = (DateTimeOffset.UtcNow - started).TotalSeconds;
    Console.WriteLine($"t+{t,5:0.00}s  request {i,2}  {(allowed ? "ALLOWED" : "DENIED ")}  (tokens left: {bucket.AvailableTokens,5:0.00})");
    await Task.Delay(150);
}

Console.WriteLine();
Console.WriteLine("== sliding window: limit 8 requests per 2 seconds ==");
Console.WriteLine("12 requests arrive in one burst, then 4 more after 2.1 seconds");
Console.WriteLine();

var window = new SlidingWindowRateLimiter(limit: 8, window: TimeSpan.FromSeconds(2));
started = DateTimeOffset.UtcNow;

void Fire(int i)
{
    var allowed = window.TryAcquire();
    var t = (DateTimeOffset.UtcNow - started).TotalSeconds;
    Console.WriteLine($"t+{t,5:0.00}s  request {i,2}  {(allowed ? "ALLOWED" : "DENIED ")}  (remaining: {window.Remaining})");
}

for (var i = 1; i <= 12; i++)
    Fire(i);

Console.WriteLine();
Console.WriteLine("... waiting for the window to slide ...");
Console.WriteLine();
await Task.Delay(2100);

for (var i = 13; i <= 16; i++)
    Fire(i);
