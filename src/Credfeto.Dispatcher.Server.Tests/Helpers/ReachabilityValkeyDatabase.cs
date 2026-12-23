using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.Storage.Valkey;

namespace Credfeto.Dispatcher.Server.Tests.Helpers;

internal sealed class ReachabilityValkeyDatabase : IValkeyDatabase
{
    private readonly Func<CancellationToken, Task<bool>> _isReachable;

    public ReachabilityValkeyDatabase(Func<CancellationToken, Task<bool>> isReachable)
    {
        this._isReachable = isReachable;
    }

    public ValueTask<IReadOnlyDictionary<string, string>> HashGetAllAsync(
        string hash,
        CancellationToken cancellationToken
    )
    {
        throw new NotSupportedException();
    }

    public ValueTask WriteAsync(IReadOnlyList<ValkeyHashChange> changes, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public async ValueTask<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        return await this._isReachable(cancellationToken);
    }
}
