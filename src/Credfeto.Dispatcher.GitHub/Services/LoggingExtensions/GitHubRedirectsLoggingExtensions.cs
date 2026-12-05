using System;
using Microsoft.Extensions.Logging;

namespace Credfeto.Dispatcher.GitHub.Services.LoggingExtensions;

internal static partial class GitHubRedirectsLoggingExtensions
{
    [LoggerMessage(
        EventId = 0,
        Level = LogLevel.Information,
        Message = "GitHub redirected {From} to {To}; following the redirect through the API base address"
    )]
    public static partial void LogFollowingRedirect(this ILogger logger, Uri from, Uri to);
}
