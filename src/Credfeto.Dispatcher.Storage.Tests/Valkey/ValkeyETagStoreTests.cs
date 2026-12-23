using System;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

public sealed class ValkeyETagStoreTests : TestBase, IDisposable
{
    private const string KEY = "repos/owner/repo/events";

    private readonly FakeValkeyDatabase _database;
    private readonly IETagStore _eTagStore;
    private readonly ValkeyDispatcherStore _store;

    public ValkeyETagStoreTests()
    {
        this._database = new();
        this._store = new(database: this._database, timeProvider: MockDateTimeSources.Past);
        this._eTagStore = new ValkeyETagStore(this._store);
    }

    public void Dispose()
    {
        this._store.Dispose();
    }

    [Fact]
    public async Task GetETagAsyncReturnsNullForAnUnknownKeyAsync()
    {
        string? eTag = await this._eTagStore.GetETagAsync(key: KEY, cancellationToken: this.CancellationToken());

        Assert.Null(eTag);
    }

    [Fact]
    public async Task GetETagAsyncReturnsTheLastSavedValueAsync()
    {
        await this._eTagStore.SaveETagAsync(key: KEY, eTag: "\"first\"", cancellationToken: this.CancellationToken());
        await this._eTagStore.SaveETagAsync(key: KEY, eTag: "\"second\"", cancellationToken: this.CancellationToken());

        string? eTag = await this._eTagStore.GetETagAsync(key: KEY, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: "\"second\"", actual: eTag);
    }

    [Fact]
    public async Task SaveETagAsyncStoresThePollingPositionInValkeyAsync()
    {
        await this._eTagStore.SaveETagAsync(key: KEY, eTag: "\"first\"", cancellationToken: this.CancellationToken());

        Assert.Equal(expected: "\"first\"", actual: this._database.Fields("polling-states")[KEY]);
    }

    [Fact]
    public async Task APollingPositionSavedBeforeARestartIsReadBackAsync()
    {
        await this._eTagStore.SaveETagAsync(key: KEY, eTag: "\"first\"", cancellationToken: this.CancellationToken());

        using ValkeyDispatcherStore restarted = new(database: this._database, timeProvider: MockDateTimeSources.Past);
        string? eTag = await new ValkeyETagStore(restarted).GetETagAsync(
            key: KEY,
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: "\"first\"", actual: eTag);
    }
}
