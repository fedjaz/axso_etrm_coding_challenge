using Microsoft.Extensions.Time.Testing;

namespace PowerPosition.Core.Tests.Support;

internal static class Eventually
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>Waits (in real time) until <paramref name="condition"/> holds.</summary>
    public static async Task Until(Func<bool> condition)
    {
        using var cts = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            await Task.Delay(5, cts.Token);
        }
    }

    /// <summary>
    /// Moves fake time forward in small steps, letting background work run between steps,
    /// until <paramref name="condition"/> holds.
    /// </summary>
    public static async Task AdvanceUntil(FakeTimeProvider time, Func<bool> condition, TimeSpan step)
    {
        using var cts = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            time.Advance(step);
            await Task.Delay(5, cts.Token);
        }
    }
}
