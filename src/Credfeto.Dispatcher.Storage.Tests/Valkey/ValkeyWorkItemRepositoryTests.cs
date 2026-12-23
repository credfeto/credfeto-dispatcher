using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.Storage.Services;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

public sealed class ValkeyWorkItemRepositoryTests : TestBase, IDisposable
{
    private const string REPOSITORY = "owner/repo";
    private const string OTHER_REPOSITORY = "other/repo";
    private const string DETAILED_REPOSITORY = "credfeto/credfeto-dispatcher";

    private readonly FakeValkeyDatabase _database;
    private readonly FeedFreshnessStore _feedFreshnessStore;
    private readonly ValkeyWorkItemRepository _repository;
    private readonly ValkeyDispatcherStore _store;

    public ValkeyWorkItemRepositoryTests()
    {
        this._database = new();
        this._store = new(database: this._database, timeProvider: MockDateTimeSources.Past);
        (this._feedFreshnessStore, this._repository) = CreateRepository(this._store);
    }

    public void Dispose()
    {
        this._store.Dispose();
    }

    private static (FeedFreshnessStore FeedFreshnessStore, ValkeyWorkItemRepository Repository) CreateRepository(
        ValkeyDispatcherStore store
    )
    {
        FeedFreshnessStore feedFreshnessStore = new(new ValkeyETagStore(store));

        return (
            feedFreshnessStore,
            new ValkeyWorkItemRepository(
                store: store,
                feedFreshnessStore: feedFreshnessStore,
                timeProvider: MockDateTimeSources.Past
            )
        );
    }

    [Fact]
    public async Task PrioritiesAreStillAvailableAfterARestartAsync()
    {
        await this.UpsertPrAsync("owner/pr", 1);
        await this.UpsertIssueAsync("owner/issue", 2, WorkPriority.HIGH);

        using ValkeyDispatcherStore restarted = new(database: this._database, timeProvider: MockDateTimeSources.Past);
        (_, ValkeyWorkItemRepository repository) = CreateRepository(restarted);

        PrioritiesResponse response = await repository.GetPrioritisedWorkItemsAsync(
            owners: [],
            maxIssues: 0,
            boostedRepos: [],
            user: null,
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(
            expected: ["owner/pr#1", "owner/issue#2"],
            actual: [.. response.Priorities.Select(static p => $"{p.Repository}#{p.Id}")],
            comparer: StringComparer.Ordinal
        );
    }

    [Fact]
    public async Task GetDatabaseStateAsyncReturnsStoredItemsAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);
        await this.UpsertOpenIssueAsync(repository: REPOSITORY, id: 20);

        DbStateResponse response = await this._repository.GetDatabaseStateAsync(
            owner: null,
            repo: null,
            user: null,
            orphanedBranchAge: TimeSpan.FromHours(6),
            cancellationToken: this.CancellationToken()
        );

        PullRequestState pullRequest = Assert.Single(response.PullRequests);
        Assert.Equal(expected: 10, actual: pullRequest.Number);
        Assert.Equal(expected: REPOSITORY, actual: pullRequest.Repository);

