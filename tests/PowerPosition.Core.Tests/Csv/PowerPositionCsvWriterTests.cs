using PowerPosition.Core.Aggregation;
using PowerPosition.Core.Csv;
using PowerPosition.Core.Tests.Support;

namespace PowerPosition.Core.Tests.Csv;

public class PowerPositionCsvWriterTests
{
    private readonly PowerPositionCsvWriter _writer = new();

    [Fact]
    public async Task WriteAsync_writes_a_header_row_then_local_time_and_volume_per_hour()
    {
        var csv = await WriteAsync(
            Position(1, 2025, 1, 14, 23, 150m),
            Position(2, 2025, 1, 15, 0, -20m),
            Position(3, 2025, 1, 15, 13, 80.25m));

        csv.Should().Be("Local Time,Volume\r\n23:00,150\r\n00:00,-20\r\n13:00,80.25\r\n");
    }

    [Fact]
    public async Task WriteAsync_uses_invariant_number_format_whatever_the_current_culture()
    {
        using var _ = new CultureScope("de-DE");

        var csv = await WriteAsync(Position(1, 2025, 1, 15, 9, 1234.5m));

        csv.Should().Be("Local Time,Volume\r\n09:00,1234.5\r\n");
    }

    [Fact]
    public async Task WriteAsync_with_no_positions_writes_only_the_header()
    {
        var csv = await WriteAsync();

        csv.Should().Be("Local Time,Volume\r\n");
    }

    [Fact]
    public async Task WriteAsync_leaves_the_writer_open()
    {
        await using var writer = new StringWriter();

        await _writer.WriteAsync(writer, [Position(1, 2025, 1, 15, 9, 1m)]);

        var act = () => writer.Write("more");
        act.Should().NotThrow();
    }

    private async Task<string> WriteAsync(params HourlyPosition[] positions)
    {
        await using var writer = new StringWriter();
        await _writer.WriteAsync(writer, positions);
        return writer.ToString();
    }

    private static HourlyPosition Position(int period, int year, int month, int day, int hour, decimal volume) =>
        new(period, new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero), volume);
}
