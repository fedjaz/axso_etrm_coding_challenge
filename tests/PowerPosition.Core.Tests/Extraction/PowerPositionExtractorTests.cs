using Axpo;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Polly.Timeout;
using PowerPosition.Core.Aggregation;
using PowerPosition.Core.Calendar;
using PowerPosition.Core.Csv;
using PowerPosition.Core.Extraction;
using PowerPosition.Core.Resilience;
using PowerPosition.Core.Tests.Support;

namespace PowerPosition.Core.Tests.Extraction;

public sealed class PowerPositionExtractorTests : IDisposable
{
    private readonly TemporaryDirectory _output = new();
    private readonly Mock<IPowerService> _powerService = new(MockBehavior.Strict);
    private FakeTimeProvider _time = new(new DateTimeOffset(2025, 7, 1, 12, 34, 56, TimeSpan.Zero));
    private readonly PowerPositionOptions _options;
    private readonly TradingCalendar _calendar = TradingCalendar.CreateLondon();

    public PowerPositionExtractorTests()
    {
        _options = new PowerPositionOptions
        {
            OutputDirectory = _output.Path,
            MaxFetchAttempts = 3,
            RetryDelay = TimeSpan.Zero,
        };
    }

    public void Dispose() => _output.Dispose();

    [Fact]
    public async Task RunAsync_writes_the_report_named_after_the_local_extract_time()
    {
        // 12:34 UTC on 1 July is 13:34 in London (BST).
        ReturnTrades(new DateTime(2025, 7, 1), Trades.Flat(new DateTime(2025, 7, 1), 24, 100), Trades.Flat(new DateTime(2025, 7, 1), 24, -25.5));

        var result = await CreateExtractor().RunAsync();

        result.FilePath.Should().Be(Path.Combine(_output.Path, "PowerPosition_20250701_1334.csv"));
        result.TradingDay.Should().Be(new DateOnly(2025, 7, 1));
        result.ExtractTime.Should().Be(new DateTimeOffset(2025, 7, 1, 13, 34, 56, TimeSpan.FromHours(1)));
        result.TradeCount.Should().Be(2);

        var lines = await File.ReadAllLinesAsync(result.FilePath);
        lines.Should().HaveCount(25);
        lines[0].Should().Be("Local Time,Volume");
        lines[1].Should().Be("23:00,74.5");
        lines[24].Should().Be("22:00,74.5");
        _output.Files().Should().ContainSingle("no temporary file should be left behind");
    }

    [Theory]
    [InlineData("2025-07-01T21:59:00Z", "2025-07-01")] // 22:59 BST
    [InlineData("2025-07-01T22:00:00Z", "2025-07-02")] // 23:00 BST: next trading day has started
    [InlineData("2025-01-15T22:59:00Z", "2025-01-15")] // 22:59 GMT
    [InlineData("2025-01-15T23:00:00Z", "2025-01-16")] // 23:00 GMT
    public async Task RunAsync_requests_the_trading_day_in_progress_at_the_extract_time(string utcNow, string expectedDay)
    {
        _time = new FakeTimeProvider(DateTimeOffset.Parse(utcNow));
        var expectedDate = DateOnly.Parse(expectedDay).ToDateTime(TimeOnly.MinValue);
        ReturnTrades(expectedDate);

        var result = await CreateExtractor().RunAsync();

        result.TradingDay.Should().Be(DateOnly.Parse(expectedDay));
        _powerService.Verify(s => s.GetTradesAsync(expectedDate), Times.Once);
    }

    [Fact]
    public async Task RunAsync_retries_when_the_trading_system_fails()
    {
        var date = new DateTime(2025, 7, 1);
        _powerService.SetupSequence(s => s.GetTradesAsync(date))
            .ThrowsAsync(new PowerServiceException("Error retrieving power volumes"))
            .ThrowsAsync(new PowerServiceException("Error retrieving power volumes"))
            .ReturnsAsync([Trades.Flat(date, 24, 1)]);

        var result = await CreateExtractor().RunAsync();

        File.Exists(result.FilePath).Should().BeTrue();
        _powerService.Verify(s => s.GetTradesAsync(date), Times.Exactly(3));
    }

    [Fact]
    public async Task RunAsync_waits_the_retry_delay_between_attempts()
    {
        _options.RetryDelay = TimeSpan.FromSeconds(30);
        var date = new DateTime(2025, 7, 1);
        _powerService.SetupSequence(s => s.GetTradesAsync(date))
            .ThrowsAsync(new PowerServiceException("Error retrieving power volumes"))
            .ReturnsAsync([]);

        var run = CreateExtractor().RunAsync();
        await Eventually.Until(() => _powerService.Invocations.Count == 1);

        _time.Advance(TimeSpan.FromSeconds(29));
        await Task.Delay(50);
        _powerService.Invocations.Should().HaveCount(1, "the retry delay has not elapsed yet");

        _time.Advance(TimeSpan.FromSeconds(1));
        await run;
        _powerService.Invocations.Should().HaveCount(2);
    }

