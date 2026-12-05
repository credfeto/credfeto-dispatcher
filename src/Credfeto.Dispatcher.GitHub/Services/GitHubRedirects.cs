using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Services.LoggingExtensions;
using Microsoft.Extensions.Logging;

namespace Credfeto.Dispatcher.GitHub.Services;

// GitHub answers a request for a renamed or transferred repository with a redirect to
// api.github.com/repositories/{id}/... Following it automatically would leave the proxy configured as the
// client's BaseAddress (and .NET drops the Authorization header on the way), so the "GitHub" client has
// auto-redirect disabled and the one redirect is followed here, re-resolved against the BaseAddress.
internal static class GitHubRedirects
{
    public static async ValueTask<HttpResponseMessage> GetFollowingRedirectAsync(
        this HttpClient httpClient,
        Uri requestUri,
        string? eTag,
        ILogger logger,
        CancellationToken cancellationToken
    )
    {
        HttpResponseMessage response = await SendGetAsync(
            httpClient: httpClient,
            requestUri: requestUri,
            eTag: eTag,
            cancellationToken: cancellationToken
        );

        if (
            !TryGetRedirectPath(response: response, out string? redirectPath)
            || !IssueDetailFetcher.TryResolveOnBaseAddress(
                baseAddress: httpClient.BaseAddress,
                relativeUrl: redirectPath,
                out Uri? redirectUri
            )
        )
        {
            return response;
        }

        response.Dispose();
        logger.LogFollowingRedirect(from: requestUri, to: redirectUri);

        return await SendGetAsync(
            httpClient: httpClient,
            requestUri: redirectUri,
            eTag: eTag,
            cancellationToken: cancellationToken
        );
    }

    internal static bool TryGetRedirectPath(HttpResponseMessage response, [NotNullWhen(true)] out string? relativeUrl)
    {
        if (!IsRedirect(response.StatusCode) || response.Headers.Location is not { } location)
        {
            relativeUrl = null;

            return false;
        }

        // Only the path and query are kept, so the redirect always resolves on the client's BaseAddress; the
        // leading slash is dropped so a BaseAddress with a path prefix keeps it.
        string path = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        relativeUrl = path.TrimStart('/');

        return relativeUrl.Length != 0;
    }

    private static bool IsRedirect(HttpStatusCode statusCode)
    {
        return statusCode
            is HttpStatusCode.MovedPermanently
                or HttpStatusCode.Found
                or HttpStatusCode.TemporaryRedirect
                or HttpStatusCode.PermanentRedirect;
    }

    private static async ValueTask<HttpResponseMessage> SendGetAsync(
        HttpClient httpClient,
        Uri requestUri,
        string? eTag,
        CancellationToken cancellationToken
    )
    {
        using HttpRequestMessage request = new(method: HttpMethod.Get, requestUri: requestUri);

        ETagHeaderUtility.ApplyIfNoneMatch(request: request, eTag: eTag);

        return await httpClient.SendAsync(request: request, cancellationToken: cancellationToken);
    }
}
