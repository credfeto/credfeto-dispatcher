using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Database;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.Storage.Database;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.Services;

public sealed class RepositoryRenameStore : IRepositoryRenameStore
{
    private readonly IDatabase _database;

    public RepositoryRenameStore(IDatabase database)
    {
        this._database = database;
    }

    public async ValueTask<IReadOnlyList<StoredRepository>> GetStoredRepositoriesAsync(
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<StoredRepositoryRow> rows = await this._database.ExecuteAsync(
            action: DispatcherDatabase.Repos_GetStoredAsync,
            cancellationToken: cancellationToken
        );

        return
        [
            .. rows.Select(static r => new StoredRepository(Repository: r.Repository, RepositoryId: r.RepositoryId)),
        ];
    }

    public ValueTask RecordRepositoryIdsAsync(
        IReadOnlyList<RepositoryIdentity> repositories,
        CancellationToken cancellationToken
    )
    {
        if (repositories.Count == 0)
        {
            return ValueTask.CompletedTask;
        }

        string entries = BuildIdentityCsv(repositories);

        return this._database.ExecuteAsync(
            action: (c, ct) =>
                DispatcherDatabase.Repos_RecordIdsAsync(connection: c, repositories: entries, cancellationToken: ct),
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
        return this._database.ExecuteAsync(
            action: (c, ct) =>
                DispatcherDatabase.Repos_RenameAsync(
                    connection: c,
                    oldName: oldName,
                    newName: newName,
                    repositoryId: repositoryId,
                    cancellationToken: ct
                ),
            cancellationToken: cancellationToken
        );
    }

    internal static string BuildIdentityCsv(IReadOnlyList<RepositoryIdentity> repositories)
    {
        return string.Join(
            separator: ',',
            repositories.Select(static r =>
                string.Concat(r.RepositoryId.ToString(CultureInfo.InvariantCulture), ":", r.Repository)
            )
        );
    }
}
