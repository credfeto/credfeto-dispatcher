using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

public sealed class ValkeyActiveRepoTrackerTests : TestBase, IDisposable
{
    private readonly FakeValkeyDatabase _database;
    private readonly ValkeyDispatcherStore _store;
    private readonly IActiveRepoTracker _tracker;

    public ValkeyActiveRepoTrackerTests()
    {
        this._database = new();
        this._store = new(database: this._database, timeProvider: MockDateTimeSources.Past);
        this._tracker = new ValkeyActiveRepoTracker(this._store);
    }

    public void Dispose()
    {
        this._store.Dispose();
    }

    [Fact]
    public async Task ActiveReposSurviveARestartAsync()
    {
        await this._tracker.UpdateActiveReposAsync(
            activeRepos: ["owner/one", "owner/two"],
            cancellationToken: this.CancellationToken()
        );
        await this._tracker.UpdateActiveReposAsync(
            activeRepos: ["owner/two"],
            cancellationToken: this.CancellationToken()
        );

        using ValkeyDispatcherStore restarted = new(database: this._database, timeProvider: MockDateTimeSources.Past);
        IReadOnlyList<string> repos = await new ValkeyActiveRepoTracker(restarted).GetActiveReposAsync(
            this.CancellationToken()
        );

        Assert.Equal(expected: ["owner/two"], actual: [.. repos], comparer: StringComparer.Ordinal);
        Assert.Equal(expected: ValkeyCodecs.EncodeFlag(false), actual: this._database.Fields("repos")["owner/one"]);
    }

    [Fact]
    public async Task GetActiveReposAsyncReturnsNothingBeforeAnyUpdateAsync()
    {
        IReadOnlyList<string> repos = await this._tracker.GetActiveReposAsync(this.CancellationToken());

        Assert.Empty(repos);
    }

    [Fact]
    public async Task GetActiveReposAsyncReturnsTheReposLastMarkedActiveAsync()
    {
        await this._tracker.UpdateActiveReposAsync(
            activeRepos: ["owner/one", "owner/two"],
            cancellationToken: this.CancellationToken()
        );

        IReadOnlyList<string> repos = await this._tracker.GetActiveReposAsync(this.CancellationToken());

        Assert.Equal(expected: ["owner/one", "owner/two"], actual: [.. repos], comparer: StringComparer.Ordinal);
    }
}
