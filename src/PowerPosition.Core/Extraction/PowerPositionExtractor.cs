using System.Diagnostics;
using System.Text;
using Axpo;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerPosition.Core.Aggregation;
using PowerPosition.Core.Calendar;
using PowerPosition.Core.Csv;
using PowerPosition.Core.Resilience;
using Polly;

namespace PowerPosition.Core.Extraction;

public sealed class PowerPositionExtractor(
    IPowerService powerService,
    [FromKeyedServices(TradingSystemResilience.PipelineKey)] ResiliencePipeline tradingSystemPipeline,
    IPositionAggregator aggregator,
    IPowerPositionCsvWriter csvWriter,
    TradingCalendar calendar,
    TimeProvider timeProvider,
    IOptions<PowerPositionOptions> options,
    ILogger<PowerPositionExtractor> logger) : IPowerPositionExtractor
{
    private const int MaxReportsPerMinute = 100;

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public async Task<ExtractResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        // The extract time is fixed up front: it names the file and picks the trading day, however long retries take.
        var extractTime = calendar.ToLocal(timeProvider.GetUtcNow());
        var tradingDay = TradingCalendar.GetTradingDay(extractTime.DateTime);

        using var scope = logger.BeginScope("Extract at {ExtractTime:yyyy-MM-dd HH:mm:ss zzz}", extractTime);

        var stopwatch = Stopwatch.StartNew();
        logger.LogInformation("Starting power position extract for trading day {TradingDay:yyyy-MM-dd}", tradingDay);

        var trades = await FetchTradesAsync(tradingDay, cancellationToken);
        logger.LogInformation("Retrieved {TradeCount} trades from the trading system", trades.Count);

        var positions = aggregator.Aggregate(tradingDay, trades);

        var filePath = await WriteFileAsync(
            Path.GetFullPath(settings.OutputDirectory), extractTime.DateTime, positions, cancellationToken);

        logger.LogInformation(
            "Wrote {PeriodCount} hourly positions to {FilePath} in {ElapsedMs} ms",
            positions.Count, filePath, stopwatch.ElapsedMilliseconds);

        return new ExtractResult(filePath, tradingDay, extractTime, trades.Count);
    }

    /// <summary>Gets the trades through the resilience pipeline (per-call timeout and retries).</summary>
    private async Task<IReadOnlyList<PowerTrade>> FetchTradesAsync(DateOnly tradingDay, CancellationToken cancellationToken)
    {
        var request = (PowerService: powerService, Date: tradingDay.ToDateTime(TimeOnly.MinValue));

        return await tradingSystemPipeline.ExecuteAsync(
            static async (state, token) =>
            {
                // The service API takes no cancellation token, so stop waiting for it when the pipeline's
                // timeout (or the caller) cancels; Polly then reports the timeout and retries.
                var trades = await state.PowerService.GetTradesAsync(state.Date).WaitAsync(token);
                return (IReadOnlyList<PowerTrade>)(trades?.ToList() ?? []);
            },
            request,
            cancellationToken);
    }

    private async Task<string> WriteFileAsync(
        string directory, DateTime localExtractTime, IReadOnlyList<HourlyPosition> positions, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);

        // Write to a temporary file and move it into place, so readers never see a half-written report.
        // The temp name is unique, so concurrent writers (e.g. overlapping runs) never share one.
        var tempPath = Path.Combine(directory, $"{PowerPositionFileName.For(localExtractTime)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var writer = new StreamWriter(tempPath, append: false, Utf8NoBom))
            {
                await csvWriter.WriteAsync(writer, positions, cancellationToken);
            }

            return Publish(tempPath, directory, localExtractTime);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>
    /// Moves the finished report to its final name without ever replacing an existing report. A name can be
    /// taken by the repeated hour when the clocks go back (01:30 BST and 01:30 GMT have the same local time)
    /// or by another extract in the same minute; the report then gets a sequence suffix instead.
    /// </summary>
    private string Publish(string tempPath, string directory, DateTime localExtractTime)
    {
        for (var sequence = 1; sequence <= MaxReportsPerMinute; sequence++)
        {
            var filePath = Path.Combine(directory, PowerPositionFileName.For(localExtractTime, sequence));
            try
            {
                File.Move(tempPath, filePath, overwrite: false);
            }
            catch (IOException) when (File.Exists(filePath))
            {
                continue;
            }

            if (sequence > 1)
            {
                logger.LogWarning(
                    "A report named {ExistingFileName} already exists (clocks going back or another extract in the " +
                    "same minute); kept it and wrote this report as {FilePath}",
                    PowerPositionFileName.For(localExtractTime), filePath);
            }

            return filePath;
        }

        throw new IOException(
            $"Could not find a free file name for the extract at {localExtractTime:yyyy-MM-dd HH:mm} " +
            $"after {MaxReportsPerMinute} attempts in {directory}.");
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not delete temporary file {TempPath}", path);
        }
    }
}
