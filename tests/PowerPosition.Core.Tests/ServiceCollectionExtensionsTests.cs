using Axpo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PowerPosition.Core.Calendar;
using PowerPosition.Core.Extraction;
using PowerPosition.Core.Scheduling;

namespace PowerPosition.Core.Tests;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddPowerPosition_registers_everything_the_hosts_need()
    {
        using var provider = BuildProvider(new() { ["PowerPosition:OutputDirectory"] = "reports" });

        provider.GetRequiredService<IPowerPositionExtractor>().Should().BeOfType<PowerPositionExtractor>();
        provider.GetRequiredService<ExtractScheduler>().Should().NotBeNull();
        provider.GetRequiredService<IPowerService>().Should().BeOfType<PowerService>();
        provider.GetRequiredService<TradingCalendar>().TimeZone.BaseUtcOffset.Should().Be(TimeSpan.Zero);
        provider.GetRequiredService<TimeProvider>().Should().BeSameAs(TimeProvider.System);
    }

    [Fact]
    public void AddPowerPosition_binds_the_PowerPosition_section()
    {
        using var provider = BuildProvider(new()
        {
            ["PowerPosition:OutputDirectory"] = "reports",
            ["PowerPosition:IntervalMinutes"] = "15",
            ["PowerPosition:MaxFetchAttempts"] = "4",
            ["PowerPosition:RetryDelay"] = "00:00:30",
            ["PowerPosition:FetchTimeout"] = "00:01:00",
        });

        var options = provider.GetRequiredService<IOptions<PowerPositionOptions>>().Value;

        options.OutputDirectory.Should().Be("reports");
        options.IntervalMinutes.Should().Be(15);
        options.MaxFetchAttempts.Should().Be(4);
        options.RetryDelay.Should().Be(TimeSpan.FromSeconds(30));
        options.FetchTimeout.Should().Be(TimeSpan.FromMinutes(1));
    }

    [Theory]
    [InlineData(null, "5", "OutputDirectory")]
    [InlineData("", "5", "OutputDirectory")]
    [InlineData("reports", "0", "IntervalMinutes")]
    [InlineData("reports", "-1", "IntervalMinutes")]
    public void AddPowerPosition_rejects_invalid_settings(string? outputDirectory, string interval, string invalidSetting)
    {
        using var provider = BuildProvider(new()
        {
            ["PowerPosition:OutputDirectory"] = outputDirectory,
            ["PowerPosition:IntervalMinutes"] = interval,
        });

        var act = () => provider.GetRequiredService<IOptions<PowerPositionOptions>>().Value;

        act.Should().Throw<OptionsValidationException>().WithMessage($"*{invalidSetting}*");
    }

    [Fact]
    public void AddPowerPosition_keeps_services_registered_beforehand()
    {
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var services = new ServiceCollection().AddSingleton<TimeProvider>(time);

        services.AddPowerPosition(new ConfigurationBuilder().Build());

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<TimeProvider>().Should().BeSameAs(time);
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection()
            .AddLogging()
            .AddPowerPosition(configuration)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
