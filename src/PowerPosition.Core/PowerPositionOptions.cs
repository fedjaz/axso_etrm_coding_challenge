using System.ComponentModel.DataAnnotations;

namespace PowerPosition.Core;

/// <summary>
/// Settings for the power position extract, bound from the <c>PowerPosition</c> configuration section.
/// </summary>
public sealed class PowerPositionOptions
{
    public const string SectionName = "PowerPosition";

    /// <summary>Folder the CSV files are written to. Created if it does not exist.</summary>
    [Required(AllowEmptyStrings = false)]
    public string OutputDirectory { get; set; } = string.Empty;

    /// <summary>Minutes between scheduled extracts (used by the worker).</summary>
    [Range(1, 24 * 60)]
    public int IntervalMinutes { get; set; } = 5;

    /// <summary>How many times the trading system is called before an extract is reported as failed.</summary>
    [Range(1, 100)]
    public int MaxFetchAttempts { get; set; } = 10;

    /// <summary>How long to wait for one call to the trading system before treating it as failed (and retrying).</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:10:00")]
    public TimeSpan FetchTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Pause between failed calls to the trading system.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:10:00")]
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);
}
