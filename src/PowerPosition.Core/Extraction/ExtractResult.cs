namespace PowerPosition.Core.Extraction;

/// <summary>Outcome of a successful extract.</summary>
/// <param name="FilePath">Full path of the CSV file written.</param>
/// <param name="TradingDay">Trading day the position was reported for.</param>
/// <param name="ExtractTime">Local time of the extract (used in the file name).</param>
/// <param name="TradeCount">Number of trades returned by the trading system.</param>
public sealed record ExtractResult(string FilePath, DateOnly TradingDay, DateTimeOffset ExtractTime, int TradeCount);
