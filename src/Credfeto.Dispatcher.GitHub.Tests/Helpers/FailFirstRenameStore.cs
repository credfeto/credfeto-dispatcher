using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;

namespace Credfeto.Dispatcher.GitHub.Tests.Helpers;

// Holds the given repositories and fails the first rename only, so a retry after a failed store write can be seen.
internal sealed class FailFirstRenameStore : IRepositoryRenameStore
{
    private readonly IReadOnlyList<StoredRepository> _stored;

    public FailFirstRenameStore(IReadOnlyList<StoredRepository> stored)
    {
        this._stored = stored;
    }

    public int RenameAttempts { get; private set; }

    public int Renamed { get; private set; }

    public ValueTask<IReadOnlyList<StoredRepository>> GetStoredRepositoriesAsync(CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(this._stored);
    }

    public ValueTask RecordRepositoryIdsAsync(
        IReadOnlyList<RepositoryIdentity> repositories,
        CancellationToken cancellationToken
    )
    {
        return ValueTask.CompletedTask;
    }

    public ValueTask RenameRepositoryAsync(
        string oldName,
        string newName,
        long repositoryId,
        CancellationToken cancellationToken
    )
    {
        ++this.RenameAttempts;

        if (this.RenameAttempts == 1)
        {
            throw new InvalidOperationException("database unavailable");
        }

        ++this.Renamed;

        return ValueTask.CompletedTask;
    }
}
