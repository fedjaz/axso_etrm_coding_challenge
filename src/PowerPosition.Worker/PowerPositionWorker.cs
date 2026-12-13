using PowerPosition.Core.Scheduling;

namespace PowerPosition.Worker;

/// <summary>Hosts the extract schedule: an extract on start-up, then one every configured interval.</summary>
public sealed class PowerPositionWorker(ExtractScheduler scheduler) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => scheduler.RunAsync(stoppingToken);
}
