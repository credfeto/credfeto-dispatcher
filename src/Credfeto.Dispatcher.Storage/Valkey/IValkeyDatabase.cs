using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Credfeto.Dispatcher.Storage.Valkey;

// The only seam between the stores and Valkey: every store keeps its state in hashes, so this is all
// the stores need. Hash names are given without the configured key prefix; the implementation adds it.
// WriteAsync applies all the changes atomically, which is also where a later standby lease
// (SET key id NX PX) would be checked before anything is written.
public interface IValkeyDatabase
{
    ValueTask<IReadOnlyDictionary<string, string>> HashGetAllAsync(string hash, CancellationToken cancellationToken);

    ValueTask WriteAsync(IReadOnlyList<ValkeyHashChange> changes, CancellationToken cancellationToken);

    ValueTask<bool> IsReachableAsync(CancellationToken cancellationToken);
}
