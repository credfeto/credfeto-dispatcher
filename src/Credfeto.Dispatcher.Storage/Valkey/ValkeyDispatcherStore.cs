using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Credfeto.Dispatcher.Storage.Valkey;

// Serialises every read and write of the dispatcher state, loading it from Valkey on first use and
// writing each mutation's changed fields back in one transaction before the call returns. This assumes
// one dispatcher instance writes to the Valkey keys; a standby would need to hold a lease before writing.
// When a mutation or its write fails, the cached state is dropped so the next call reloads what Valkey
// actually holds rather than serving changes that were never stored.
public sealed class ValkeyDispatcherStore : IDisposable
{
    private readonly IValkeyDatabase _database;
    private readonly SemaphoreSlim _gate = new(initialCount: 1, maxCount: 1);
    private readonly TimeProvider _timeProvider;
    private DispatcherState? _state;

    public ValkeyDispatcherStore(IValkeyDatabase database, TimeProvider timeProvider)
    {
        this._database = database;
        this._timeProvider = timeProvider;
    }

    public void Dispose()
    {
        this._gate.Dispose();
    }

    public async ValueTask<T> ReadAsync<T>(Func<DispatcherState, T> read, CancellationToken cancellationToken)
    {
        await this._gate.WaitAsync(cancellationToken);

        try
        {
            DispatcherState state = await this.GetStateAsync(cancellationToken);

            return read(state);
        }
        finally
        {
            this._gate.Release();
        }
    }

    public async ValueTask WriteAsync(Action<DispatcherState> write, CancellationToken cancellationToken)
    {
        await this._gate.WaitAsync(cancellationToken);

        try
        {
            DispatcherState state = await this.GetStateAsync(cancellationToken);
            bool stored = false;

            try
            {
                write(state);

                IReadOnlyList<ValkeyHashChange> changes = state.TakeChanges();

                if (changes.Count != 0)
                {
                    await this._database.WriteAsync(changes: changes, cancellationToken: cancellationToken);
                }

                stored = true;
            }
            finally
            {
                if (!stored)
                {
                    this._state = null;
                }
            }
        }
        finally
        {
            this._gate.Release();
        }
    }

    private async ValueTask<DispatcherState> GetStateAsync(CancellationToken cancellationToken)
    {
        if (this._state is not null)
        {
            return this._state;
        }

        DispatcherState state = new(this._timeProvider);

        foreach (ITrackedHash hash in state.Hashes)
        {
            IReadOnlyDictionary<string, string> fields = await this._database.HashGetAllAsync(
                hash: hash.Name,
                cancellationToken: cancellationToken
            );
            hash.Load(fields);
        }

        this._state = state;

        return state;
    }
}
