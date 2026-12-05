using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace QuickMinecraftDownloader.Services;

/// <summary>Serializes pack callbacks and combines the current attempt of every file.</summary>
internal sealed class PackDownloadProgress
{
    private sealed class FileState
    {
        internal long? Size;
        internal long Bytes;
        internal bool Active;
        internal bool Complete;
    }

    private readonly object gate = new();
    private readonly FileState[] files;
    private readonly Action<int, string> reportProgress;
    private readonly Action<DownloadProgressInfo>? reportFileProgress;
    private readonly Stopwatch timer = Stopwatch.StartNew();
    private readonly int endPercent;
    private int completed, active, lastPercent = 40;
    private bool completionReported;
    private long lastReportTime, transferredBytes, lastTransferredBytes;

    internal PackDownloadProgress(IEnumerable<long?> sizes, int endPercent,
        Action<int, string> reportProgress, Action<DownloadProgressInfo>? reportFileProgress)
    {
        files = sizes.Select(size => new FileState { Size = size }).ToArray();
        this.endPercent = endPercent;
        this.reportProgress = reportProgress;
        this.reportFileProgress = reportFileProgress;
    }

    internal void Start(int index)
    {
        lock (gate)
        {
            files[index].Active = true;
            active++;
            Emit(force: true);
        }
    }

    internal void SetSize(int index, long size)
    {
        lock (gate) files[index].Size = size;
    }

    internal void Reset(int index)
    {
        lock (gate)
        {
            files[index].Bytes = 0;
            Emit(force: true);
        }
    }

    internal void Update(int index, long bytes)
    {
        lock (gate)
        {
            var file = files[index];
            bytes = Math.Max(0, file.Size.HasValue ? Math.Min(bytes, file.Size.Value) : bytes);
            transferredBytes += Math.Max(0, bytes - file.Bytes);
            file.Bytes = bytes;
            Emit(force: false);
        }
    }

    internal void Complete(int index, string message)
    {
        lock (gate)
        {
            var file = files[index];
            file.Bytes = file.Size ?? file.Bytes;
            file.Complete = true;
            completed++;
            if (file.Active) { file.Active = false; active--; }
            Emit(force: true, message);
        }
    }

    internal void Stop(int index)
    {
        lock (gate)
        {
            if (!files[index].Active) return;
            files[index].Active = false;
            active--;
            Emit(force: true);
        }
    }

    internal void Message(string message)
    {
        lock (gate) reportProgress(lastPercent, message);
    }

    internal void Finish()
    {
        lock (gate) Emit(force: true);
    }

    // Called only under gate, including both consumer callbacks, which may share mutable state.
    private void Emit(bool force, string? message = null)
    {
        if (completionReported) return;
        long now = timer.ElapsedMilliseconds;
        if (!force && now - lastReportTime < 250) return;
        long bytes = 0, total = 0;
        bool knownTotal = true;
        double fractions = 0;
        foreach (var file in files)
        {
            bytes = checked(bytes + file.Bytes);
            if (file.Size is long size) total = checked(total + size);
            else knownTotal = false;
            // Verification must finish before a file contributes its last percent.
            fractions += file.Complete ? 1 : file.Size is > 0 ? Math.Min(.99, (double)file.Bytes / file.Size.Value) : 0;
        }
        bool complete = completed == files.Length;
        int percent = files.Length == 0 ? endPercent : 40 + (int)(fractions / files.Length * (endPercent - 40));
        lastPercent = Math.Max(lastPercent, complete ? endPercent : Math.Min(endPercent - 1, percent));
        double speed = now > lastReportTime ? (transferredBytes - lastTransferredBytes) * 1000d / (now - lastReportTime) : 0;
        reportProgress(lastPercent, message ?? $"整合包资源：已完成 {completed}/{files.Length}，正在下载 {active} 个文件");
        reportFileProgress?.Invoke(new DownloadProgressInfo("整合包资源", bytes, knownTotal ? total : null,
            speed, completed, files.Length, IsComplete: complete, ActiveFiles: active, IsAggregate: true));
        lastReportTime = now;
        lastTransferredBytes = transferredBytes;
        completionReported = complete;
    }

    /// <summary>Cancel siblings on failure and drain them before returning to staging cleanup.</summary>
    internal static async Task RunAsync<T>(IEnumerable<T> items, int concurrency,
        CancellationToken cancellationToken, Func<T, CancellationToken, Task> action)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ExceptionDispatchInfo? firstError = null;
        try
        {
            await Parallel.ForEachAsync(items, new ParallelOptions
            {
                MaxDegreeOfParallelism = concurrency,
                CancellationToken = stop.Token
            }, async (item, token) =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    await action(item, token);
                }
                catch (Exception ex)
                {
                    if (ex is not OperationCanceledException || !token.IsCancellationRequested)
                        Interlocked.CompareExchange(ref firstError, ExceptionDispatchInfo.Capture(ex), null);
                    stop.Cancel();
                    throw;
                }
            });
        }
        catch
        {
            // ForEachAsync has awaited every worker here; retain the actual failure rather than sibling cancellation.
            firstError?.Throw();
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
    }
}
