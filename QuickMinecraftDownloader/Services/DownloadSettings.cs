namespace QuickMinecraftDownloader.Services;

public sealed record DownloadSettings
{
    public const int MinimumConcurrency = 1;
    public const int MaximumConcurrency = 512;

    public int ThreadsPerFile { get; init; } = 32;
    public int ConcurrentFiles { get; init; } = 32;

    public DownloadSettings Normalize() => this with
    {
        ThreadsPerFile = Math.Clamp(ThreadsPerFile, MinimumConcurrency, MaximumConcurrency),
        ConcurrentFiles = Math.Clamp(ConcurrentFiles, MinimumConcurrency, MaximumConcurrency)
    };
}
