using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;

namespace PowerPosition.Core.Resilience;

/// <summary>
/// Polly pipeline that guards calls to the trading system (<c>PowerService</c>), which is slow and fails at random:
/// each call is limited to <see cref="PowerPositionOptions.FetchTimeout"/>, and a failed or timed-out call is retried
/// after <see cref="PowerPositionOptions.RetryDelay"/>, up to <see cref="PowerPositionOptions.MaxFetchAttempts"/> calls in all.
/// </summary>
public static class TradingSystemResilience
{
    /// <summary>DI key of the pipeline.</summary>
    public const string PipelineKey = "trading-system";

    public static ResiliencePipeline CreatePipeline(PowerPositionOptions options, TimeProvider timeProvider, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        var builder = new ResiliencePipelineBuilder { Name = PipelineKey, TimeProvider = timeProvider };

        // Outer strategy: retry. Polly needs at least one retry, so a single attempt means no retry strategy.
        if (options.MaxFetchAttempts > 1)
        {
            builder.AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = options.MaxFetchAttempts - 1,
                Delay = options.RetryDelay,
                BackoffType = DelayBackoffType.Constant,
                // Any failure, including a per-call timeout (TimeoutRejectedException), but not a shutdown/cancel.
                ShouldHandle = new PredicateBuilder().Handle<Exception>(ex => ex is not OperationCanceledException),
                OnRetry = args =>
                {
                    logger.LogWarning(
                        args.Outcome.Exception,
                        "Call {Attempt} of {MaxAttempts} to the trading system failed; retrying in {RetryDelay}",
                        args.AttemptNumber + 1, options.MaxFetchAttempts, args.RetryDelay);
                    return default;
                },
            });
        }

        // Inner strategy: a time limit for each call, so one that hangs is abandoned and retried.
        builder.AddTimeout(options.FetchTimeout);

        return builder.Build();
    }
}
