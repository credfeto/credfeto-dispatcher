using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.Storage.Database.Rows;
using Credfeto.Dispatcher.Storage.InMemory;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.InMemory;

public sealed class InMemoryRepositoryRenameStoreTests : TestBase
{
    private const string OLD_NAME = "owner/old-name";
    private const string NEW_NAME = "owner/new-name";
    private const long REPOSITORY_ID = 123456;

    private readonly DateTimeOffset _now;
    private readonly InMemoryDispatcherStore _store;
    private readonly InMemoryRepositoryRenameStore _renames;

    public InMemoryRepositoryRenameStoreTests()
    {
        TimeProvider timeProvider = MockDateTimeSources.Past;
        this._now = timeProvider.GetUtcNow();
        this._store = new InMemoryDispatcherStore(timeProvider);
        this._renames = new InMemoryRepositoryRenameStore(this._store);
    }

    private PullRequestRow PullRequest(string repository, int id, in TimeSpan age, string status = "Open")
    {
        DateTimeOffset at = this._now - age;

        return new PullRequestRow(
            Repository: repository,
            Id: id,
            Status: status,
            FirstSeen: at,
            LastUpdated: at,
            WhenClosed: null,
            Priority: 1,
            IsOnHold: false,
            CommentCount: 0,
            ReviewDecision: null,
            FailedCheckCount: 0,
            FailedCheckNames: null,
            FailedCheckSha: null,
            Author: null,
            IsAdopted: false
        );
    }

    private IssueRow Issue(string repository, int id, in TimeSpan age, string status = "Open")
    {
        DateTimeOffset at = this._now - age;

        return new IssueRow(
            Repository: repository,
            Id: id,
            Status: status,
            FirstSeen: at,
            LastUpdated: at,
            WhenClosed: null,
            Priority: 1,
            IsOnHold: false,
            LinkedPrNumber: null
        );
    }

    private DependencyBranchRow Branch(string repository, string branch, in TimeSpan age, int? pullRequestNumber)
    {
        DateTimeOffset at = this._now - age;

        return new DependencyBranchRow(
            Repository: repository,
            Branch: branch,
            FirstSeen: at,
            LastChecked: null,
            LastUpdated: at,
            PullRequestNumber: pullRequestNumber,
            DeletedAt: null,
            ETag: null
        );
    }

    private static DispatcherStoreSnapshotData Snapshot(
        Dictionary<string, bool>? repos = null,
        PullRequestRow[]? pullRequests = null,
        IssueRow[]? issues = null,
        Dictionary<string, string>? pollingStates = null,
        AssigneeSnapshotRow[]? pullRequestAssignees = null,
        AssigneeSnapshotRow[]? issueAssignees = null,
        AssigneeSnapshotRow[]? commitAuthors = null,
        DependencyBranchRow[]? dependencyBranches = null,
        Dictionary<string, long>? repositoryIds = null
    )
    {
        return new DispatcherStoreSnapshotData(
            Repos: repos ?? [with(StringComparer.Ordinal)],
            PullRequests: pullRequests ?? [],
            Issues: issues ?? [],
            PollingStates: pollingStates ?? [with(StringComparer.Ordinal)],
            PullRequestAssignees: pullRequestAssignees,
            IssueAssignees: issueAssignees,
            PullRequestCommitAuthors: commitAuthors,
            DependencyBranches: dependencyBranches,
            RepositoryIds: repositoryIds
        );
    }

    private ValueTask RenameAsync(string oldName = OLD_NAME, string newName = NEW_NAME)
    {
        return this._renames.RenameRepositoryAsync(
            oldName: oldName,
            newName: newName,
            repositoryId: REPOSITORY_ID,
            cancellationToken: this.CancellationToken()
        );
    }

