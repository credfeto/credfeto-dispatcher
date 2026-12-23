using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Interfaces;

namespace Credfeto.Dispatcher.Storage.Valkey;

public sealed class ValkeyActiveRepoTracker : IActiveRepoTracker
{
    private readonly ValkeyDispatcherStore _store;

    public ValkeyActiveRepoTracker(ValkeyDispatcherStore store)
    {
        this._store = store;
    }

    public ValueTask<IReadOnlyList<string>> GetActiveReposAsync(CancellationToken cancellationToken)
    {
        return this._store.ReadAsync(
            read: static state => state.GetActiveRepos(),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask UpdateActiveReposAsync(IReadOnlyList<string> activeRepos, CancellationToken cancellationToken)
    {
        return this._store.WriteAsync(
            write: state => state.SetActiveRepos(activeRepos),
            cancellationToken: cancellationToken
        );
    }
}
