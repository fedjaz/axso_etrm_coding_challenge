namespace PowerPosition.Core.Calendar;

/// <summary>
/// Knows how the trading day maps onto wall-clock time in the market's local time zone.
/// A trading day <c>D</c> starts at 23:00 local time on <c>D - 1</c> and has one period per hour,
/// so it has 23 periods when the clocks go forward and 25 when they go back.
/// </summary>
public sealed class TradingCalendar
{
    /// <summary>Local hour at which the next trading day starts.</summary>
    public const int TradingDayStartHour = 23;

    // IANA id works on Linux and on Windows (.NET uses ICU); the Windows id is a fallback for hosts without ICU.
    private static readonly string[] LondonTimeZoneIds = ["Europe/London", "GMT Standard Time"];

    public TradingCalendar(TimeZoneInfo timeZone)
    {
        TimeZone = timeZone ?? throw new ArgumentNullException(nameof(timeZone));
    }

    public TimeZoneInfo TimeZone { get; }

    /// <summary>Calendar for the Europe/London time zone.</summary>
    public static TradingCalendar CreateLondon()
    {
        foreach (var id in LondonTimeZoneIds)
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var timeZone))
            {
                return new TradingCalendar(timeZone);
            }
        }

        throw new TimeZoneNotFoundException(
            $"Could not find the London time zone (tried: {string.Join(", ", LondonTimeZoneIds)}). " +
            "Make sure time zone data (tzdata) is installed.");
    }

    /// <summary>Converts an instant to local wall-clock time, keeping the UTC offset in force at that instant.</summary>
    public DateTimeOffset ToLocal(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, TimeZone);

    /// <summary>The trading day that is in progress at the given local wall-clock time.</summary>
    public static DateOnly GetTradingDay(DateTime localTime)
    {
        var date = DateOnly.FromDateTime(localTime);
        return localTime.Hour >= TradingDayStartHour ? date.AddDays(1) : date;
    }

    /// <summary>
    /// Local start time of every period of the trading day, in period order (index 0 is period 1).
    /// The offsets tell apart the repeated hour on the day the clocks go back.
    /// </summary>
    public IReadOnlyList<DateTimeOffset> GetPeriodStarts(DateOnly tradingDay)
    {
        var startUtc = StartOfTradingDayUtc(tradingDay);
        var endUtc = StartOfTradingDayUtc(tradingDay.AddDays(1));
        var periodCount = (int)(endUtc - startUtc).TotalHours;

        var starts = new DateTimeOffset[periodCount];
        for (var i = 0; i < periodCount; i++)
        {
            starts[i] = ToLocal(startUtc.AddHours(i));
        }

        return starts;
    }

    private DateTimeOffset StartOfTradingDayUtc(DateOnly tradingDay)
    {
        var localStart = tradingDay.AddDays(-1).ToDateTime(new TimeOnly(TradingDayStartHour, 0), DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localStart, TimeZone), TimeSpan.Zero);
    }
}