    [Fact]
    public async Task RenameMovesItemsAssigneesAndRepoRowToTheNewNameAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                repos: new Dictionary<string, bool>(StringComparer.Ordinal) { [OLD_NAME] = true },
                pullRequests: [this.PullRequest(repository: OLD_NAME, id: 1, age: TimeSpan.FromHours(1))],
                issues: [this.Issue(repository: OLD_NAME, id: 2, age: TimeSpan.FromHours(1))],
                pullRequestAssignees: [new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 1, Logins: ["alice"])],
                issueAssignees: [new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 2, Logins: ["bob"])],
                commitAuthors: [new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 1, Logins: ["carol"])]
            )
        );

        await this.RenameAsync();

        DispatcherStoreSnapshotData result = this._store.ExportSnapshot();
        PullRequestRow pullRequest = Assert.Single(result.PullRequests);
        Assert.Equal(expected: NEW_NAME, actual: pullRequest.Repository);
        Assert.Equal(expected: 1, actual: pullRequest.Id);
        IssueRow issue = Assert.Single(result.Issues);
        Assert.Equal(expected: NEW_NAME, actual: issue.Repository);
        Assert.Equal(
            expected: ["alice"],
            actual: Logins(rows: result.PullRequestAssignees, repository: NEW_NAME, id: 1)
        );
        Assert.Equal(expected: ["bob"], actual: Logins(rows: result.IssueAssignees, repository: NEW_NAME, id: 2));
        Assert.Equal(
            expected: ["carol"],
            actual: Logins(rows: result.PullRequestCommitAuthors, repository: NEW_NAME, id: 1)
        );
        KeyValuePair<string, bool> repo = Assert.Single(result.Repos);
        Assert.Equal(expected: NEW_NAME, actual: repo.Key);
        Assert.True(condition: repo.Value, userMessage: "The renamed repository should keep its active flag");
        Assert.NotNull(result.RepositoryIds);
        Assert.Equal(expected: REPOSITORY_ID, actual: result.RepositoryIds[NEW_NAME]);
    }

    [Fact]
    public async Task RenameKeepsTheNewerRowAndItsAssigneesWhenBothNamesHoldTheSameItemNumberAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                pullRequests:
                [
                    this.PullRequest(repository: OLD_NAME, id: 7, age: TimeSpan.FromHours(1), status: "Closed"),
                    this.PullRequest(repository: NEW_NAME, id: 7, age: TimeSpan.FromHours(3), status: "Open"),
                ],
                issues:
                [
                    this.Issue(repository: OLD_NAME, id: 8, age: TimeSpan.FromHours(3), status: "Open"),
                    this.Issue(repository: NEW_NAME, id: 8, age: TimeSpan.FromHours(1), status: "Closed"),
                ],
                pullRequestAssignees:
                [
                    new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 7, Logins: ["old-pr-assignee"]),
                    new AssigneeSnapshotRow(Repository: NEW_NAME, Id: 7, Logins: ["new-pr-assignee"]),
                ],
                issueAssignees:
                [
                    new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 8, Logins: ["old-issue-assignee"]),
                    new AssigneeSnapshotRow(Repository: NEW_NAME, Id: 8, Logins: ["new-issue-assignee"]),
                ]
            )
        );

        await this.RenameAsync();

        DispatcherStoreSnapshotData result = this._store.ExportSnapshot();
        PullRequestRow pullRequest = Assert.Single(result.PullRequests);
        Assert.Equal(expected: NEW_NAME, actual: pullRequest.Repository);
        Assert.Equal(expected: "Closed", actual: pullRequest.Status);
        Assert.Equal(
            expected: ["old-pr-assignee"],
            actual: Logins(rows: result.PullRequestAssignees, repository: NEW_NAME, id: 7)
        );
        IssueRow issue = Assert.Single(result.Issues);
        Assert.Equal(expected: NEW_NAME, actual: issue.Repository);
        Assert.Equal(expected: "Closed", actual: issue.Status);
        Assert.Equal(
            expected: ["new-issue-assignee"],
            actual: Logins(rows: result.IssueAssignees, repository: NEW_NAME, id: 8)
        );
        Assert.NotNull(result.PullRequestAssignees);
        Assert.Single(result.PullRequestAssignees);
        Assert.NotNull(result.IssueAssignees);
        Assert.Single(result.IssueAssignees);
    }

    [Fact]
    public async Task RenameDropsTheNewNamesAssigneesWhenTheOlderNamesNewerRowHasNoneAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                pullRequests:
                [
                    this.PullRequest(repository: OLD_NAME, id: 7, age: TimeSpan.FromHours(1)),
                    this.PullRequest(repository: NEW_NAME, id: 7, age: TimeSpan.FromHours(3)),
                ],
                pullRequestAssignees: [new AssigneeSnapshotRow(Repository: NEW_NAME, Id: 7, Logins: ["stale"])]
            )
        );

        await this.RenameAsync();

        DispatcherStoreSnapshotData result = this._store.ExportSnapshot();
        Assert.NotNull(result.PullRequestAssignees);
        Assert.Empty(result.PullRequestAssignees);
    }

    [Fact]
    public async Task RenameKeepsTheNewNamesDependencyBranchWhenItIsNewerAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                dependencyBranches:
                [
                    this.Branch(
                        repository: OLD_NAME,
                        branch: "depends/a",
                        age: TimeSpan.FromHours(3),
                        pullRequestNumber: 1
                    ),
                    this.Branch(
                        repository: NEW_NAME,
                        branch: "depends/a",
                        age: TimeSpan.FromHours(1),
                        pullRequestNumber: 2
                    ),
                    this.Branch(
                        repository: OLD_NAME,
                        branch: "depends/b",
                        age: TimeSpan.FromHours(1),
                        pullRequestNumber: 3
                    ),
                ]
            )
        );

        await this.RenameAsync();

        DispatcherStoreSnapshotData result = this._store.ExportSnapshot();
        Assert.NotNull(result.DependencyBranches);
        IReadOnlyList<(string Repository, string Branch, int? PullRequestNumber)> branches =
        [
            .. result
                .DependencyBranches.Select(static row => (row.Repository, row.Branch, row.PullRequestNumber))
                .OrderBy(static row => row.Branch, comparer: StringComparer.Ordinal),
        ];
        Assert.Equal(expected: [(NEW_NAME, "depends/a", 2), (NEW_NAME, "depends/b", 3)], actual: branches);
    }

    [Fact]
    public async Task RenameMovesTheRepositoryEventFeedStateButLeavesOtherKeysAloneAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                pollingStates: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [$"events.repo.etag:{OLD_NAME}"] = "old-etag",
                    [$"events.repo.lastid:{OLD_NAME}"] = "old-lastid",
                    [$"events.repo.seen:{OLD_NAME}"] = "old-seen",
                    [$"events.repo.seen:{NEW_NAME}"] = "new-seen",
                    ["events.owner.etag:owner"] = "owner-etag",
                }
            )
        );

        await this.RenameAsync();

        Assert.Equal(expected: "old-etag", actual: this._store.GetETag($"events.repo.etag:{NEW_NAME}"));
        Assert.Equal(expected: "old-lastid", actual: this._store.GetETag($"events.repo.lastid:{NEW_NAME}"));
        Assert.Equal(expected: "new-seen", actual: this._store.GetETag($"events.repo.seen:{NEW_NAME}"));
        Assert.Null(this._store.GetETag($"events.repo.etag:{OLD_NAME}"));
        Assert.Null(this._store.GetETag($"events.repo.seen:{OLD_NAME}"));
        Assert.Equal(expected: "owner-etag", actual: this._store.GetETag("events.owner.etag:owner"));
    }

    [Fact]
    public async Task RenameOntoAnExistingRepoRowKeepsThatRowsActiveFlagAndRecordsTheIdAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                repos: new Dictionary<string, bool>(StringComparer.Ordinal) { [OLD_NAME] = false, [NEW_NAME] = true },
                repositoryIds: new Dictionary<string, long>(StringComparer.Ordinal) { [OLD_NAME] = REPOSITORY_ID }
            )
        );

        await this.RenameAsync();

        IReadOnlyList<StoredRepository> stored = await this._renames.GetStoredRepositoriesAsync(
            this.CancellationToken()
        );
        Assert.Equal(expected: [new StoredRepository(NEW_NAME, REPOSITORY_ID)], actual: stored);
        Assert.Equal(expected: [NEW_NAME], actual: this._store.GetActiveRepos());
    }

    [Fact]
    public async Task RenameByCaseOnlyMovesTheRowsAsync()
    {
        const string upperName = "Owner/Old-Name";
        this._store.ImportSnapshot(
            Snapshot(pullRequests: [this.PullRequest(repository: OLD_NAME, id: 1, age: TimeSpan.FromHours(1))])
        );

        await this.RenameAsync(newName: upperName);

        PullRequestRow pullRequest = Assert.Single(this._store.ExportSnapshot().PullRequests);
        Assert.Equal(expected: upperName, actual: pullRequest.Repository);
    }

    [Fact]
    public async Task RenameMovesAssigneesAndCommitAuthorsThatHaveNoItemRowButKeepsTheNewNamesSetAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                pullRequestAssignees:
                [
                    new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 5, Logins: ["orphan-pr-assignee"]),
                    new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 9, Logins: ["old-pr-assignee"]),
                    new AssigneeSnapshotRow(Repository: NEW_NAME, Id: 9, Logins: ["new-pr-assignee"]),
                ],
                issueAssignees:
                [
                    new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 6, Logins: ["orphan-issue-assignee"]),
                ],
                commitAuthors: [new AssigneeSnapshotRow(Repository: OLD_NAME, Id: 5, Logins: ["orphan-author"])]
            )
        );

        await this.RenameAsync();

        DispatcherStoreSnapshotData result = this._store.ExportSnapshot();
        Assert.Equal(
            expected: ["orphan-pr-assignee"],
            actual: Logins(rows: result.PullRequestAssignees, repository: NEW_NAME, id: 5)
        );
        Assert.Equal(
            expected: ["new-pr-assignee"],
            actual: Logins(rows: result.PullRequestAssignees, repository: NEW_NAME, id: 9)
        );
        Assert.Equal(
            expected: ["orphan-issue-assignee"],
            actual: Logins(rows: result.IssueAssignees, repository: NEW_NAME, id: 6)
        );
        Assert.Equal(
            expected: ["orphan-author"],
            actual: Logins(rows: result.PullRequestCommitAuthors, repository: NEW_NAME, id: 5)
        );
        Assert.NotNull(result.PullRequestAssignees);
        Assert.Equal(expected: 2, actual: result.PullRequestAssignees.Length);
    }

    [Fact]
    public async Task RenameToTheSameNameChangesNothingAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                repos: new Dictionary<string, bool>(StringComparer.Ordinal) { [OLD_NAME] = true },
                repositoryIds: new Dictionary<string, long>(StringComparer.Ordinal) { [OLD_NAME] = 1 }
            )
        );
        int version = this._store.Version;

        await this.RenameAsync(newName: OLD_NAME);

        Assert.Equal(expected: version, actual: this._store.Version);
        Assert.Equal(expected: [new StoredRepository(OLD_NAME, 1)], actual: this._store.GetStoredRepositories());
    }

    [Fact]
    public void GetStoredRepositoriesListsTheRepositoriesOfReposPullRequestsAndIssuesInNameOrder()
    {
        this._store.ImportSnapshot(
            Snapshot(
                repos: new Dictionary<string, bool>(StringComparer.Ordinal) { ["owner/c-repo"] = true },
                pullRequests: [this.PullRequest(repository: "owner/a-pull-request", id: 1, age: TimeSpan.FromHours(1))],
                issues: [this.Issue(repository: "owner/b-issue", id: 2, age: TimeSpan.FromHours(1))]
            )
        );

        Assert.Equal(
            expected:
            [
                new StoredRepository("owner/a-pull-request", null),
                new StoredRepository("owner/b-issue", null),
                new StoredRepository("owner/c-repo", null),
            ],
            actual: this._store.GetStoredRepositories()
        );
    }

    [Fact]
    public async Task RenameIsIdempotentAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(pullRequests: [this.PullRequest(repository: OLD_NAME, id: 1, age: TimeSpan.FromHours(1))])
        );

        await this.RenameAsync();
        await this.RenameAsync();

        PullRequestRow pullRequest = Assert.Single(this._store.ExportSnapshot().PullRequests);
        Assert.Equal(expected: NEW_NAME, actual: pullRequest.Repository);
    }

    [Fact]
    public async Task RecordRepositoryIdsOnlyRecordsIdsForExistingRepoRowsAsync()
    {
        this._store.ImportSnapshot(
            Snapshot(
                repos: new Dictionary<string, bool>(StringComparer.Ordinal) { [OLD_NAME] = true },
                issues: [this.Issue(repository: NEW_NAME, id: 1, age: TimeSpan.FromHours(1))]
            )
        );

        await this._renames.RecordRepositoryIdsAsync(
            repositories:
            [
                new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: 1),
                new RepositoryIdentity(Repository: NEW_NAME, RepositoryId: 2),
                new RepositoryIdentity(Repository: "owner/unknown", RepositoryId: 3),
            ],
            cancellationToken: this.CancellationToken()
        );

        IReadOnlyList<StoredRepository> stored = await this._renames.GetStoredRepositoriesAsync(
            this.CancellationToken()
        );
        Assert.Equal(
            expected: [new StoredRepository(NEW_NAME, null), new StoredRepository(OLD_NAME, 1)],
            actual: stored
        );
    }

    [Fact]
    public async Task RecordRepositoryIdsDoesNotBumpTheVersionWhenNothingChangesAsync()
    {
        this._store.SetActiveRepos([OLD_NAME]);
        RepositoryIdentity[] identities = [new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: 1)];
        await this._renames.RecordRepositoryIdsAsync(
            repositories: identities,
            cancellationToken: this.CancellationToken()
        );
        int version = this._store.Version;

        await this._renames.RecordRepositoryIdsAsync(
            repositories: identities,
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: version, actual: this._store.Version);
    }

    [Fact]
    public void ExportSnapshotThenImportSnapshotRoundTripsRepositoryIds()
    {
        this._store.SetActiveRepos([OLD_NAME]);
        this._store.RecordRepositoryIds([new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: REPOSITORY_ID)]);

        DispatcherStoreSnapshotData snapshot = this._store.ExportSnapshot();
        InMemoryDispatcherStore target = new(MockDateTimeSources.Past);
        target.ImportSnapshot(snapshot);

        Assert.Equal(expected: [new StoredRepository(OLD_NAME, REPOSITORY_ID)], actual: target.GetStoredRepositories());
    }

    [Fact]
    public void ImportSnapshotWrittenBeforeRepositoryIdsLoadsWithNoIds()
    {
        const string json =
            "{\"Repos\":{\"owner/old-name\":true},\"PullRequests\":[],\"Issues\":[],\"PollingStates\":{},"
            + "\"PullRequestAssignees\":[],\"IssueAssignees\":[],\"PullRequestCommitAuthors\":[],\"DependencyBranches\":[]}";
        DispatcherStoreSnapshotData? snapshot = JsonSerializer.Deserialize(
            json: json,
            jsonTypeInfo: DispatcherStoreSnapshotSerializerContext.Default.DispatcherStoreSnapshotData
        );
        Assert.NotNull(snapshot);
        this._store.SetActiveRepos([NEW_NAME]);
        this._store.RecordRepositoryIds([new RepositoryIdentity(Repository: NEW_NAME, RepositoryId: REPOSITORY_ID)]);

        this._store.ImportSnapshot(snapshot);

        Assert.Equal(expected: [new StoredRepository(OLD_NAME, null)], actual: this._store.GetStoredRepositories());
    }

    private static IReadOnlyList<string> Logins(AssigneeSnapshotRow[]? rows, string repository, int id)
    {
        Assert.NotNull(rows);

        return Assert
            .Single(rows, row =>
                string.Equals(a: row.Repository, b: repository, comparisonType: StringComparison.Ordinal)
                && row.Id == id
            )
            .Logins;
    }
}
