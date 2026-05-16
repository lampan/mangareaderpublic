using System.Diagnostics;
using MangaReaderAPI.Services;

namespace Test.Services;

// RateLimiterService has no external dependencies so these are pure unit tests.
// WaitForRateLimitAsync adds a hard 100ms jitter buffer on top of the backoff, so
// the observable wait is backoff + 101ms. Base=80ms means adjacent levels differ by
// 80ms — enough to distinguish reliably without the tests being too slow.
[Trait("Category", "Unit")]
public class RateLimiterServiceTests
{
    private static readonly TimeSpan Base = TimeSpan.FromMilliseconds(80);

    // Backoff formula: base * 2^(ConsecRL-1), so:
    //   ConsecRL=1 → 80ms  → wait ≈ 181ms
    //   ConsecRL=2 → 160ms → wait ≈ 261ms
    //   ConsecRL=3 → 320ms → wait ≈ 421ms

    // ── Baseline ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task RecordSuccessAsync_IsNoOp_WhenCounterIsZero()
    {
        var svc = new RateLimiterService();

        await svc.RecordSuccessAsync("test");
        await svc.RecordSuccessAsync("test");

        var sw = Stopwatch.StartNew();
        await svc.WaitForRateLimitAsync("test", TimeSpan.FromMilliseconds(1));
        sw.Stop();

        // No backoff was ever set — should return almost immediately.
        Assert.True(sw.ElapsedMilliseconds < 50,
            $"Expected no backoff, got {sw.ElapsedMilliseconds}ms");
    }

    // ── Decay: must require 3 successes per level ─────────────────────────────