        IssueState issue = Assert.Single(response.Issues);
        Assert.Equal(expected: 20, actual: issue.Number);
    }

    [Fact]
    public async Task GetPrioritisedWorkItemsAsyncReturnsActiveItemsAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);

        PrioritiesResponse response = await this._repository.GetPrioritisedWorkItemsAsync(
            owners: ["owner"],
            maxIssues: 10,
            boostedRepos: [],
            user: null,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotEmpty(response.Priorities);
    }

    [Fact]
    public async Task GetPrioritisedWorkItemsAsyncReportsLagFromTheLastCompleteSyncAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);
        DateTimeOffset lastSync = MockDateTimeSources.Past.GetUtcNow().AddSeconds(-75);
        await this._feedFreshnessStore.RecordSyncAsync(syncedAt: lastSync, cancellationToken: this.CancellationToken());

        PrioritiesResponse response = await this.GetPrioritisedForOwnerAsync();

        Assert.Equal(expected: lastSync, actual: response.AsOf);
        Assert.Equal(expected: 75, actual: response.LagSeconds);
    }

    [Fact]
    public async Task GetPrioritisedWorkItemsAsyncNeverReportsASyncInTheFutureAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);
        DateTimeOffset now = MockDateTimeSources.Past.GetUtcNow();
        await this._feedFreshnessStore.RecordSyncAsync(
            syncedAt: now.AddMinutes(5),
            cancellationToken: this.CancellationToken()
        );

        PrioritiesResponse response = await this.GetPrioritisedForOwnerAsync();

        Assert.Equal(expected: now, actual: response.AsOf);
        Assert.Equal(expected: 0, actual: response.LagSeconds);
    }

    private Task<PrioritiesResponse> GetPrioritisedForOwnerAsync()
    {
        return this._repository.GetPrioritisedWorkItemsAsync(
            owners: ["owner"],
            maxIssues: 10,
            boostedRepos: [],
            user: null,
            cancellationToken: this.CancellationToken()
        );
    }

    [Fact]
    public async Task WithNoConfigOwnersAreOrderedAlphabeticallyAsync()
    {
        await this.UpsertPrAsync("zz-owner/repo", 1);
        await this.UpsertPrAsync("aa-owner/repo", 2);

        Assert.Equal(expected: ["aa-owner/repo", "zz-owner/repo"], actual: await this.GetRepositoriesAsync(owners: []));
    }

    [Fact]
    public async Task WithOwnersConfiguredOwnersAreOrderedByConfigAsync()
    {
        await this.UpsertPrAsync("aa-owner/repo", 1);
        await this.UpsertPrAsync("zz-owner/repo", 2);

        Assert.Equal(
            expected: ["zz-owner/repo", "aa-owner/repo"],
            actual: await this.GetRepositoriesAsync(owners: ["zz-owner", "aa-owner"])
        );
    }

    [Fact]
    public async Task PullRequestsAppearBeforeIssuesAsync()
    {
        await this.UpsertIssueAsync("aa/repo", 1, WorkPriority.MEDIUM);
        await this.UpsertPrAsync("zz/repo", 2);

        Assert.Equal(expected: ["zz/repo", "aa/repo"], actual: await this.GetRepositoriesAsync(owners: []));
    }

    [Fact]
    public async Task OnlyTheHighestPriorityIssuePerRepoIsReturnedAsync()
    {
        await this.UpsertIssueAsync("owner/repo", 1, WorkPriority.LOW);
        await this.UpsertIssueAsync("owner/repo", 2, WorkPriority.HIGH);
        await this.UpsertIssueAsync("owner/repo", 3, WorkPriority.MEDIUM);

        PrioritiesResponse response = await this.GetAsync(owners: []);

        Assert.Equal(expected: 2, actual: Assert.Single(response.Priorities).Id);
    }

    [Fact]
    public async Task EachRepoContributesAtMostOneIssueAsync()
    {
        await this.UpsertIssueAsync("owner/a", 1, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("owner/a", 2, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("owner/b", 3, WorkPriority.MEDIUM);

        PrioritiesResponse response = await this.GetAsync(owners: []);

        Assert.Equal(expected: 2, actual: response.Priorities.Count);
    }

    [Fact]
    public async Task MaxIssuesCapAppliesPerOwnerAndKeepsPullRequestsAsync()
    {
        await this.UpsertPrAsync("a/pr1", 1);
        await this.UpsertPrAsync("a/pr2", 2);
        await this.UpsertIssueAsync("a/r1", 3, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("a/r2", 4, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("b/r1", 5, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("b/r2", 6, WorkPriority.MEDIUM);

        PrioritiesResponse response = await this.GetAsync(owners: [], maxIssues: 1);

        Assert.Equal(
            expected: 2,
            actual: response.Priorities.Count(static p => StringComparer.Ordinal.Equals(p.ItemType, "PullRequest"))
        );
        Assert.Equal(
            expected: 2,
            actual: response.Priorities.Count(static p => StringComparer.Ordinal.Equals(p.ItemType, "Issue"))
        );
    }

    [Fact]
    public async Task MaxIssuesCapGroupsOwnersCaseInsensitivelyAsync()
    {
        await this.UpsertIssueAsync("Owner/r1", 1, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("owner/r2", 2, WorkPriority.MEDIUM);

        PrioritiesResponse response = await this.GetAsync(owners: [], maxIssues: 1);

        Assert.Single(response.Priorities);
    }

    [Fact]
    public async Task UrgentIssuesBypassTheCapAsync()
    {
        await this.UpsertIssueAsync("a/r1", 1, WorkPriority.URGENT);
        await this.UpsertIssueAsync("a/r2", 2, WorkPriority.URGENT);
        await this.UpsertIssueAsync("a/r3", 3, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("a/r4", 4, WorkPriority.MEDIUM);

        PrioritiesResponse response = await this.GetAsync(owners: [], maxIssues: 1);

        Assert.Equal(expected: 3, actual: response.Priorities.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ZeroOrLessMaxIssuesIsNoCapAsync(int maxIssues)
    {
        await this.UpsertIssueAsync("a/r1", 1, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("a/r2", 2, WorkPriority.MEDIUM);
        await this.UpsertIssueAsync("b/r3", 3, WorkPriority.MEDIUM);

        PrioritiesResponse response = await this.GetAsync(owners: [], maxIssues: maxIssues);

        Assert.Equal(expected: 3, actual: response.Priorities.Count);
    }

    [Fact]
    public async Task IssueLinkedPullRequestIsPopulatedAsync()
    {
        await this._store.WriteAsync(
            write: static state =>
                state.UpsertIssue(
                    repository: REPOSITORY,
                    id: 5,
                    status: "Open",
                    priority: 1,
                    isOnHold: false,
                    linkedPrNumber: 42,
                    assignees: null
                ),
            cancellationToken: this.CancellationToken()
        );

        PrioritiesResponse response = await this.GetAsync(owners: []);

        Assert.Equal(expected: 42, actual: Assert.Single(Assert.Single(response.Priorities).LinkedPrNumbers));
    }

    [Fact]
    public async Task BoostedRepoRisesToFrontOfItsBandAsync()
    {
        await this.UpsertPrAsync("aa/plain", 1);
        await this.UpsertPrAsync("zz/boosted", 2);

        Assert.Equal(
            expected: ["zz/boosted", "aa/plain"],
            actual: await this.GetRepositoriesAsync(owners: [], boostedRepos: ["zz/boosted"])
        );
    }

    [Fact]
    public async Task BoostedRepoNeverRisesAboveUrgentAsync()
    {
        await this.UpsertIssueAsync("aa/urgent", 1, WorkPriority.URGENT);
        await this.UpsertIssueAsync("zz/boosted", 2, WorkPriority.MEDIUM);

        Assert.Equal(
            expected: ["aa/urgent", "zz/boosted"],
            actual: await this.GetRepositoriesAsync(owners: [], boostedRepos: ["zz/boosted"])
        );
    }

    [Fact]
    public async Task MultipleBoostedReposPreserveConfigOrderAsync()
    {
        await this.UpsertPrAsync("aa/one", 1);
        await this.UpsertPrAsync("bb/two", 2);
        await this.UpsertPrAsync("cc/three", 3);

        Assert.Equal(
            expected: ["cc/three", "aa/one", "bb/two"],
            actual: await this.GetRepositoriesAsync(owners: [], boostedRepos: ["cc/three", "aa/one"])
        );
    }

    [Fact]
    public async Task BandingIsGlobalAcrossOwnersAsync()
    {
        await this.UpsertPrAsync("zz-owner/repo", 1);
        await this.UpsertIssueAsync("aa-owner/repo", 2, WorkPriority.URGENT);

        Assert.Equal(expected: ["zz-owner/repo", "aa-owner/repo"], actual: await this.GetRepositoriesAsync(owners: []));
    }

    [Fact]
    public async Task EmptyStoreReturnsEmptyListAsync()
    {
        PrioritiesResponse response = await this.GetAsync(owners: []);

        Assert.Empty(response.Priorities);
    }

    [Fact]
    public async Task CloseStaleItemsForRepoAsyncClosesInactiveItemsAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 11);
        await this.UpsertOpenIssueAsync(repository: REPOSITORY, id: 20);
        await this.UpsertOpenIssueAsync(repository: REPOSITORY, id: 21);

        await this._repository.CloseStaleItemsForRepoAsync(
            repository: REPOSITORY,
            activePullRequestNumbers: [10],
            activeIssueNumbers: [20],
            cancellationToken: this.CancellationToken()
        );

        DbStateResponse response = await this.GetAllStateAsync();

        Assert.Equal(
            expected: ["10:Open", "11:Closed"],
            actual: [.. response.PullRequests.Select(static pr => $"{pr.Number}:{pr.Status}")],
            comparer: StringComparer.Ordinal
        );
        Assert.Equal(
            expected: ["20:Open", "21:Closed"],
            actual: [.. response.Issues.Select(static issue => $"{issue.Number}:{issue.Status}")],
            comparer: StringComparer.Ordinal
        );
    }

    [Fact]
    public async Task CloseStaleItemsForRepoAsyncWithNoActiveItemsClosesEverythingInTheRepoAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);
        await this.UpsertOpenIssueAsync(repository: REPOSITORY, id: 20);

        await this._repository.CloseStaleItemsForRepoAsync(
            repository: REPOSITORY,
            activePullRequestNumbers: [],
            activeIssueNumbers: [],
            cancellationToken: this.CancellationToken()
        );

        DbStateResponse response = await this.GetAllStateAsync();

        Assert.Equal(expected: "Closed", actual: Assert.Single(response.PullRequests).Status);
        Assert.Equal(expected: "Closed", actual: Assert.Single(response.Issues).Status);
    }

    [Fact]
    public async Task RemoveItemsForRepositoriesAsyncRemovesOnlyNamedRepositoriesAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);
        await this.UpsertOpenPullRequestAsync(repository: OTHER_REPOSITORY, id: 11);
        await this.UpsertOpenIssueAsync(repository: REPOSITORY, id: 20);
        await this.UpsertOpenIssueAsync(repository: OTHER_REPOSITORY, id: 21);

        await this._repository.RemoveItemsForRepositoriesAsync(
            repositories: [REPOSITORY],
            cancellationToken: this.CancellationToken()
        );

        DbStateResponse response = await this.GetAllStateAsync();

        Assert.Equal(expected: OTHER_REPOSITORY, actual: Assert.Single(response.PullRequests).Repository);
        Assert.Equal(expected: OTHER_REPOSITORY, actual: Assert.Single(response.Issues).Repository);
    }

    [Theory]
    [InlineData("Approved", ReviewDecisionState.APPROVED)]
    [InlineData("ChangesRequested", ReviewDecisionState.CHANGES_REQUESTED)]
    [InlineData("changesrequested", ReviewDecisionState.CHANGES_REQUESTED)]
    [InlineData("Commented", ReviewDecisionState.NOT_REVIEWED)]
    [InlineData(null, ReviewDecisionState.NOT_REVIEWED)]
    public async Task PrioritisedPullRequestsMapTheirReviewDecisionAsync(
        string? reviewDecision,
        ReviewDecisionState expected
    )
    {
        await this.UpsertDetailedPullRequestAsync(reviewDecision: reviewDecision, failedCheckNames: null);

        WorkItem item = Assert.Single((await this.GetAsync(owners: [])).Priorities);

        Assert.Equal(expected: "PullRequest", actual: item.ItemType);
        Assert.Equal(expected: expected, actual: item.ReviewDecision);
        Assert.Empty(item.LinkedPrNumbers);
    }

    [Fact]
    public async Task PrioritisedIssuesHaveNoReviewDecisionAsync()
    {
        await this.UpsertOpenIssueAsync(repository: REPOSITORY, id: 5);

        WorkItem item = Assert.Single((await this.GetAsync(owners: [])).Priorities);

        Assert.Equal(expected: "Issue", actual: item.ItemType);
        Assert.Equal(expected: ReviewDecisionState.NOT_APPLICABLE, actual: item.ReviewDecision);
        Assert.Empty(item.LinkedPrNumbers);
    }

    [Fact]
    public async Task DatabaseStateMapsPullRequestDetailAsync()
    {
        await this.UpsertDetailedPullRequestAsync(reviewDecision: "Approved", failedCheckNames: "build,lint");

        PullRequestState pr = Assert.Single((await this.GetAllStateAsync()).PullRequests);

        Assert.Equal(expected: "credfeto", actual: pr.Owner);
        Assert.Equal(expected: "credfeto-dispatcher", actual: pr.Repo);
        Assert.Equal(expected: DETAILED_REPOSITORY, actual: pr.Repository);
        Assert.Equal(expected: 42, actual: pr.Number);
        Assert.Equal(expected: WorkPriority.HIGH, actual: pr.Priority);
        Assert.Equal(expected: ReviewDecisionState.APPROVED, actual: pr.ReviewDecision);
        Assert.Equal(expected: ["alice", "bob"], actual: pr.Assignees);
        Assert.Equal(expected: ["build", "lint"], actual: pr.FailedCheckNames);
        Assert.Equal(expected: 2, actual: pr.FailedCheckCount);
        Assert.Equal(expected: "abc123", actual: pr.FailedCheckSha);
        Assert.Equal(expected: 3, actual: pr.CommentCount);
        Assert.Equal(expected: "author", actual: pr.Author);
        Assert.True(pr.IsAdopted, userMessage: "Adopted flag should be copied");
    }

    [Theory]
    [InlineData("[\"build\",\"test (a, b)\"]", "build", "test (a, b)")]
    [InlineData("build,test", "build", "test")]
    [InlineData("[lint],test", "[lint]", "test")]
    public async Task DatabaseStateParsesStoredFailedCheckNamesAsync(
        string stored,
        string expectedFirst,
        string expectedSecond
    )
    {
        await this.UpsertDetailedPullRequestAsync(reviewDecision: null, failedCheckNames: stored);

        PullRequestState pr = Assert.Single((await this.GetAllStateAsync()).PullRequests);

        Assert.Equal(expected: [expectedFirst, expectedSecond], actual: pr.FailedCheckNames);
    }

    [Fact]
    public async Task DatabaseStateRoundTripsACommaBearingFailedCheckNameAsync()
    {
        PullRequestRun[] runs =
        [
            new(
                Name: "build (ubuntu-latest, net8.0)",
                Status: "completed",
                Conclusion: "failure",
                Url: new("https://github.com/owner/repo/actions/runs/1"),
                IsRequired: true,
                HeadSha: "abc123"
            ),
            new(
                Name: "lint",
                Status: "completed",
                Conclusion: "success",
                Url: new("https://github.com/owner/repo/actions/runs/2"),
                IsRequired: true,
                HeadSha: "abc123"
            ),
        ];

        await this.UpsertDetailedPullRequestAsync(
            reviewDecision: null,
            failedCheckNames: NotificationDetailMapping.BuildFailedCheckNames(runs)
        );

        PullRequestState pr = Assert.Single((await this.GetAllStateAsync()).PullRequests);

        Assert.Equal(expected: "build (ubuntu-latest, net8.0)", actual: Assert.Single(pr.FailedCheckNames));
    }

    [Fact]
    public async Task DatabaseStateMapsIssueDetailAsync()
    {
        await this._store.WriteAsync(
            write: static state =>
                state.UpsertIssue(
                    repository: REPOSITORY,
                    id: 7,
                    status: "Open",
                    priority: (int)WorkPriority.LOW,
                    isOnHold: false,
                    linkedPrNumber: 9,
                    assignees: ["carol"]
                ),
            cancellationToken: this.CancellationToken()
        );

        IssueState issue = Assert.Single((await this.GetAllStateAsync()).Issues);

        Assert.Equal(expected: "owner", actual: issue.Owner);
        Assert.Equal(expected: "repo", actual: issue.Repo);
        Assert.Equal(expected: 7, actual: issue.Number);
        Assert.Equal(expected: WorkPriority.LOW, actual: issue.Priority);
        Assert.Equal(expected: 9, actual: issue.LinkedPrNumber);
        Assert.Equal(expected: ["carol"], actual: issue.Assignees);
    }

    [Fact]
    public async Task DatabaseStateWithNoDetailReturnsEmptyListsAsync()
    {
        await this.UpsertOpenPullRequestAsync(repository: REPOSITORY, id: 10);
        await this.UpsertOpenIssueAsync(repository: REPOSITORY, id: 20);

        DbStateResponse response = await this.GetAllStateAsync();

        PullRequestState pr = Assert.Single(response.PullRequests);
        Assert.Empty(pr.Assignees);
        Assert.Empty(pr.FailedCheckNames);
        Assert.Equal(expected: ReviewDecisionState.NOT_REVIEWED, actual: pr.ReviewDecision);
        Assert.Empty(Assert.Single(response.Issues).Assignees);
    }

    [Fact]
    public async Task DatabaseStateWithNoItemsUsesTheClockForAsOfAsync()
    {
        DbStateResponse response = await this.GetAllStateAsync();

        Assert.Empty(response.PullRequests);
        Assert.Empty(response.Issues);
        Assert.Equal(expected: MockDateTimeSources.Past.GetUtcNow(), actual: response.AsOf);
    }

    private ValueTask UpsertDetailedPullRequestAsync(string? reviewDecision, string? failedCheckNames)
    {
        return this._store.WriteAsync(
            write: state =>
                state.UpsertPullRequest(
                    repository: DETAILED_REPOSITORY,
                    id: 42,
                    status: "Open",
                    priority: (int)WorkPriority.HIGH,
                    isOnHold: false,
                    hasDetail: true,
                    commentCount: 3,
                    reviewDecision: reviewDecision,
                    failedCheckCount: 2,
                    failedCheckNames: failedCheckNames,
                    failedCheckSha: "abc123",
                    author: "author",
                    isAdopted: true,
                    assignees: ["alice", "bob"],
                    commitAuthors: null
                ),
            cancellationToken: this.CancellationToken()
        );
    }

    private Task<PrioritiesResponse> GetAsync(
        IReadOnlyList<string> owners,
        int maxIssues = 0,
        IReadOnlyList<string>? boostedRepos = null
    )
    {
        return this._repository.GetPrioritisedWorkItemsAsync(
            owners: owners,
            maxIssues: maxIssues,
            boostedRepos: boostedRepos ?? [],
            user: null,
            cancellationToken: this.CancellationToken()
        );
    }

    private async Task<IReadOnlyList<string>> GetRepositoriesAsync(
        IReadOnlyList<string> owners,
        IReadOnlyList<string>? boostedRepos = null
    )
    {
        PrioritiesResponse response = await this.GetAsync(owners: owners, boostedRepos: boostedRepos);

        return [.. response.Priorities.Select(static p => p.Repository)];
    }

    private ValueTask UpsertPrAsync(string repository, int id)
    {
        return this.UpsertOpenPullRequestAsync(repository: repository, id: id);
    }

    private ValueTask UpsertIssueAsync(string repository, int id, WorkPriority priority)
    {
        return this._store.WriteAsync(
            write: state =>
                state.UpsertIssue(
                    repository: repository,
                    id: id,
                    status: "Open",
                    priority: (int)priority,
                    isOnHold: false,
                    linkedPrNumber: null,
                    assignees: null
                ),
            cancellationToken: this.CancellationToken()
        );
    }

    private Task<DbStateResponse> GetAllStateAsync()
    {
        return this._repository.GetDatabaseStateAsync(
            owner: null,
            repo: null,
            user: null,
            orphanedBranchAge: TimeSpan.FromHours(6),
            cancellationToken: this.CancellationToken()
        );
    }

    private ValueTask UpsertOpenPullRequestAsync(string repository, int id)
    {
        return this._store.WriteAsync(
            write: state =>
                state.UpsertPullRequest(
                    repository: repository,
                    id: id,
                    status: "Open",
                    priority: 1,
                    isOnHold: false,
                    hasDetail: false,
                    commentCount: 0,
                    reviewDecision: null,
                    failedCheckCount: 0,
                    failedCheckNames: null,
                    failedCheckSha: null,
                    author: null,
                    isAdopted: false,
                    assignees: null,
                    commitAuthors: null
                ),
            cancellationToken: this.CancellationToken()
        );
    }

    private ValueTask UpsertOpenIssueAsync(string repository, int id)
    {
        return this._store.WriteAsync(
            write: state =>
                state.UpsertIssue(
                    repository: repository,
                    id: id,
                    status: "Open",
                    priority: 1,
                    isOnHold: false,
                    linkedPrNumber: null,
                    assignees: null
                ),
            cancellationToken: this.CancellationToken()
        );
    }
}
