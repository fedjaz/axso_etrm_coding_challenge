using PowerPosition.Core.Calendar;

namespace PowerPosition.Core.Tests.Calendar;

public class TradingCalendarTests
{
    private readonly TradingCalendar _calendar = TradingCalendar.CreateLondon();

    [Theory]
    [InlineData("2025-01-10T00:00:00", "2025-01-10")]
    [InlineData("2025-01-10T12:00:00", "2025-01-10")]
    [InlineData("2025-01-10T22:59:59", "2025-01-10")]
    [InlineData("2025-01-10T23:00:00", "2025-01-11")]
    [InlineData("2025-12-31T23:30:00", "2026-01-01")]
    public void GetTradingDay_rolls_over_to_the_next_day_at_23_00(string localTime, string expectedDay)
    {
        TradingCalendar.GetTradingDay(DateTime.Parse(localTime))
            .Should().Be(DateOnly.Parse(expectedDay));
    }

    [Fact]
    public void GetPeriodStarts_on_a_normal_day_has_24_hours_starting_at_23_00_the_day_before()
    {
        var starts = _calendar.GetPeriodStarts(new DateOnly(2025, 1, 15));

        starts.Should().HaveCount(24);
        starts[0].Should().Be(new DateTimeOffset(2025, 1, 14, 23, 0, 0, TimeSpan.Zero));
        starts[1].Should().Be(new DateTimeOffset(2025, 1, 15, 0, 0, 0, TimeSpan.Zero));
        starts[^1].Should().Be(new DateTimeOffset(2025, 1, 15, 22, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void GetPeriodStarts_in_summer_uses_british_summer_time()
    {
        var starts = _calendar.GetPeriodStarts(new DateOnly(2025, 7, 1));

        starts.Should().HaveCount(24);
        starts[0].Should().Be(new DateTimeOffset(2025, 6, 30, 23, 0, 0, TimeSpan.FromHours(1)));
        starts.Should().OnlyContain(s => s.Offset == TimeSpan.FromHours(1));
    }

    [Fact]
    public void GetPeriodStarts_when_clocks_go_forward_has_23_hours_and_skips_01_00()
    {
        // 30 March 2025: clocks went from 01:00 GMT to 02:00 BST.
        var starts = _calendar.GetPeriodStarts(new DateOnly(2025, 3, 30));

        Labels(starts).Should().Equal(
            "23:00", "00:00", "02:00", "03:00", "04:00", "05:00", "06:00", "07:00", "08:00", "09:00", "10:00", "11:00",
            "12:00", "13:00", "14:00", "15:00", "16:00", "17:00", "18:00", "19:00", "20:00", "21:00", "22:00");
    }

    [Fact]
    public void GetPeriodStarts_when_clocks_go_back_has_25_hours_and_repeats_01_00()
    {
        // 26 October 2025: clocks went from 02:00 BST back to 01:00 GMT.
        var starts = _calendar.GetPeriodStarts(new DateOnly(2025, 10, 26));

        Labels(starts).Should().Equal(
            "23:00", "00:00", "01:00", "01:00", "02:00", "03:00", "04:00", "05:00", "06:00", "07:00", "08:00", "09:00",
            "10:00", "11:00", "12:00", "13:00", "14:00", "15:00", "16:00", "17:00", "18:00", "19:00", "20:00", "21:00",
            "22:00");
        starts[2].Offset.Should().Be(TimeSpan.FromHours(1), "the first 01:00 is still BST");
        starts[3].Offset.Should().Be(TimeSpan.Zero, "the second 01:00 is GMT");
    }

    [Fact]
    public void GetPeriodStarts_are_one_hour_apart_in_real_time()
    {
        foreach (var day in new[] { new DateOnly(2025, 3, 30), new DateOnly(2025, 10, 26), new DateOnly(2025, 6, 1) })
        {
            var starts = _calendar.GetPeriodStarts(day);
            starts.Zip(starts.Skip(1), (a, b) => b - a).Should().OnlyContain(gap => gap == TimeSpan.FromHours(1));
        }
    }

    [Theory]
    [InlineData("2025-07-01T12:34:00Z", "2025-07-01T13:34:00+01:00")]
    [InlineData("2025-01-15T12:34:00Z", "2025-01-15T12:34:00+00:00")]
    public void ToLocal_converts_to_london_time(string utc, string expectedLocal)
    {
        var local = _calendar.ToLocal(DateTimeOffset.Parse(utc));

        local.DateTime.Should().Be(DateTimeOffset.Parse(expectedLocal).DateTime);
        local.Offset.Should().Be(DateTimeOffset.Parse(expectedLocal).Offset);
    }

    [Fact]
    public void Constructor_rejects_a_null_time_zone()
    {
        var act = () => new TradingCalendar(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    private static IEnumerable<string> Labels(IEnumerable<DateTimeOffset> starts) =>
        starts.Select(s => s.ToString("HH:mm"));
}
