using PowerPosition.Core.Aggregation;

namespace PowerPosition.Core.Csv;

public interface IPowerPositionCsvWriter
{
    /// <summary>Writes the report: a header row, then one "HH:mm,volume" row per period.</summary>
    Task WriteAsync(TextWriter writer, IEnumerable<HourlyPosition> positions, CancellationToken cancellationToken = default);
}
