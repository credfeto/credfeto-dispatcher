using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Interfaces;

namespace Credfeto.Dispatcher.Storage.Valkey;

public sealed class ValkeyETagStore : IETagStore
{
    private readonly ValkeyDispatcherStore _store;

    public ValkeyETagStore(ValkeyDispatcherStore store)
    {
        this._store = store;
    }

    public ValueTask<string?> GetETagAsync(string key, CancellationToken cancellationToken)
    {
        return this._store.ReadAsync(read: state => state.GetETag(key), cancellationToken: cancellationToken);
    }

    public ValueTask SaveETagAsync(string key, string eTag, CancellationToken cancellationToken)
    {
        return this._store.WriteAsync(
            write: state => state.SaveETag(key: key, eTag: eTag),
            cancellationToken: cancellationToken
        );
    }
}
