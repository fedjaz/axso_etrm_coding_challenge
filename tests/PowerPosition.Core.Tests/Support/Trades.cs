using Axpo;

namespace PowerPosition.Core.Tests.Support;

internal static class Trades
{
    /// <summary>A trade for <paramref name="date"/> with one volume per period, in period order.</summary>
    public static PowerTrade Create(DateTime date, params double[] volumes)
    {
        var trade = PowerTrade.Create(date, volumes.Length);
        for (var i = 0; i < volumes.Length; i++)
        {
            trade.Periods[i].SetVolume(volumes[i]);
        }

        return trade;
    }

    /// <summary>A trade with the same volume in each of <paramref name="periods"/> periods.</summary>
    public static PowerTrade Flat(DateTime date, int periods, double volume) =>
        Create(date, Enumerable.Repeat(volume, periods).ToArray());
}
