using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.Storage.Database.Rows;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using StackExchange.Redis;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

public sealed class ValkeyDispatcherStoreTests : TestBase, IDisposable
{
    private const string REPOSITORY = "owner/repo";
    private const string KEY = "repos/owner/repo/events";

    private readonly FakeValkeyDatabase _database;
    private readonly ValkeyDispatcherStore _store;

    public ValkeyDispatcherStoreTests()
    {
        this._database = new();
        this._store = new(database: this._database, timeProvider: MockDateTimeSources.Past);
    }

    public void Dispose()
    {
        this._store.Dispose();
    }

    [Fact]
    public async Task AnEmptyValkeyLoadsAsAnEmptyStateAsync()
    {
        (IReadOnlyList<string> repos, int pullRequests, int issues) = await this._store.ReadAsync(
            read: static state =>
            {
                (IReadOnlyList<PullRequestStateRow> allPullRequests, IReadOnlyList<IssueStateRow> allIssues) =
                    state.GetAllWorkItems(owner: null, repo: null, user: null);

                return (state.GetActiveRepos(), allPullRequests.Count, allIssues.Count);
            },
            cancellationToken: this.CancellationToken()
        );

        Assert.Empty(repos);
        Assert.Equal(expected: 0, actual: pullRequests);
        Assert.Equal(expected: 0, actual: issues);
    }

    [Fact]
    public async Task AReadWritesNothingAsync()
    {
        await this._store.ReadAsync(
            read: static state => state.GetETag(KEY),
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: 0, actual: this._database.WriteCount);
    }

    [Fact]
    public async Task EachChangingMutationWritesOnceAsync()
    {
        await this._store.WriteAsync(
            write: static state => state.SaveETag(key: KEY, eTag: "\"first\""),
            cancellationToken: this.CancellationToken()
        );
        await this._store.WriteAsync(
            write: static state => state.SaveETag(key: KEY, eTag: "\"second\""),
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: 2, actual: this._database.WriteCount);
    }

    [Fact]
    public async Task AMutationThatChangesNothingWritesNothingAsync()
    {
        await this._store.WriteAsync(
            write: static state => state.SaveETag(key: KEY, eTag: "\"first\""),
            cancellationToken: this.CancellationToken()
        );
        await this._store.WriteAsync(
            write: static state => state.SaveETag(key: KEY, eTag: "\"first\""),
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: 1, actual: this._database.WriteCount);
    }

    [Fact]
    public async Task LinkingAnUnknownIssueWritesNothingAsync()
    {
        await this._store.WriteAsync(
            write: static state => state.LinkIssueToPullRequest(repository: REPOSITORY, id: 2, linkedPrNumber: 7),
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: 0, actual: this._database.WriteCount);
    }

    [Fact]
    public async Task LinkingAnOpenIssueIsStoredAsync()
    {
        await this._store.WriteAsync(
            write: static state => UpsertOpenIssue(state: state, id: 2, assignees: null),
            cancellationToken: this.CancellationToken()
        );
        await this._store.WriteAsync(
            write: static state => state.LinkIssueToPullRequest(repository: REPOSITORY, id: 2, linkedPrNumber: 7),
            cancellationToken: this.CancellationToken()
        );

        using ValkeyDispatcherStore restarted = this.Restart();
        IReadOnlyList<IssueStateRow> issues = await AllIssuesAsync(
            store: restarted,
            cancellationToken: this.CancellationToken()
        );

        IssueStateRow issue = Assert.Single(issues);
        Assert.Equal(expected: 7, actual: issue.LinkedPrNumber);
        Assert.Equal(expected: 2, actual: this._database.WriteCount);
    }

    [Fact]
    public async Task WorkItemsAndAssigneesSurviveARestartAsync()
    {
        await this._store.WriteAsync(
            write: static state =>
            {
                UpsertOpenPullRequest(state: state, id: 1, assignees: ["alice", "bob"], commitAuthors: null);
                UpsertOpenIssue(state: state, id: 2, assignees: ["carol"]);
            },
            cancellationToken: this.CancellationToken()
        );

        (IReadOnlyList<PullRequestStateRow> pullRequestsBefore, IReadOnlyList<IssueStateRow> issuesBefore) =
            await AllWorkItemsAsync(store: this._store, cancellationToken: this.CancellationToken());

        using ValkeyDispatcherStore restarted = this.Restart();
        (IReadOnlyList<PullRequestStateRow> pullRequestsAfter, IReadOnlyList<IssueStateRow> issuesAfter) =
            await AllWorkItemsAsync(store: restarted, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: pullRequestsBefore, actual: pullRequestsAfter);
        Assert.Equal(expected: issuesBefore, actual: issuesAfter);
        Assert.Equal(expected: "alice,bob", actual: Assert.Single(pullRequestsAfter).Assignees);
        Assert.Equal(expected: "carol", actual: Assert.Single(issuesAfter).Assignees);
    }

