namespace PowerPosition.Core.Aggregation;

/// <summary>Net volume for one period (hour) of a trading day.</summary>
/// <param name="Period">1-based period number within the trading day.</param>
/// <param name="LocalStart">Local wall-clock start of the period, with the UTC offset in force.</param>
/// <param name="Volume">Sum of the volumes of all trades for the period.</param>
public sealed record HourlyPosition(int Period, DateTimeOffset LocalStart, decimal Volume);