    [Fact]
    public async Task RunAsync_keeps_the_original_extract_time_when_retries_take_a_while()
    {
        _options.RetryDelay = TimeSpan.FromMinutes(2);
        var date = new DateTime(2025, 7, 1);
        _powerService.SetupSequence(s => s.GetTradesAsync(date))
            .ThrowsAsync(new PowerServiceException("Error retrieving power volumes"))
            .ReturnsAsync([]);

        var run = CreateExtractor().RunAsync();
        await Eventually.Until(() => _powerService.Invocations.Count == 1);
        _time.Advance(TimeSpan.FromMinutes(2));
        var result = await run;

        Path.GetFileName(result.FilePath).Should().Be("PowerPosition_20250701_1334.csv");
    }

    [Fact]
    public async Task RunAsync_with_a_single_attempt_does_not_retry()
    {
        _options.MaxFetchAttempts = 1;
        _powerService.Setup(s => s.GetTradesAsync(It.IsAny<DateTime>()))
            .ThrowsAsync(new PowerServiceException("Error retrieving power volumes"));

        var act = () => CreateExtractor().RunAsync();

        await act.Should().ThrowAsync<PowerServiceException>();
        _powerService.Verify(s => s.GetTradesAsync(It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task RunAsync_fails_after_the_maximum_number_of_attempts_without_writing_a_file()
    {
        _powerService.Setup(s => s.GetTradesAsync(It.IsAny<DateTime>()))
            .ThrowsAsync(new PowerServiceException("Error retrieving power volumes"));

        var act = () => CreateExtractor().RunAsync();

        await act.Should().ThrowAsync<PowerServiceException>();
        _powerService.Verify(s => s.GetTradesAsync(It.IsAny<DateTime>()), Times.Exactly(3));
        _output.Files().Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_creates_the_output_directory_when_it_does_not_exist()
    {
        _options.OutputDirectory = Path.Combine(_output.Path, "nested", "reports");
        ReturnTrades(new DateTime(2025, 7, 1));

        var result = await CreateExtractor().RunAsync();

        Path.GetDirectoryName(result.FilePath).Should().Be(_options.OutputDirectory);
        File.Exists(result.FilePath).Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_never_overwrites_a_report_written_in_the_same_minute()
    {
        ReturnTrades(new DateTime(2025, 7, 1));
        var extractor = CreateExtractor();

        var first = await extractor.RunAsync();
        var second = await extractor.RunAsync();
        var third = await extractor.RunAsync();

        Path.GetFileName(first.FilePath).Should().Be("PowerPosition_20250701_1334.csv");
        Path.GetFileName(second.FilePath).Should().Be("PowerPosition_20250701_1334_2.csv");
        Path.GetFileName(third.FilePath).Should().Be("PowerPosition_20250701_1334_3.csv");
        _output.Files().Should().HaveCount(3);
    }

    [Fact]
    public async Task RunAsync_keeps_both_reports_from_the_repeated_hour_when_the_clocks_go_back()
    {
        // 26 Oct 2025: 00:30 UTC is 01:30 BST, and an hour later 01:30 UTC is 01:30 GMT: the same local minute.
        _time = new FakeTimeProvider(new DateTimeOffset(2025, 10, 26, 0, 30, 0, TimeSpan.Zero));
        var date = new DateTime(2025, 10, 26);
        ReturnTrades(date, Trades.Flat(date, 25, 1));
        var extractor = CreateExtractor();

        var bst = await extractor.RunAsync();
        _time.Advance(TimeSpan.FromHours(1));
        ReturnTrades(date, Trades.Flat(date, 25, 2));
        var gmt = await extractor.RunAsync();

        bst.ExtractTime.Offset.Should().Be(TimeSpan.FromHours(1));
        gmt.ExtractTime.Offset.Should().Be(TimeSpan.Zero);
        Path.GetFileName(bst.FilePath).Should().Be("PowerPosition_20251026_0130.csv");
        Path.GetFileName(gmt.FilePath).Should().Be("PowerPosition_20251026_0130_2.csv");
        (await File.ReadAllLinesAsync(bst.FilePath))[1].Should().Be("23:00,1");
        (await File.ReadAllLinesAsync(gmt.FilePath))[1].Should().Be("23:00,2");
    }

    [Fact]
    public async Task RunAsync_does_not_touch_another_writers_temporary_file()
    {
        Directory.CreateDirectory(_output.Path);
        var otherTempFile = Path.Combine(_output.Path, "PowerPosition_20250701_1334.csv.tmp");
        await File.WriteAllTextAsync(otherTempFile, "in progress elsewhere");
        ReturnTrades(new DateTime(2025, 7, 1));

        await CreateExtractor().RunAsync();

        (await File.ReadAllTextAsync(otherTempFile)).Should().Be("in progress elsewhere");
    }

    [Fact]
    public async Task RunAsync_retries_a_call_to_the_trading_system_that_hangs()
    {
        _options.FetchTimeout = TimeSpan.FromSeconds(30);
        var date = new DateTime(2025, 7, 1);
        _powerService.SetupSequence(s => s.GetTradesAsync(date))
            .Returns(new TaskCompletionSource<IEnumerable<PowerTrade>>().Task) // never completes
            .ReturnsAsync([Trades.Flat(date, 24, 1)]);

        var run = CreateExtractor().RunAsync();
        await Eventually.Until(() => _powerService.Invocations.Count == 1);

        _time.Advance(TimeSpan.FromSeconds(29));
        await Task.Delay(50);
        _powerService.Invocations.Should().HaveCount(1, "the call has not timed out yet");

        _time.Advance(TimeSpan.FromSeconds(1));
        var result = await run;

        _powerService.Invocations.Should().HaveCount(2);
        File.Exists(result.FilePath).Should().BeTrue();
    }

    [Fact]
    public async Task RunAsync_fails_with_a_timeout_when_every_call_hangs()
    {
        _options.FetchTimeout = TimeSpan.FromSeconds(10);
        _powerService.Setup(s => s.GetTradesAsync(It.IsAny<DateTime>()))
            .Returns(new TaskCompletionSource<IEnumerable<PowerTrade>>().Task);

        var run = CreateExtractor().RunAsync();
        await Eventually.AdvanceUntil(_time, () => run.IsCompleted, TimeSpan.FromSeconds(1));

        await run.Invoking(r => r).Should().ThrowAsync<TimeoutRejectedException>();
        _powerService.Verify(s => s.GetTradesAsync(It.IsAny<DateTime>()), Times.Exactly(3));
        _output.Files().Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_stops_waiting_for_the_trading_system_when_cancelled()
    {
        _powerService.Setup(s => s.GetTradesAsync(It.IsAny<DateTime>()))
            .Returns(new TaskCompletionSource<IEnumerable<PowerTrade>>().Task);
        using var cts = new CancellationTokenSource();

        var run = CreateExtractor().RunAsync(cts.Token);
        await cts.CancelAsync();

        await run.Invoking(r => r).Should().ThrowAsync<OperationCanceledException>();
        _output.Files().Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_does_not_retry_after_cancellation()
    {
        using var cts = new CancellationTokenSource();
        _powerService.Setup(s => s.GetTradesAsync(It.IsAny<DateTime>()))
            .Callback(() => cts.Cancel())
            .ThrowsAsync(new PowerServiceException("Error retrieving power volumes"));

        var act = () => CreateExtractor().RunAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _powerService.Verify(s => s.GetTradesAsync(It.IsAny<DateTime>()), Times.Once);
    }

    [Fact]
    public async Task RunAsync_fails_when_the_trading_system_returns_periods_outside_the_day()
    {
        var date = new DateTime(2025, 7, 1);
        ReturnTrades(date, Trades.Flat(date, 25, 1));

        var act = () => CreateExtractor().RunAsync();

        await act.Should().ThrowAsync<InvalidDataException>();
        _output.Files().Should().BeEmpty();
    }

    [Fact]
    public async Task RunAsync_removes_the_temporary_file_when_writing_fails()
    {
        ReturnTrades(new DateTime(2025, 7, 1));
        var failingWriter = new Mock<IPowerPositionCsvWriter>();
        failingWriter
            .Setup(w => w.WriteAsync(It.IsAny<TextWriter>(), It.IsAny<IEnumerable<HourlyPosition>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("Disk full"));

        var act = () => CreateExtractor(failingWriter.Object).RunAsync();

        await act.Should().ThrowAsync<IOException>().WithMessage("Disk full");
        _output.Files().Should().BeEmpty();
    }

    private void ReturnTrades(DateTime date, params PowerTrade[] trades) =>
        _powerService.Setup(s => s.GetTradesAsync(date)).ReturnsAsync(trades);

    private PowerPositionExtractor CreateExtractor(IPowerPositionCsvWriter? csvWriter = null) => new(
        _powerService.Object,
        TradingSystemResilience.CreatePipeline(_options, _time, NullLogger.Instance),
        new PositionAggregator(_calendar),
        csvWriter ?? new PowerPositionCsvWriter(),
        _calendar,
        _time,
        Options.Create(_options),
        NullLogger<PowerPositionExtractor>.Instance);
}
