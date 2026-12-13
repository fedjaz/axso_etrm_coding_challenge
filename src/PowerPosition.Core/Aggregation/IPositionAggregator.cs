using Axpo;

namespace PowerPosition.Core.Aggregation;

public interface IPositionAggregator
{
    /// <summary>Sums the trade volumes per period of the trading day.</summary>
    IReadOnlyList<HourlyPosition> Aggregate(DateOnly tradingDay, IEnumerable<PowerTrade> trades);
}
