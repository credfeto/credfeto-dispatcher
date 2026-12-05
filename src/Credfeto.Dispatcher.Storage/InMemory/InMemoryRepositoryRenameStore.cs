using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;

namespace Credfeto.Dispatcher.Storage.InMemory;

public sealed class InMemoryRepositoryRenameStore : IRepositoryRenameStore
{
    private readonly InMemoryDispatcherStore _store;

    public InMemoryRepositoryRenameStore(InMemoryDispatcherStore store)
    {
        this._store = store;
    }

    public ValueTask<IReadOnlyList<StoredRepository>> GetStoredRepositoriesAsync(CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(this._store.GetStoredRepositories());
    }

    public ValueTask RecordRepositoryIdsAsync(
        IReadOnlyList<RepositoryIdentity> repositories,
        CancellationToken cancellationToken
    )
    {
        this._store.RecordRepositoryIds(repositories);

        return ValueTask.CompletedTask;
    }

    public ValueTask RenameRepositoryAsync(
        string oldName,
        string newName,
        long repositoryId,
        CancellationToken cancellationToken
    )
    {
        this._store.RenameRepository(oldName: oldName, newName: newName, repositoryId: repositoryId);

        return ValueTask.CompletedTask;
    }
}
