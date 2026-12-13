using System.Globalization;

namespace PowerPosition.Core.Csv;

public static class PowerPositionFileName
{
    /// <summary>
    /// File name for an extract taken at the given local time: <c>PowerPosition_YYYYMMDD_HHMM.csv</c>.
    /// A <paramref name="sequence"/> above 1 adds <c>_N</c>, for a second report with the same local minute.
    /// </summary>
    public static string For(DateTime localExtractTime, int sequence = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);

        var stamp = localExtractTime.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture);
        return sequence == 1
            ? $"PowerPosition_{stamp}.csv"
            : string.Create(CultureInfo.InvariantCulture, $"PowerPosition_{stamp}_{sequence}.csv");
    }
}
