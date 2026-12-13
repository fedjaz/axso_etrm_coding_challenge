using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using PowerPosition.Core.Extraction;
using PowerPosition.Core.Scheduling;
using PowerPosition.Core.Tests.Support;

namespace PowerPosition.Core.Tests.Scheduling;

public sealed class ExtractSchedulerTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2025, 7, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _time = new(Start);
    private readonly Mock<IPowerPositionExtractor> _extractor = new();
    private readonly ConcurrentQueue<DateTimeOffset> _runTimes = new();
    private readonly CancellationTokenSource _stopping = new();

    public ExtractSchedulerTests()
    {
        _extractor.Setup(e => e.RunAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _runTimes.Enqueue(_time.GetUtcNow()))
            .ReturnsAsync(Result);
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    [Fact]
    public async Task RunAsync_runs_an_extract_as_soon_as_it_starts()
    {
        var run = CreateScheduler().RunAsync(_stopping.Token);

        await Eventually.Until(() => _runTimes.Count == 1);

        _runTimes.Single().Should().Be(Start, "no time has passed");
        await StopAsync(run);
    }

    [Fact]
    public async Task RunAsync_runs_an_extract_every_interval()
    {
        var run = await StartAsync();

        await Eventually.AdvanceUntil(_time, () => _runTimes.Count == 4, Step);

        RunsShouldBeAt(TimeSpan.Zero, Interval, 2 * Interval, 3 * Interval);
        await StopAsync(run);
    }

    [Fact]
    public async Task RunAsync_does_not_run_again_before_the_interval_has_elapsed()
    {
        var run = await StartAsync();

        _time.Advance(Interval - TimeSpan.FromSeconds(1));
        await Task.Delay(50);

        _runTimes.Should().HaveCount(1);
        await StopAsync(run);
    }

    [Fact]
    public async Task RunAsync_keeps_to_the_schedule_when_an_extract_fails()
    {
        _extractor.Setup(e => e.RunAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _runTimes.Enqueue(_time.GetUtcNow()))
            .ThrowsAsync(new InvalidOperationException("Trading system unavailable"));
        var run = await StartAsync();

        await Eventually.AdvanceUntil(_time, () => _runTimes.Count == 3, Step);

        RunsShouldBeAt(TimeSpan.Zero, Interval, 2 * Interval);
        await StopAsync(run);
    }

    [Fact]
    public async Task RunAsync_starts_the_next_extract_on_time_while_a_slow_one_is_still_running()
    {
        var slowExtract = new TaskCompletionSource<ExtractResult>();
        _extractor.SetupSequence(e => e.RunAsync(It.IsAny<CancellationToken>()))
            .Returns(() => { _runTimes.Enqueue(_time.GetUtcNow()); return slowExtract.Task; })
            .Returns(() => { _runTimes.Enqueue(_time.GetUtcNow()); return Task.FromResult(Result); })
            .Returns(() => { _runTimes.Enqueue(_time.GetUtcNow()); return Task.FromResult(Result); });
        var run = await StartAsync();

        await Eventually.AdvanceUntil(_time, () => _runTimes.Count == 3, Step);

        slowExtract.Task.IsCompleted.Should().BeFalse();
        RunsShouldBeAt(TimeSpan.Zero, Interval, 2 * Interval);
        slowExtract.SetResult(Result);
        await StopAsync(run);
    }

    [Fact]
    public async Task RunAsync_does_not_drift_when_extracts_take_time()
    {
        // Each extract takes 2 minutes of (fake) time; the schedule must still be start + n * interval.
        _extractor.Setup(e => e.RunAsync(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken ct) =>
            {
                _runTimes.Enqueue(_time.GetUtcNow());
                await Task.Delay(TimeSpan.FromMinutes(2), _time, ct);
                return Result;
            });
        var run = await StartAsync();

        await Eventually.AdvanceUntil(_time, () => _runTimes.Count == 3, Step);

        RunsShouldBeAt(TimeSpan.Zero, Interval, 2 * Interval);
        await StopAsync(run);
    }

    [Theory]
    [InlineData(12, 15)] // paused for more than one interval
    [InlineData(20, 25)] // paused for several intervals
    public async Task RunAsync_after_a_pause_runs_one_extract_and_then_returns_to_the_schedule(int resumeMinute, int nextMinute)
    {
        var run = await StartAsync();

        // One jump: as if the process (or host) was suspended until the resume minute.
        _time.Advance(TimeSpan.FromMinutes(resumeMinute));
        await Eventually.Until(() => _runTimes.Count >= 2);
        await Task.Delay(100);
        _runTimes.Should().HaveCount(2, "missed slots must not be run as a burst of back-to-back extracts");

        await Eventually.AdvanceUntil(_time, () => _runTimes.Count == 3, Step);

        RunsShouldBeAt(TimeSpan.Zero, TimeSpan.FromMinutes(resumeMinute), TimeSpan.FromMinutes(nextMinute));
        await StopAsync(run);
    }

    [Theory]
    [InlineData(5, 5.0, 10, 0)]    // on time
    [InlineData(5, 4.999, 10, 0)]  // timer fired a moment early
    [InlineData(5, 7, 10, 0)]      // late, but the next slot is still ahead
    [InlineData(5, 10, 15, 1)]     // landed exactly on the next slot: it is covered by this run
    [InlineData(5, 12, 15, 1)]
    [InlineData(5, 20, 25, 3)]
    public void NextDue_stays_on_the_grid_and_skips_slots_that_have_already_passed(
        double currentDueMinutes, double elapsedMinutes, double expectedMinutes, long expectedSkipped)
    {
        var next = ExtractScheduler.NextDue(
            TimeSpan.FromMinutes(currentDueMinutes), TimeSpan.FromMinutes(elapsedMinutes), Interval, out var skipped);

        next.Should().Be(TimeSpan.FromMinutes(expectedMinutes));
        skipped.Should().Be(expectedSkipped);
    }

    [Fact]
    public async Task RunAsync_stops_when_cancelled_and_cancels_the_extract_in_progress()
    {
        var extractCancelled = new TaskCompletionSource();
        _extractor.Setup(e => e.RunAsync(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken ct) =>
            {
                _runTimes.Enqueue(_time.GetUtcNow());
                await using var registration = ct.Register(() => extractCancelled.SetResult());
                await Task.Delay(Timeout.Infinite, ct);
                return Result;
            });
        var run = CreateScheduler().RunAsync(_stopping.Token);
        await Eventually.Until(() => _runTimes.Count == 1);

        await _stopping.CancelAsync();

        await run.WaitAsync(TimeSpan.FromSeconds(5));
        extractCancelled.Task.IsCompleted.Should().BeTrue();
        _runTimes.Should().HaveCount(1);
    }

    private static ExtractResult Result =>
        new("PowerPosition_20250701_1000.csv", new DateOnly(2025, 7, 1), Start, 0);

    /// <summary>Starts the scheduler and waits for the start-up extract, before any fake time passes.</summary>
    private async Task<Task> StartAsync()
    {
        var run = CreateScheduler().RunAsync(_stopping.Token);
        await Eventually.Until(() => !_runTimes.IsEmpty);
        return run;
    }

    /// <summary>
    /// Asserts when the extracts ran, relative to the start. Fake time moves in steps while the extract itself
    /// starts on a pool thread, so a run may be observed up to one step late.
    /// </summary>
    private void RunsShouldBeAt(params TimeSpan[] expectedOffsets)
    {
        var offsets = _runTimes.Select(t => t - Start).ToList();
        offsets.Should().HaveCount(expectedOffsets.Length);
        for (var i = 0; i < offsets.Count; i++)
        {
            offsets[i].Should().BeCloseTo(expectedOffsets[i], Step, "extract {0} should run on schedule", i + 1);
        }
    }

    private async Task StopAsync(Task run)
    {
        await _stopping.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private ExtractScheduler CreateScheduler() => new(
        _extractor.Object,
        _time,
        Options.Create(new PowerPositionOptions { OutputDirectory = "unused", IntervalMinutes = (int)Interval.TotalMinutes }),
        NullLogger<ExtractScheduler>.Instance);
}
