namespace PowerPosition.Core.Tests.Support;

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PowerPositionTests", Guid.NewGuid().ToString("N"));
    }

    /// <summary>Path of the directory; it is not created up front.</summary>
    public string Path { get; }

    public string[] Files() => Directory.Exists(Path) ? Directory.GetFiles(Path) : [];

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
