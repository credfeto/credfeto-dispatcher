using System;
using System.Net;
using Microsoft.Extensions.Logging;

namespace Credfeto.Dispatcher.GitHub.Services.LoggingExtensions;

internal static partial class RepositoryRenameReconcilerLoggingExtensions
{
    [LoggerMessage(
        EventId = 0,
        Level = LogLevel.Information,
        Message = "Repository {OldName} (id {RepositoryId}) is now {NewName}; moving its stored state to the new name"
    )]
    public static partial void LogRepositoryRenamed(
        this ILogger logger,
        string oldName,
        string newName,
        long repositoryId
    );

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Repository {Repository} returned {StatusCode}; its stored state is left untouched"
    )]
    public static partial void LogRepositoryGoneLeftUntouched(
        this ILogger logger,
        string repository,
        HttpStatusCode statusCode
    );

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Warning,
        Message = "Could not determine the current name of repository {Repository} (status {StatusCode}); will retry"
    )]
    public static partial void LogRepositoryLookupUnresolved(
        this ILogger logger,
        string repository,
        HttpStatusCode? statusCode
    );

    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Error,
        Message = "Looking up the current name of repository {Repository} failed; will retry"
    )]
    public static partial void LogRepositoryLookupFailed(this ILogger logger, string repository, Exception exception);

    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Error,
        Message = "Reconciling renamed repositories failed; will retry on the next scan"
    )]
    public static partial void LogRepositoryReconcileFailed(this ILogger logger, Exception exception);
}
