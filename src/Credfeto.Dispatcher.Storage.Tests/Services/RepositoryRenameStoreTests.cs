using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.Storage.Database.Rows;
using Credfeto.Dispatcher.Storage.Services;
using Credfeto.Dispatcher.Storage.Tests.Fakes;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Services;

public sealed class RepositoryRenameStoreTests : TestBase
{
    private readonly TestDatabaseStub _database;
    private readonly IRepositoryRenameStore _store;

    public RepositoryRenameStoreTests()
    {
        this._database = new TestDatabaseStub();
        this._store = new RepositoryRenameStore(this._database);
    }

    [Fact]
    public async Task GetStoredRepositoriesMapsTheRowsAsync()
    {
        IReadOnlyList<StoredRepositoryRow> rows =
        [
            new(Repository: "owner/known", RepositoryId: 42),
            new(Repository: "owner/unknown", RepositoryId: null),
        ];
        this._database.SetReturn(rows);

        IReadOnlyList<StoredRepository> stored = await this._store.GetStoredRepositoriesAsync(this.CancellationToken());

        Assert.Equal(
            expected: [new StoredRepository("owner/known", 42), new StoredRepository("owner/unknown", null)],
            actual: stored
        );
    }

    [Fact]
    public async Task RecordRepositoryIdsWithNoRepositoriesSkipsTheDatabaseAsync()
    {
        await this._store.RecordRepositoryIdsAsync(repositories: [], cancellationToken: this.CancellationToken());

        Assert.Equal(expected: 0, actual: this._database.VoidExecuteCallCount);
    }

    [Fact]
    public async Task EachWriteCallsTheDatabaseOnceAsync()
    {
        await this._store.RecordRepositoryIdsAsync(
            repositories: [new RepositoryIdentity(Repository: "owner/repo", RepositoryId: 42)],
            cancellationToken: this.CancellationToken()
        );
        await this._store.RenameRepositoryAsync(
            oldName: "owner/old",
            newName: "owner/new",
            repositoryId: 42,
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: 2, actual: this._database.VoidExecuteCallCount);
    }

    [Fact]
    public async Task RecordRepositoryIdsPassesTheIdentityCsvToReposRecordIdsAsync()
    {
        RecordingDatabase database = new();
        RepositoryRenameStore store = new(database);

        await store.RecordRepositoryIdsAsync(
            repositories:
            [
                new RepositoryIdentity(Repository: "owner/a", RepositoryId: 1),
                new RepositoryIdentity(Repository: "owner/b", RepositoryId: 2),
            ],
            cancellationToken: this.CancellationToken()
        );

        RecordingDbCommand command = Assert.Single(database.Commands);
        Assert.Equal(expected: "EXEC Repos_RecordIds @repositories", actual: command.CommandText);
        Assert.Equal(expected: 1, actual: command.ExecuteNonQueryCount);
        Assert.Equal(
            expected: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["@repositories"] = "1:owner/a,2:owner/b",
            },
            actual: command.RecordedParameters.ValuesByName()
        );
    }

    [Fact]
    public async Task RenameRepositoryPassesTheOldNameNewNameAndIdToReposRenameAsync()
    {
        RecordingDatabase database = new();
        RepositoryRenameStore store = new(database);

        await store.RenameRepositoryAsync(
            oldName: "owner/old",
            newName: "owner/new",
            repositoryId: 42,
            cancellationToken: this.CancellationToken()
        );

        RecordingDbCommand command = Assert.Single(database.Commands);
        Assert.Equal(expected: "EXEC Repos_Rename @oldName, @newName, @repositoryId", actual: command.CommandText);
        Assert.Equal(expected: 1, actual: command.ExecuteNonQueryCount);
        Assert.Equal(
            expected: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["@oldName"] = "owner/old",
                ["@newName"] = "owner/new",
                ["@repositoryId"] = 42L,
            },
            actual: command.RecordedParameters.ValuesByName()
        );
    }

    [Fact]
    public void BuildIdentityCsvPairsEachIdWithItsName()
    {
        string csv = RepositoryRenameStore.BuildIdentityCsv([
            new RepositoryIdentity(Repository: "owner/a", RepositoryId: 1),
            new RepositoryIdentity(Repository: "owner/b", RepositoryId: 9_000_000_000),
        ]);

        Assert.Equal(expected: "1:owner/a,9000000000:owner/b", actual: csv);
    }
}
