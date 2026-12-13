namespace PowerPosition.Core.Extraction;

public interface IPowerPositionExtractor
{
    /// <summary>
    /// Takes one extract: fetches the trades for the current trading day, aggregates them per hour
    /// and writes the CSV report. Throws if the extract cannot be completed.
    /// </summary>
    Task<ExtractResult> RunAsync(CancellationToken cancellationToken = default);
}
