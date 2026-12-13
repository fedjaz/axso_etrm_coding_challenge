using Axpo;
using PowerPosition.Core.Aggregation;
using PowerPosition.Core.Calendar;
using PowerPosition.Core.Tests.Support;

namespace PowerPosition.Core.Tests.Aggregation;

public class PositionAggregatorTests
{
    private readonly PositionAggregator _aggregator = new(TradingCalendar.CreateLondon());

    [Fact]
    public void Aggregate_matches_the_example_in_the_requirements()
    {
        var day = new DateOnly(2015, 4, 1);
        var date = day.ToDateTime(TimeOnly.MinValue);
        var trade1 = Trades.Flat(date, 24, 100);
        var trade2 = Trades.Create(date, [.. Enumerable.Repeat(50.0, 11), .. Enumerable.Repeat(-20.0, 13)]);

        var positions = _aggregator.Aggregate(day, [trade1, trade2]);

        positions.Select(p => (p.LocalStart.ToString("HH:mm"), p.Volume)).Should().Equal(
            ("23:00", 150m), ("00:00", 150m), ("01:00", 150m), ("02:00", 150m), ("03:00", 150m), ("04:00", 150m),
            ("05:00", 150m), ("06:00", 150m), ("07:00", 150m), ("08:00", 150m), ("09:00", 150m), ("10:00", 80m),
            ("11:00", 80m), ("12:00", 80m), ("13:00", 80m), ("14:00", 80m), ("15:00", 80m), ("16:00", 80m),
            ("17:00", 80m), ("18:00", 80m), ("19:00", 80m), ("20:00", 80m), ("21:00", 80m), ("22:00", 80m));
        positions.Select(p => p.Period).Should().Equal(Enumerable.Range(1, 24));
    }

    [Fact]
    public void Aggregate_with_no_trades_reports_zero_for_every_hour()
    {
        var positions = _aggregator.Aggregate(new DateOnly(2025, 1, 15), []);

        positions.Should().HaveCount(24);
        positions.Should().OnlyContain(p => p.Volume == 0m);
    }

    [Fact]
    public void Aggregate_on_the_long_day_keeps_both_01_00_hours_separate()
    {
        var day = new DateOnly(2025, 10, 26);
        var date = day.ToDateTime(TimeOnly.MinValue);
        var volumes = Enumerable.Range(1, 25).Select(i => (double)i).ToArray();

        var positions = _aggregator.Aggregate(day, [Trades.Create(date, volumes), Trades.Create(date, volumes)]);

        positions.Should().HaveCount(25);
        positions[2].Should().Be(new HourlyPosition(3, new DateTimeOffset(2025, 10, 26, 1, 0, 0, TimeSpan.FromHours(1)), 6m));
        positions[3].Should().Be(new HourlyPosition(4, new DateTimeOffset(2025, 10, 26, 1, 0, 0, TimeSpan.Zero), 8m));
    }

    [Fact]
    public void Aggregate_on_the_short_day_reports_23_hours()
    {
        var day = new DateOnly(2025, 3, 30);

        var positions = _aggregator.Aggregate(day, [Trades.Flat(day.ToDateTime(TimeOnly.MinValue), 23, 10)]);

        positions.Should().HaveCount(23);
        positions.Should().OnlyContain(p => p.Volume == 10m);
    }

    [Fact]
    public void Aggregate_sums_without_floating_point_noise()
    {
        var day = new DateOnly(2025, 1, 15);
        var date = day.ToDateTime(TimeOnly.MinValue);

        var positions = _aggregator.Aggregate(day, [Trades.Flat(date, 24, 0.1), Trades.Flat(date, 24, 0.2)]);

        positions.Should().OnlyContain(p => p.Volume == 0.3m);
    }

    [Fact]
    public void Aggregate_rejects_a_period_the_trading_day_does_not_have()
    {
        // 30 March 2025 only has 23 periods.
        var day = new DateOnly(2025, 3, 30);

        var act = () => _aggregator.Aggregate(day, [Trades.Flat(day.ToDateTime(TimeOnly.MinValue), 24, 1)]);

        act.Should().Throw<InvalidDataException>().WithMessage("*period 24*1 to 23*");
    }

    [Fact]
    public void Aggregate_rejects_null_trades()
    {
        var act = () => _aggregator.Aggregate(new DateOnly(2025, 1, 15), (IEnumerable<PowerTrade>)null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
