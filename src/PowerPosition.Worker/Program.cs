using PowerPosition.Core;
using PowerPosition.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Short command-line switches on top of the standard "--PowerPosition:OutputDirectory=..." form, e.g.
//   PowerPosition.Worker --output C:\Reports --interval 5
builder.Configuration.AddCommandLine(args, new Dictionary<string, string>
{
    ["--output"] = $"{PowerPositionOptions.SectionName}:{nameof(PowerPositionOptions.OutputDirectory)}",
    ["-o"] = $"{PowerPositionOptions.SectionName}:{nameof(PowerPositionOptions.OutputDirectory)}",
    ["--interval"] = $"{PowerPositionOptions.SectionName}:{nameof(PowerPositionOptions.IntervalMinutes)}",
    ["-i"] = $"{PowerPositionOptions.SectionName}:{nameof(PowerPositionOptions.IntervalMinutes)}",
});

builder.Services.AddPowerPosition(builder.Configuration);
builder.Services.AddHostedService<PowerPositionWorker>();

var host = builder.Build();
host.Run();
