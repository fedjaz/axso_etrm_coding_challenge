using System.Globalization;
using CsvHelper;
using PowerPosition.Core.Aggregation;

namespace PowerPosition.Core.Csv;

public sealed class PowerPositionCsvWriter : IPowerPositionCsvWriter
{
    // Invariant culture: "1234.5" whatever the server's regional settings are.
    private static readonly CsvWriterOptions Options = new()
    {
        HasHeader = true,
        FormatProvider = CultureInfo.InvariantCulture,
    };

    public async Task WriteAsync(TextWriter writer, IEnumerable<HourlyPosition> positions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(positions);

        var rows = positions.Select(p => new PowerPositionCsvRow(
            p.LocalStart.ToString("HH:mm", CultureInfo.InvariantCulture),
            p.Volume));

        await using var csv = CsvWriter.Create(writer, Options, leaveOpen: true);
        await csv.WriteRecordsAsync(rows, cancellationToken);
        await csv.FlushAsync(cancellationToken);
    }
}
