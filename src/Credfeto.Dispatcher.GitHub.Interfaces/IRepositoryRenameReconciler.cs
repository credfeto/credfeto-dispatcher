using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;

namespace Credfeto.Dispatcher.GitHub.Interfaces;

// Moves stored state to a repository's current name after GitHub renames or transfers it. Both members log and
// swallow failures (other than cancellation), so a failed attempt is simply retried on the next call.
public interface IRepositoryRenameReconciler
{
    // Renames every stored repository whose id now belongs to a different discovered name, records the discovered
    // ids, then asks GitHub for the current name of each stored repository that has no id and was not discovered.
    ValueTask ReconcileAsync(IReadOnlyList<RepositoryIdentity> discovered, CancellationToken cancellationToken);

    // Returns the repository's current name, moving stored state to it when GitHub reports a different one, or
    // null when the current name could not be determined (the stored state is then left untouched).
    ValueTask<string?> ResolveCurrentNameAsync(string repository, CancellationToken cancellationToken);
}
