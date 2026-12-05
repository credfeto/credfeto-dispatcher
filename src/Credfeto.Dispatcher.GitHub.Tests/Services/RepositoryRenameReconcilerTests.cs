using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.GitHub.Services;
using Credfeto.Dispatcher.GitHub.Tests.Helpers;
using FunFair.Test.Common;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests.Services;

public sealed class RepositoryRenameReconcilerTests : TestBase
{
    private const string OLD_NAME = "owner/repo";
    private const string NEW_NAME = "owner/renamed";
    private const long REPOSITORY_ID = 42;

    private const string RENAMED_REPO_JSON = """{"id": 42, "full_name": "owner/renamed"}""";
    private const string CURRENT_REPO_JSON = """{"id": 42, "full_name": "owner/repo"}""";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<RepositoryRenameReconciler> _logger;
    private readonly IRepositoryRenameStore _store;

    public RepositoryRenameReconcilerTests()
    {
        this._httpClientFactory = GetSubstitute<IHttpClientFactory>();
        this._store = GetSubstitute<IRepositoryRenameStore>();
        this._logger = GetSubstitute<ILogger<RepositoryRenameReconciler>>();
        this._logger.MockLoggerIsEnabled();
    }

    private RepositoryRenameReconciler CreateReconciler()
    {
        GitHubRepoHelper helper = new(
            httpClientFactory: this._httpClientFactory,
            logger: this.GetTypedLogger<GitHubRepoHelper>()
        );

        return new(helper: helper, store: this._store, logger: this._logger);
    }

    private SequencedResponseHandler UseResponses(params SequencedResponse[] responses)
    {
        SequencedResponseHandler handler = new(responses);
        this._httpClientFactory.CreateClient("GitHub")
            .Returns(_ => new HttpClient(handler: handler, disposeHandler: false)
            {
                BaseAddress = new Uri("https://api.github.com/"),
            });

        return handler;
    }

    private static SequencedResponse Respond(HttpStatusCode statusCode, string? content = null)
    {
        return new(StatusCode: statusCode, Content: content, ETag: null, LinkUrl: null);
    }

    private void StoreHolds(params StoredRepository[] repositories)
    {
        this._store.GetStoredRepositoriesAsync(Arg.Any<CancellationToken>()).Returns(repositories);
    }

