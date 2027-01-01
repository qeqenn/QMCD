using System.Net.Http;

namespace QuickMinecraftDownloader.Services;

/// <summary>Bound the wait for headers without limiting an active response stream.</summary>
internal sealed class HttpResponseTimeoutHandler(HttpMessageHandler inner, TimeSpan timeout) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var responseTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        responseTimeout.CancelAfter(timeout);
        return await base.SendAsync(request, responseTimeout.Token).ConfigureAwait(false);
    }
}
