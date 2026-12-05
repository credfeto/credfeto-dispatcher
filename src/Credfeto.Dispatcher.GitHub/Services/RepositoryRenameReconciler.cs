using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.GitHub.Models;
using Credfeto.Dispatcher.GitHub.Services.LoggingExtensions;
using Microsoft.Extensions.Logging;

namespace Credfeto.Dispatcher.GitHub.Services;

public sealed class RepositoryRenameReconciler : IRepositoryRenameReconciler
{
    private readonly Lock _gate = new();
    private readonly GitHubRepoHelper _helper;
    private readonly ILogger<RepositoryRenameReconciler> _logger;

    // Names already looked up whose stored state needs nothing more (current, or gone for good), so each is
    // requested from GitHub at most once per process rather than on every scan.
    private readonly HashSet<string> _settled = [with(StringComparer.Ordinal)];
    private readonly IRepositoryRenameStore _store;

    public RepositoryRenameReconciler(
        GitHubRepoHelper helper,
        IRepositoryRenameStore store,
        ILogger<RepositoryRenameReconciler> logger
    )
    {
        this._helper = helper;
        this._store = store;
        this._logger = logger;
    }

    public async ValueTask ReconcileAsync(
        IReadOnlyList<RepositoryIdentity> discovered,
        CancellationToken cancellationToken
    )
    {
        try
        {
            IReadOnlyList<StoredRepository> stored = await this._store.GetStoredRepositoriesAsync(cancellationToken);

            await this.RenameKnownIdsAsync(
                stored: stored,
                discovered: discovered,
                cancellationToken: cancellationToken
            );

            await this._store.RecordRepositoryIdsAsync(repositories: discovered, cancellationToken: cancellationToken);

            await this.ResolveUnknownIdsAsync(
                stored: stored,
                discovered: discovered,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception exception)
            when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            this._logger.LogRepositoryReconcileFailed(exception: exception);
        }
    }

    public async ValueTask<string?> ResolveCurrentNameAsync(string repository, CancellationToken cancellationToken)
    {
        try
        {
            return await this.LookUpCurrentNameAsync(repository: repository, cancellationToken: cancellationToken);
        }
        catch (Exception exception)
            when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            this._logger.LogRepositoryLookupFailed(repository: repository, exception: exception);

            return null;
        }
    }

    private async ValueTask RenameKnownIdsAsync(
        IReadOnlyList<StoredRepository> stored,
        IReadOnlyList<RepositoryIdentity> discovered,
        CancellationToken cancellationToken
    )
    {
        Dictionary<long, string> currentNames = discovered
            .DistinctBy(static d => d.RepositoryId)
            .ToDictionary(keySelector: static d => d.RepositoryId, elementSelector: static d => d.Repository);

        foreach (StoredRepository repository in stored)
        {
            if (
                repository.RepositoryId is not { } repositoryId
                || !currentNames.TryGetValue(key: repositoryId, value: out string? currentName)
                || string.Equals(a: repository.Repository, b: currentName, comparisonType: StringComparison.Ordinal)
            )
            {
                continue;
            }

            await this.RenameAsync(
                oldName: repository.Repository,
                newName: currentName,
                repositoryId: repositoryId,
                cancellationToken: cancellationToken
            );
        }
    }

    private async ValueTask ResolveUnknownIdsAsync(
        IReadOnlyList<StoredRepository> stored,
        IReadOnlyList<RepositoryIdentity> discovered,
        CancellationToken cancellationToken
    )
    {
        HashSet<string> discoveredNames =
        [
            with(StringComparer.Ordinal),
            .. discovered.Select(static d => d.Repository),
        ];

        IEnumerable<string> unresolved = stored
            .Where(repository => repository.RepositoryId is null && !discoveredNames.Contains(repository.Repository))
            .Select(static repository => repository.Repository)
            .Where(repository => !this.IsSettled(repository));

        foreach (string repository in unresolved)
        {
            await this.ResolveCurrentNameAsync(repository: repository, cancellationToken: cancellationToken);
        }
    }

    private bool IsSettled(string repository)
    {
        lock (this._gate)
        {
            return this._settled.Contains(repository);
        }
    }

    private void Settle(string repository)
    {
        lock (this._gate)
        {
            this._settled.Add(repository);
        }
    }

    private async ValueTask<string?> LookUpCurrentNameAsync(string repository, CancellationToken cancellationToken)
    {
        ETagResult<ApiUserRepo> result = await this._helper.GetWithETagAsync(
            url: "repos/" + repository,
            jsonTypeInfo: NotificationSerializerContext.Default.ApiUserRepo,
            eTag: null,
            cancellationToken: cancellationToken
        );

        if (result.FailureStatus is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            // Never deleted: the repository may only be hidden from this token, and its items can still be closed
            // out by hand.
            this.Settle(repository);
            this._logger.LogRepositoryGoneLeftUntouched(repository: repository, statusCode: result.FailureStatus.Value);

            return null;
        }

        if (result.Item is not { Id: not 0 } current)
        {
            this._logger.LogRepositoryLookupUnresolved(repository: repository, statusCode: result.FailureStatus);

            return null;
        }

        if (string.Equals(a: repository, b: current.FullName, comparisonType: StringComparison.Ordinal))
        {
            await this._store.RecordRepositoryIdsAsync(
                repositories: [new(Repository: repository, RepositoryId: current.Id)],
                cancellationToken: cancellationToken
            );
        }
        else
        {
            await this.RenameAsync(
                oldName: repository,
                newName: current.FullName,
                repositoryId: current.Id,
                cancellationToken: cancellationToken
            );
        }

        this.Settle(repository);

        return current.FullName;
    }

    private ValueTask RenameAsync(
        string oldName,
        string newName,
        long repositoryId,
        in CancellationToken cancellationToken
    )
    {
        this._logger.LogRepositoryRenamed(oldName: oldName, newName: newName, repositoryId: repositoryId);

        return this._store.RenameRepositoryAsync(
            oldName: oldName,
            newName: newName,
            repositoryId: repositoryId,
            cancellationToken: cancellationToken
        );
    }
}
