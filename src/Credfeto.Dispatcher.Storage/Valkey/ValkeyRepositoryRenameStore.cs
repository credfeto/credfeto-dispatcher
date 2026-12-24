using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;

namespace Credfeto.Dispatcher.Storage.Valkey;

public sealed class ValkeyRepositoryRenameStore : IRepositoryRenameStore
{
    private readonly ValkeyDispatcherStore _store;

    public ValkeyRepositoryRenameStore(ValkeyDispatcherStore store)
    {
        this._store = store;
    }

    public ValueTask<IReadOnlyList<StoredRepository>> GetStoredRepositoriesAsync(CancellationToken cancellationToken)
    {
        return this._store.ReadAsync(
            read: static state => state.GetStoredRepositories(),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask RecordRepositoryIdsAsync(
        IReadOnlyList<RepositoryIdentity> repositories,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state => state.RecordRepositoryIds(repositories),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask RenameRepositoryAsync(
        string oldName,
        string newName,
        long repositoryId,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state => state.RenameRepository(oldName: oldName, newName: newName, repositoryId: repositoryId),
            cancellationToken: cancellationToken
        );
    }
}
