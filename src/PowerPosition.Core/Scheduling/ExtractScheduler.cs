using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerPosition.Core.Extraction;

namespace PowerPosition.Core.Scheduling;

/// <summary>
/// Runs an extract as soon as it starts and then once every <see cref="PowerPositionOptions.IntervalMinutes"/>.
/// </summary>
/// <remarks>
/// Due times sit on a fixed grid measured with a monotonic clock (start, start + X, start + 2X, ...), so the
/// schedule does not drift with extract duration or wall-clock changes. Each extract runs on its own: a slow
/// or failing extract (for example one waiting out trading-system retries) never delays or cancels the next one.
/// </remarks>
public sealed class ExtractScheduler(
    IPowerPositionExtractor extractor,
    TimeProvider timeProvider,
    IOptions<PowerPositionOptions> options,
    ILogger<ExtractScheduler> logger)
{
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(options.Value.IntervalMinutes);
        var started = timeProvider.GetTimestamp();
        var nextDue = TimeSpan.Zero;
        var running = new List<Task>();
        var runNumber = 0;

        logger.LogInformation("Extract scheduler started; running an extract now and then every {Interval}", interval);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var wait = nextDue - timeProvider.GetElapsedTime(started);
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, timeProvider, stoppingToken);
                }

                running.RemoveAll(t => t.IsCompleted);
                if (running.Count > 0)
                {
                    logger.LogWarning(
                        "{RunningCount} earlier extract(s) still in progress; starting the next one anyway",
                        running.Count);
                }

                running.Add(RunExtractAsync(++runNumber, stoppingToken));

                nextDue = NextDue(nextDue, timeProvider.GetElapsedTime(started), interval, out var skipped);
                if (skipped > 0)
                {
                    // Only possible if the process was paused (e.g. host suspended). The extract just started
                    // covers the missed slot(s); firing them back to back would only produce duplicate reports.
                    logger.LogWarning(
                        "Scheduler fell behind; {SkippedCount} overdue slot(s) were covered by the extract just started. " +
                        "Next extract in {Wait}",
                        skipped, nextDue - timeProvider.GetElapsedTime(started));
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        finally
        {
            await Task.WhenAll(running);
            logger.LogInformation("Extract scheduler stopped after {RunCount} extract(s)", runNumber);
        }
    }

    /// <summary>
    /// The slot after <paramref name="currentDue"/> on the start + n * interval grid, or, if that has already
    /// passed, the first slot still in the future (counting the overdue slots skipped).
    /// </summary>
    internal static TimeSpan NextDue(TimeSpan currentDue, TimeSpan elapsed, TimeSpan interval, out long skipped)
    {
        var next = currentDue + interval;
        if (next > elapsed)
        {
            skipped = 0;
            return next;
        }

        var firstFutureSlot = interval * (Math.Floor(elapsed / interval) + 1);
        skipped = (long)((firstFutureSlot - next) / interval);
        return firstFutureSlot;
    }

    private Task RunExtractAsync(int runNumber, CancellationToken stoppingToken) => Task.Run(async () =>
    {
        using var scope = logger.BeginScope("Run {ExtractRun}", runNumber);
        try
        {
            var result = await extractor.RunAsync(stoppingToken);
            logger.LogInformation("Extract {ExtractRun} completed: {FilePath}", runNumber, result.FilePath);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning("Extract {ExtractRun} was cancelled because the application is stopping", runNumber);
        }
        catch (Exception ex)
        {
            // Never let one failed extract stop the schedule; production support gets the full exception.
            logger.LogError(ex, "Extract {ExtractRun} failed", runNumber);
        }
    }, CancellationToken.None);
}
