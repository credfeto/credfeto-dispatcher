using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;

namespace Credfeto.Dispatcher.GitHub.Interfaces;

// Follows a repository across a rename or transfer by its GitHub database id.
public interface IRepositoryRenameStore
{
    // Every repository name with a repository row or a tracked pull request or issue, ordered by name.
    ValueTask<IReadOnlyList<StoredRepository>> GetStoredRepositoriesAsync(CancellationToken cancellationToken);

    // Records the id against repository rows that already exist; never adds a repository row.
    ValueTask RecordRepositoryIdsAsync(
        IReadOnlyList<RepositoryIdentity> repositories,
        CancellationToken cancellationToken
    );

    // Moves everything held under oldName to newName. Where both names hold the same item (or dependency branch),
    // the row with the newer LastUpdated is kept together with its own assignees and commit authors.
    ValueTask RenameRepositoryAsync(
        string oldName,
        string newName,
        long repositoryId,
        CancellationToken cancellationToken
    );
}
