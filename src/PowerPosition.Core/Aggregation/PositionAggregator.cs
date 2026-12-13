using Axpo;
using PowerPosition.Core.Calendar;

namespace PowerPosition.Core.Aggregation;

public sealed class PositionAggregator(TradingCalendar calendar) : IPositionAggregator
{
    public IReadOnlyList<HourlyPosition> Aggregate(DateOnly tradingDay, IEnumerable<PowerTrade> trades)
    {
        ArgumentNullException.ThrowIfNull(trades);

        var periodStarts = calendar.GetPeriodStarts(tradingDay);
        var volumes = new decimal[periodStarts.Count];

        foreach (var trade in trades)
        {
            foreach (var period in trade.Periods)
            {
                if (period.Period < 1 || period.Period > periodStarts.Count)
                {
                    throw new InvalidDataException(
                        $"Trade {trade.TradeId} has period {period.Period}, but trading day {tradingDay:yyyy-MM-dd} " +
                        $"only has periods 1 to {periodStarts.Count}.");
                }

                // decimal keeps sums such as 0.1 + 0.2 exact in the report.
                volumes[period.Period - 1] += (decimal)period.Volume;
            }
        }

        var positions = new HourlyPosition[periodStarts.Count];
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = new HourlyPosition(i + 1, periodStarts[i], volumes[i]);
        }

        return positions;
    }
}
