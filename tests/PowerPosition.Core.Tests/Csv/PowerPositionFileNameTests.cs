using PowerPosition.Core.Csv;
using PowerPosition.Core.Tests.Support;

namespace PowerPosition.Core.Tests.Csv;

public class PowerPositionFileNameTests
{
    [Theory]
    [InlineData("2014-12-20T18:37:00", "PowerPosition_20141220_1837.csv")]
    [InlineData("2025-01-05T09:05:59", "PowerPosition_20250105_0905.csv")]
    [InlineData("2025-07-01T00:00:00", "PowerPosition_20250701_0000.csv")]
    public void For_formats_the_local_extract_time_as_yyyyMMdd_HHmm(string localTime, string expected)
    {
        PowerPositionFileName.For(DateTime.Parse(localTime)).Should().Be(expected);
    }

    [Theory]
    [InlineData(2, "PowerPosition_20141220_1837_2.csv")]
    [InlineData(10, "PowerPosition_20141220_1837_10.csv")]
    public void For_adds_a_suffix_for_later_reports_in_the_same_minute(int sequence, string expected)
    {
        PowerPositionFileName.For(new DateTime(2014, 12, 20, 18, 37, 0), sequence).Should().Be(expected);
    }

    [Fact]
    public void For_rejects_a_sequence_below_1()
    {
        var act = () => PowerPositionFileName.For(new DateTime(2014, 12, 20, 18, 37, 0), 0);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void For_does_not_depend_on_the_current_culture()
    {
        using var _ = new CultureScope("ar-SA"); // non-Gregorian default calendar

        PowerPositionFileName.For(new DateTime(2014, 12, 20, 18, 37, 0)).Should().Be("PowerPosition_20141220_1837.csv");
    }
}
