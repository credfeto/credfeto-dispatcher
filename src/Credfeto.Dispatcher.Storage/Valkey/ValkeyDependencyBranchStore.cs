using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;

namespace Credfeto.Dispatcher.Storage.Valkey;

public sealed class ValkeyDependencyBranchStore : IDependencyBranchStore
{
    private readonly ValkeyDispatcherStore _store;

    public ValkeyDependencyBranchStore(ValkeyDispatcherStore store)
    {
        this._store = store;
    }

    public ValueTask RecordCreatedAsync(
        string repository,
        string branch,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state =>
                state.RecordDependencyBranchCreated(repository: repository, branch: branch, createdAt: createdAt),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask RecordDeletedAsync(
        string repository,
        string branch,
        DateTimeOffset deletedAt,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state =>
                state.RecordDependencyBranchDeleted(repository: repository, branch: branch, deletedAt: deletedAt),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask RecordPullRequestAsync(
        string repository,
        string branch,
        int pullRequestNumber,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state =>
                state.RecordDependencyBranchPullRequest(
                    repository: repository,
                    branch: branch,
                    pullRequestNumber: pullRequestNumber
                ),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask<IReadOnlyList<DependencyBranchRecheck>> GetDueForRecheckAsync(
        int maxCount,
        DateTimeOffset checkedBefore,
        CancellationToken cancellationToken
    )
    {
        return this._store.ReadAsync<IReadOnlyList<DependencyBranchRecheck>>(
            read: state =>
                [
                    .. state
                        .GetDependencyBranchesDueForRecheck(maxCount: maxCount, checkedBefore: checkedBefore)
                        .Select(WorkItemMapping.MapDependencyBranchRecheck),
                ],
            cancellationToken: cancellationToken
        );
    }

    public ValueTask RecordCheckedAsync(
        string repository,
        string branch,
        string? eTag,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state => state.RecordDependencyBranchChecked(repository: repository, branch: branch, eTag: eTag),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask PruneAsync(
        DateTimeOffset settledBefore,
        DateTimeOffset firstSeenBefore,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state =>
                state.PruneDependencyBranches(settledBefore: settledBefore, firstSeenBefore: firstSeenBefore),
            cancellationToken: cancellationToken
        );
    }
}