    [Fact]
    public async Task RecordSuccessAsync_DoesNotDecrement_BeforeThreeSuccesses()
    {
        // ConsecRL=1 after one rate limit. Two successes are below the threshold of 3,
        // so ConsecRL stays at 1. The next rate limit should escalate to ConsecRL=2
        // (wait≈261ms), NOT reset to ConsecRL=1 (wait≈181ms) as the old hard-reset did.
        var svc = new RateLimiterService();
        const string key = "test";

        await svc.RecordRateLimitAsync(key, Base);           // ConsecRL=1

        await Task.Delay(Base + TimeSpan.FromMilliseconds(60)); // drain backoff

        await svc.RecordSuccessAsync(key);                   // ConsecSucc=1
        await svc.RecordSuccessAsync(key);                   // ConsecSucc=2 (threshold=3, not yet)

        await svc.RecordRateLimitAsync(key, Base);           // ConsecRL=2, backoff=160ms

        var sw = Stopwatch.StartNew();
        await svc.WaitForRateLimitAsync(key, TimeSpan.FromMilliseconds(1));
        sw.Stop();

        // ConsecRL=2 → wait≈261ms. Old reset would give ConsecRL=1 → wait≈181ms.
        Assert.True(sw.ElapsedMilliseconds >= 200,
            $"Expected ≥200ms (ConsecRL=2 backoff), got {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task RecordSuccessAsync_Decrements_AfterThreeSuccesses()
    {
        // After exactly three successes, ConsecRL drops from 2 to 1.
        // The next rate limit escalates to ConsecRL=2 (wait≈261ms),
        // not ConsecRL=3 (wait≈421ms) as if it had never decremented.
        var svc = new RateLimiterService();
        const string key = "test";

        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=1
        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=2, backoff=160ms

        await Task.Delay(Base * 3 + TimeSpan.FromMilliseconds(60)); // drain backoff

        await svc.RecordSuccessAsync(key);                           // ConsecSucc=1
        await svc.RecordSuccessAsync(key);                           // ConsecSucc=2
        await svc.RecordSuccessAsync(key);                           // ConsecSucc=3 → ConsecRL=1

        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=2, backoff=160ms

        var sw = Stopwatch.StartNew();
        await svc.WaitForRateLimitAsync(key, TimeSpan.FromMilliseconds(1));
        sw.Stop();

        // ConsecRL=2 → wait≈261ms. No decrement would give ConsecRL=3 → wait≈421ms.
        Assert.True(sw.ElapsedMilliseconds >= 200,
            $"Expected ≥200ms (ConsecRL=2), got {sw.ElapsedMilliseconds}ms");
        Assert.True(sw.ElapsedMilliseconds < 360,
            $"Expected <360ms (not ConsecRL=3 which would be ≈421ms), got {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task RecordRateLimitAsync_ResetsSuccessCounter()
    {
        // Two successes progress toward a decrement, then a rate limit fires —
        // that resets ConsecSucc to 0. Two more successes afterwards still don't
        // decrement (need to restart from 0 again).
        var svc = new RateLimiterService();
        const string key = "test";

        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=1

        await Task.Delay(Base + TimeSpan.FromMilliseconds(60));

        await svc.RecordSuccessAsync(key);                           // ConsecSucc=1
        await svc.RecordSuccessAsync(key);                           // ConsecSucc=2

        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=2, ConsecSucc reset to 0

        await Task.Delay(Base * 3 + TimeSpan.FromMilliseconds(60)); // drain 160ms backoff

        await svc.RecordSuccessAsync(key);                           // ConsecSucc=1 (restarted)
        await svc.RecordSuccessAsync(key);                           // ConsecSucc=2 (still < 3)

        // ConsecRL still=2 (not decremented). Next RL → ConsecRL=3, backoff=320ms, wait≈421ms.
        await svc.RecordRateLimitAsync(key, Base);

        var sw = Stopwatch.StartNew();
        await svc.WaitForRateLimitAsync(key, TimeSpan.FromMilliseconds(1));
        sw.Stop();

        // ConsecRL=3 → wait≈421ms. If reset wasn't working, ConsecRL would have
        // decremented at ConsecSucc=3 → ConsecRL=2 → wait≈261ms.
        Assert.True(sw.ElapsedMilliseconds >= 350,
            $"Expected ≥350ms (ConsecRL=3, success counter was reset), got {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task RecordSuccessAsync_FullDecay_ToZeroAfterEnoughSuccesses()
    {
        // 2 rate limits → ConsecRL=2. 6 successes (3 per step) → ConsecRL=0.
        // Next rate limit starts fresh at ConsecRL=1 (wait≈181ms),
        // not ConsecRL=2 (wait≈261ms) as if still partially elevated.
        var svc = new RateLimiterService();
        const string key = "test";

        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=1
        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=2, backoff=160ms

        await Task.Delay(Base * 3 + TimeSpan.FromMilliseconds(60)); // drain 160ms backoff

        for (var i = 0; i < 6; i++)                                  // 6 successes → ConsecRL=0
            await svc.RecordSuccessAsync(key);

        await svc.RecordRateLimitAsync(key, Base);                   // ConsecRL=1, backoff=80ms

        var sw = Stopwatch.StartNew();
        await svc.WaitForRateLimitAsync(key, TimeSpan.FromMilliseconds(1));
        sw.Stop();

        // ConsecRL=1 → wait≈181ms. Not fully decayed would give ConsecRL=2 → wait≈261ms.
        Assert.True(sw.ElapsedMilliseconds >= 140,
            $"Expected ≥140ms (ConsecRL=1 after full decay), got {sw.ElapsedMilliseconds}ms");
        Assert.True(sw.ElapsedMilliseconds < 230,
            $"Expected <230ms (not ConsecRL=2 which would be ≈261ms), got {sw.ElapsedMilliseconds}ms");
    }

    // ── WaitForRateLimitAsync interval enforcement ────────────────────────────

    [Fact]
    public async Task WaitForRateLimitAsync_EnforcesMinimumInterval_BetweenRequests()
    {
        var svc = new RateLimiterService();
        var interval = TimeSpan.FromMilliseconds(20);

        await svc.WaitForRateLimitAsync("test", interval); // first call — no wait

        var sw = Stopwatch.StartNew();
        await svc.WaitForRateLimitAsync("test", interval); // second call — should wait ~20ms
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds >= 10,
            $"Expected interval enforcement ≥10ms, got {sw.ElapsedMilliseconds}ms");
    }
}