    [Fact]
    public async Task ReconcileAsync_WhenAKnownIdIsDiscoveredUnderANewName_RenamesTheStoredRepositoryAsync()
    {
        this.StoreHolds(new StoredRepository(Repository: OLD_NAME, RepositoryId: REPOSITORY_ID));
        using SequencedResponseHandler handler = this.UseResponses();

        await this.CreateReconciler()
            .ReconcileAsync(
                discovered: [new RepositoryIdentity(Repository: NEW_NAME, RepositoryId: REPOSITORY_ID)],
                cancellationToken: this.CancellationToken()
            );

        await this
            ._store.Received(1)
            .RenameRepositoryAsync(
                oldName: OLD_NAME,
                newName: NEW_NAME,
                repositoryId: REPOSITORY_ID,
                cancellationToken: Arg.Any<CancellationToken>()
            );
        await this
            ._store.Received(1)
            .RecordRepositoryIdsAsync(
                repositories: Arg.Is<IReadOnlyList<RepositoryIdentity>>(r =>
                    r.Count == 1 && r[0].Repository == NEW_NAME && r[0].RepositoryId == REPOSITORY_ID
                ),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        Assert.Empty(handler.RequestUris);
    }

    [Fact]
    public async Task ReconcileAsync_WhenAKnownIdIsDiscoveredUnderTheSameName_DoesNotRenameAsync()
    {
        this.StoreHolds(new StoredRepository(Repository: OLD_NAME, RepositoryId: REPOSITORY_ID));
        using SequencedResponseHandler handler = this.UseResponses();

        await this.CreateReconciler()
            .ReconcileAsync(
                discovered: [new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: REPOSITORY_ID)],
                cancellationToken: this.CancellationToken()
            );

        await this
            ._store.DidNotReceive()
            .RenameRepositoryAsync(
                oldName: Arg.Any<string>(),
                newName: Arg.Any<string>(),
                repositoryId: Arg.Any<long>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        Assert.Empty(handler.RequestUris);
    }

    [Fact]
    public async Task ReconcileAsync_WhenARepositoryWithNoIdWasRenamed_LooksItUpAndRenamesItAsync()
    {
        this.StoreHolds(new StoredRepository(Repository: OLD_NAME, RepositoryId: null));
        using SequencedResponseHandler handler = this.UseResponses(Respond(HttpStatusCode.OK, RENAMED_REPO_JSON));

        await this.CreateReconciler().ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());

        Assert.Equal(expected: [new Uri("https://api.github.com/repos/owner/repo")], actual: handler.RequestUris);
        await this
            ._store.Received(1)
            .RenameRepositoryAsync(
                oldName: OLD_NAME,
                newName: NEW_NAME,
                repositoryId: REPOSITORY_ID,
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ReconcileAsync_WhenARepositoryWithNoIdIsCurrent_RecordsItsIdAndDoesNotLookItUpAgainAsync()
    {
        this.StoreHolds(new StoredRepository(Repository: OLD_NAME, RepositoryId: null));
        using SequencedResponseHandler handler = this.UseResponses(Respond(HttpStatusCode.OK, CURRENT_REPO_JSON));
        RepositoryRenameReconciler reconciler = this.CreateReconciler();

        await reconciler.ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());
        await reconciler.ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());

        Assert.Single(handler.RequestUris);
        await this
            ._store.Received(1)
            .RecordRepositoryIdsAsync(
                repositories: Arg.Is<IReadOnlyList<RepositoryIdentity>>(r =>
                    r.Count == 1 && r[0].Repository == OLD_NAME && r[0].RepositoryId == REPOSITORY_ID
                ),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        await this
            ._store.DidNotReceive()
            .RenameRepositoryAsync(
                oldName: Arg.Any<string>(),
                newName: Arg.Any<string>(),
                repositoryId: Arg.Any<long>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ReconcileAsync_WhenARepositoryWithNoIdIsDiscovered_DoesNotLookItUpAsync()
    {
        this.StoreHolds(new StoredRepository(Repository: OLD_NAME, RepositoryId: null));
        using SequencedResponseHandler handler = this.UseResponses();

        await this.CreateReconciler()
            .ReconcileAsync(
                discovered: [new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: REPOSITORY_ID)],
                cancellationToken: this.CancellationToken()
            );

        Assert.Empty(handler.RequestUris);
        await this
            ._store.Received(1)
            .RecordRepositoryIdsAsync(
                repositories: Arg.Is<IReadOnlyList<RepositoryIdentity>>(r =>
                    r.Count == 1 && r[0].Repository == OLD_NAME && r[0].RepositoryId == REPOSITORY_ID
                ),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task ReconcileAsync_WhenTheRepositoryIsGone_LeavesItUntouchedAndDoesNotAskAgainAsync(
        HttpStatusCode statusCode
    )
    {
        this.StoreHolds(new StoredRepository(Repository: OLD_NAME, RepositoryId: null));
        using SequencedResponseHandler handler = this.UseResponses(Respond(statusCode));
        RepositoryRenameReconciler reconciler = this.CreateReconciler();

        await reconciler.ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());
        await reconciler.ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());

        Assert.Single(handler.RequestUris);
        await this
            ._store.DidNotReceive()
            .RenameRepositoryAsync(
                oldName: Arg.Any<string>(),
                newName: Arg.Any<string>(),
                repositoryId: Arg.Any<long>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        await this
            ._store.DidNotReceive()
            .RecordRepositoryIdsAsync(
                repositories: Arg.Is<IReadOnlyList<RepositoryIdentity>>(r => r.Count != 0),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        Assert.Equal(expected: 1, actual: this._logger.LoggedCount(LogLevel.Warning));
    }

    [Fact]
    public async Task ReconcileAsync_WhenTheLookupFailsTransiently_TriesAgainOnTheNextScanAsync()
    {
        this.StoreHolds(new StoredRepository(Repository: OLD_NAME, RepositoryId: null));
        using SequencedResponseHandler handler = this.UseResponses(
            Respond(HttpStatusCode.InternalServerError),
            Respond(HttpStatusCode.OK, RENAMED_REPO_JSON)
        );
        RepositoryRenameReconciler reconciler = this.CreateReconciler();

        await reconciler.ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());
        await this
            ._store.DidNotReceive()
            .RenameRepositoryAsync(
                oldName: Arg.Any<string>(),
                newName: Arg.Any<string>(),
                repositoryId: Arg.Any<long>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );

        await reconciler.ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());

        Assert.Equal(expected: 2, actual: handler.RequestUris.Count);
        await this
            ._store.Received(1)
            .RenameRepositoryAsync(
                oldName: OLD_NAME,
                newName: NEW_NAME,
                repositoryId: REPOSITORY_ID,
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ReconcileAsync_WhenTheStoreThrows_LogsTheErrorWithoutThrowingAsync()
    {
        InvalidOperationException failure = new("database unavailable");
        this._store.GetStoredRepositoriesAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<StoredRepository>>(_ => throw failure);

        await this.CreateReconciler().ReconcileAsync(discovered: [], cancellationToken: this.CancellationToken());

        Assert.Equal(expected: [failure], actual: this._logger.LoggedErrors());
    }

    [Fact]
    public async Task ReconcileAsync_WhenCancelled_PropagatesTheCancellationAsync()
    {
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();
        this._store.GetStoredRepositoriesAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<StoredRepository>>(_ => throw new OperationCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await this.CreateReconciler().ReconcileAsync(discovered: [], cancellationToken: cts.Token)
        );
    }

    [Fact]
    public async Task ResolveCurrentNameAsync_WhenRenamed_ReturnsTheNewNameAndMovesTheStoredStateAsync()
    {
        using SequencedResponseHandler handler = this.UseResponses(Respond(HttpStatusCode.OK, RENAMED_REPO_JSON));

        string? current = await this.CreateReconciler()
            .ResolveCurrentNameAsync(repository: OLD_NAME, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: NEW_NAME, actual: current);
        await this
            ._store.Received(1)
            .RenameRepositoryAsync(
                oldName: OLD_NAME,
                newName: NEW_NAME,
                repositoryId: REPOSITORY_ID,
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ResolveCurrentNameAsync_WhenTheResponseHasNoId_ReturnsNullAsync()
    {
        using SequencedResponseHandler handler = this.UseResponses(
            Respond(HttpStatusCode.OK, """{"full_name": "owner/renamed"}""")
        );

        string? current = await this.CreateReconciler()
            .ResolveCurrentNameAsync(repository: OLD_NAME, cancellationToken: this.CancellationToken());

        Assert.Null(current);
        await this
            ._store.DidNotReceive()
            .RenameRepositoryAsync(
                oldName: Arg.Any<string>(),
                newName: Arg.Any<string>(),
                repositoryId: Arg.Any<long>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ResolveCurrentNameAsync_WhenTheLookupThrows_LogsAndReturnsNullAsync()
    {
        InvalidOperationException failure = new("network unavailable");
        this._httpClientFactory.CreateClient("GitHub").Returns(_ => throw failure);

        string? current = await this.CreateReconciler()
            .ResolveCurrentNameAsync(repository: OLD_NAME, cancellationToken: this.CancellationToken());

        Assert.Null(current);
        Assert.Equal(expected: [failure], actual: this._logger.LoggedErrors());
    }

    [Fact]
    public async Task ResolveCurrentNameAsync_WhenTheRenameFailsOnce_TriesAgainOnTheNextLookupAsync()
    {
        FailFirstRenameStore store = new([]);
        using SequencedResponseHandler handler = this.UseResponses(
            Respond(HttpStatusCode.OK, RENAMED_REPO_JSON),
            Respond(HttpStatusCode.OK, RENAMED_REPO_JSON)
        );
        GitHubRepoHelper helper = new(
            httpClientFactory: this._httpClientFactory,
            logger: this.GetTypedLogger<GitHubRepoHelper>()
        );
        RepositoryRenameReconciler reconciler = new(helper: helper, store: store, logger: this._logger);

        string? first = await reconciler.ResolveCurrentNameAsync(
            repository: OLD_NAME,
            cancellationToken: this.CancellationToken()
        );
        string? second = await reconciler.ResolveCurrentNameAsync(
            repository: OLD_NAME,
            cancellationToken: this.CancellationToken()
        );

        Assert.Null(first);
        Assert.Equal(expected: NEW_NAME, actual: second);
        Assert.Equal(expected: 2, actual: handler.RequestUris.Count);
        Assert.Equal(expected: 2, actual: store.RenameAttempts);
        Assert.Equal(expected: 1, actual: store.Renamed);
    }
}
