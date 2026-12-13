using Axpo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerPosition.Core.Aggregation;
using PowerPosition.Core.Calendar;
using PowerPosition.Core.Csv;
using PowerPosition.Core.Extraction;
using PowerPosition.Core.Resilience;
using PowerPosition.Core.Scheduling;

namespace PowerPosition.Core;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the power position extract services, with options bound and validated from
    /// the <see cref="PowerPositionOptions.SectionName"/> configuration section.
    /// </summary>
    public static IServiceCollection AddPowerPosition(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<PowerPositionOptions>()
            .Bind(configuration.GetSection(PowerPositionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(_ => TradingCalendar.CreateLondon());
        services.TryAddSingleton<IPowerService, PowerService>();
        services.TryAddKeyedSingleton(TradingSystemResilience.PipelineKey, (provider, _) =>
            TradingSystemResilience.CreatePipeline(
                provider.GetRequiredService<IOptions<PowerPositionOptions>>().Value,
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<PowerPositionExtractor>>()));
        services.TryAddSingleton<IPositionAggregator, PositionAggregator>();
        services.TryAddSingleton<IPowerPositionCsvWriter, PowerPositionCsvWriter>();
        services.TryAddSingleton<IPowerPositionExtractor, PowerPositionExtractor>();
        services.TryAddSingleton<ExtractScheduler>();

        return services;
    }
}