    [Fact]
    public async Task CommitAuthorsSurviveARestartAsync()
    {
        // An open PR only alice commits to does not hold bob back from an issue in the same
        // repository; if the authors were lost the PR would count as busy for everyone.
        await this._store.WriteAsync(
            write: static state =>
            {
                UpsertOpenPullRequest(state: state, id: 1, assignees: null, commitAuthors: ["alice"]);
                UpsertOpenIssue(state: state, id: 2, assignees: null);
            },
            cancellationToken: this.CancellationToken()
        );

        using ValkeyDispatcherStore restarted = this.Restart();
        IReadOnlyList<IssueRow> issues = await restarted.ReadAsync(
            read: static state => state.GetActiveWorkItems(user: "bob").Issues,
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: 2, actual: Assert.Single(issues).Id);
    }

    [Fact]
    public async Task InactiveReposSurviveARestartAsync()
    {
        await this._store.WriteAsync(
            write: static state =>
            {
                state.SetActiveRepos([REPOSITORY]);
                UpsertOpenPullRequest(state: state, id: 1, assignees: null, commitAuthors: null);
            },
            cancellationToken: this.CancellationToken()
        );
        await this._store.WriteAsync(
            write: static state => state.SetActiveRepos([]),
            cancellationToken: this.CancellationToken()
        );

        using ValkeyDispatcherStore restarted = this.Restart();
        IReadOnlyList<PullRequestRow> pullRequests = await restarted.ReadAsync(
            read: static state => state.GetActiveWorkItems(user: null).PullRequests,
            cancellationToken: this.CancellationToken()
        );

        Assert.Empty(pullRequests);
    }

    [Fact]
    public async Task AFailedWriteIsNotServedFromTheCacheAsync()
    {
        await this._store.WriteAsync(
            write: static state => state.SaveETag(key: KEY, eTag: "\"stored\""),
            cancellationToken: this.CancellationToken()
        );

        this._database.FailNextWrite = true;

        await Assert.ThrowsAsync<RedisException>(async () =>
            await this._store.WriteAsync(
                write: static state => state.SaveETag(key: KEY, eTag: "\"lost\""),
                cancellationToken: this.CancellationToken()
            )
        );

        string? eTag = await this._store.ReadAsync(
            read: static state => state.GetETag(KEY),
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: "\"stored\"", actual: eTag);
    }

    [Fact]
    public async Task AMutationThatThrowsIsNotServedFromTheCacheAsync()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await this._store.WriteAsync(
                write: static state =>
                {
                    state.SaveETag(key: KEY, eTag: "\"partial\"");

                    throw new InvalidOperationException("Mutation failed part way");
                },
                cancellationToken: this.CancellationToken()
            )
        );

        string? eTag = await this._store.ReadAsync(
            read: static state => state.GetETag(KEY),
            cancellationToken: this.CancellationToken()
        );

        Assert.Null(eTag);
        Assert.Equal(expected: 0, actual: this._database.WriteCount);
    }

    private ValkeyDispatcherStore Restart()
    {
        return new(database: this._database, timeProvider: MockDateTimeSources.Past);
    }

    private static ValueTask<(
        IReadOnlyList<PullRequestStateRow> PullRequests,
        IReadOnlyList<IssueStateRow> Issues
    )> AllWorkItemsAsync(ValkeyDispatcherStore store, in CancellationToken cancellationToken)
    {
        return store.ReadAsync(
            read: static state => state.GetAllWorkItems(owner: null, repo: null, user: null),
            cancellationToken: cancellationToken
        );
    }

    private static ValueTask<IReadOnlyList<IssueStateRow>> AllIssuesAsync(
        ValkeyDispatcherStore store,
        in CancellationToken cancellationToken
    )
    {
        return store.ReadAsync(
            read: static state => state.GetAllWorkItems(owner: null, repo: null, user: null).Issues,
            cancellationToken: cancellationToken
        );
    }

    private static void UpsertOpenPullRequest(
        DispatcherState state,
        int id,
        IReadOnlyList<string>? assignees,
        IReadOnlyList<string>? commitAuthors
    )
    {
        state.UpsertPullRequest(
            repository: REPOSITORY,
            id: id,
            status: "Open",
            priority: 0,
            isOnHold: false,
            hasDetail: true,
            commentCount: 3,
            reviewDecision: "APPROVED",
            failedCheckCount: 1,
            failedCheckNames: "build",
            failedCheckSha: "abc123",
            author: "alice",
            isAdopted: false,
            assignees: assignees,
            commitAuthors: commitAuthors
        );
    }

    private static void UpsertOpenIssue(DispatcherState state, int id, IReadOnlyList<string>? assignees)
    {
        state.UpsertIssue(
            repository: REPOSITORY,
            id: id,
            status: "Open",
            priority: 0,
            isOnHold: false,
            linkedPrNumber: null,
            assignees: assignees
        );
    }
}
