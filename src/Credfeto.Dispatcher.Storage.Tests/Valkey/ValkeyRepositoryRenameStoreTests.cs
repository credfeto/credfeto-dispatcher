using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.Storage.Database.Rows;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

public sealed class ValkeyRepositoryRenameStoreTests : TestBase, IDisposable
{
    private const string OLD_NAME = "owner/old-name";
    private const string NEW_NAME = "owner/new-name";
    private const long REPOSITORY_ID = 123456;

    private const string REPOS_HASH = "repos";
    private const string REPOSITORY_IDS_HASH = "repository-ids";
    private const string PULL_REQUESTS_HASH = "pull-requests";
    private const string ISSUES_HASH = "issues";
    private const string PULL_REQUEST_ASSIGNEES_HASH = "pull-request-assignees";
    private const string ISSUE_ASSIGNEES_HASH = "issue-assignees";
    private const string COMMIT_AUTHORS_HASH = "pull-request-commit-authors";
    private const string POLLING_STATES_HASH = "polling-states";
    private const string DEPENDENCY_BRANCHES_HASH = "dependency-branches";

    private readonly FakeValkeyDatabase _database;
    private readonly DateTimeOffset _now;
    private readonly ValkeyDispatcherStore _store;
    private readonly ValkeyRepositoryRenameStore _renames;

    public ValkeyRepositoryRenameStoreTests()
    {
        TimeProvider timeProvider = MockDateTimeSources.Past;
        this._now = timeProvider.GetUtcNow();
        this._database = new();
        this._store = new(database: this._database, timeProvider: timeProvider);
        this._renames = new ValkeyRepositoryRenameStore(this._store);
    }

    public void Dispose()
    {
        this._store.Dispose();
    }

    private void SeedRepo(string repository, bool active)
    {
        this._database.SetField(hash: REPOS_HASH, field: repository, value: ValkeyCodecs.EncodeFlag(active));
    }

    private void SeedRepositoryId(string repository, long repositoryId)
    {
        this._database.SetField(
            hash: REPOSITORY_IDS_HASH,
            field: repository,
            value: ValkeyCodecs.EncodeLong(repositoryId)
        );
    }

    private void SeedPullRequest(string repository, int id, in TimeSpan age, string status = "Open")
    {
        DateTimeOffset at = this._now - age;

        this._database.SetRow(
            hash: PULL_REQUESTS_HASH,
            field: ValkeyCodecs.EncodeItemKey((repository, id)),
            row: new PullRequestRow(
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
            ),
            typeInfo: StoredRowsSerializerContext.Default.PullRequestRow
        );
    }

    private void SeedIssue(string repository, int id, in TimeSpan age, string status = "Open")
    {
        DateTimeOffset at = this._now - age;

        this._database.SetRow(
            hash: ISSUES_HASH,
            field: ValkeyCodecs.EncodeItemKey((repository, id)),
            row: new IssueRow(
                Repository: repository,
                Id: id,
                Status: status,
                FirstSeen: at,
                LastUpdated: at,
                WhenClosed: null,
                Priority: 1,
                IsOnHold: false,
                LinkedPrNumber: null
            ),
            typeInfo: StoredRowsSerializerContext.Default.IssueRow
        );
    }

    private void SeedLogins(string hash, string repository, int id, string[] logins)
    {
        this._database.SetRow(
            hash: hash,
            field: ValkeyCodecs.EncodeItemKey((repository, id)),
            row: logins,
            typeInfo: StoredRowsSerializerContext.Default.StringArray
        );
    }

    private void SeedBranch(string repository, string branch, in TimeSpan age, int? pullRequestNumber)
    {
        DateTimeOffset at = this._now - age;

        this._database.SetRow(
            hash: DEPENDENCY_BRANCHES_HASH,
            field: ValkeyCodecs.EncodeBranchKey((repository, branch)),
            row: new DependencyBranchRow(
                Repository: repository,
                Branch: branch,
                FirstSeen: at,
                LastChecked: null,
                LastUpdated: at,
                PullRequestNumber: pullRequestNumber,
                DeletedAt: null,
                ETag: null
            ),
            typeInfo: StoredRowsSerializerContext.Default.DependencyBranchRow
        );
    }

    private void SeedPollingState(string key, string value)
    {
        this._database.SetField(hash: POLLING_STATES_HASH, field: key, value: value);
    }

    private IReadOnlyList<PullRequestRow> StoredPullRequests()
    {
        return this._database.Rows(
            hash: PULL_REQUESTS_HASH,
            typeInfo: StoredRowsSerializerContext.Default.PullRequestRow
        );
    }

    private IReadOnlyList<IssueRow> StoredIssues()
    {
        return this._database.Rows(hash: ISSUES_HASH, typeInfo: StoredRowsSerializerContext.Default.IssueRow);
    }

    private IReadOnlyList<string> StoredLogins(string hash, string repository, int id)
    {
        string? value = this._database.Fields(hash).GetValueOrDefault(ValkeyCodecs.EncodeItemKey((repository, id)));
        Assert.NotNull(value);

        string[]? logins = JsonSerializer.Deserialize(
            json: value,
            jsonTypeInfo: StoredRowsSerializerContext.Default.StringArray
        );
        Assert.NotNull(logins);

        return logins;
    }

    private string? StoredPollingState(string key)
    {
        return this._database.Fields(POLLING_STATES_HASH).GetValueOrDefault(key);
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

    private ValueTask<IReadOnlyList<StoredRepository>> GetStoredRepositoriesAsync()
    {
        return this._renames.GetStoredRepositoriesAsync(this.CancellationToken());
    }

    [Fact]
    public async Task RenameMovesItemsAssigneesAndRepoRowToTheNewNameAsync()
    {
        this.SeedRepo(repository: OLD_NAME, active: true);
        this.SeedPullRequest(repository: OLD_NAME, id: 1, age: TimeSpan.FromHours(1));
        this.SeedIssue(repository: OLD_NAME, id: 2, age: TimeSpan.FromHours(1));
        this.SeedLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: OLD_NAME, id: 1, logins: ["alice"]);
        this.SeedLogins(hash: ISSUE_ASSIGNEES_HASH, repository: OLD_NAME, id: 2, logins: ["bob"]);
        this.SeedLogins(hash: COMMIT_AUTHORS_HASH, repository: OLD_NAME, id: 1, logins: ["carol"]);

        await this.RenameAsync();

        PullRequestRow pullRequest = Assert.Single(this.StoredPullRequests());
        Assert.Equal(expected: NEW_NAME, actual: pullRequest.Repository);
        Assert.Equal(expected: 1, actual: pullRequest.Id);
        IssueRow issue = Assert.Single(this.StoredIssues());
        Assert.Equal(expected: NEW_NAME, actual: issue.Repository);
        Assert.Equal(
            expected: ["alice"],
            actual: this.StoredLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: NEW_NAME, id: 1)
        );
        Assert.Equal(
            expected: ["bob"],
            actual: this.StoredLogins(hash: ISSUE_ASSIGNEES_HASH, repository: NEW_NAME, id: 2)
        );
        Assert.Equal(
            expected: ["carol"],
            actual: this.StoredLogins(hash: COMMIT_AUTHORS_HASH, repository: NEW_NAME, id: 1)
        );
        Assert.Single(this._database.Fields(PULL_REQUEST_ASSIGNEES_HASH));
        Assert.Single(this._database.Fields(ISSUE_ASSIGNEES_HASH));
        Assert.Single(this._database.Fields(COMMIT_AUTHORS_HASH));
        KeyValuePair<string, string> repo = Assert.Single(this._database.Fields(REPOS_HASH));
        Assert.Equal(expected: NEW_NAME, actual: repo.Key);
        Assert.Equal(expected: ValkeyCodecs.EncodeFlag(true), actual: repo.Value);
        Assert.Equal(
            expected: ValkeyCodecs.EncodeLong(REPOSITORY_ID),
            actual: this._database.Fields(REPOSITORY_IDS_HASH)[NEW_NAME]
        );
    }

    [Fact]
    public async Task RenameKeepsTheNewerRowAndItsAssigneesWhenBothNamesHoldTheSameItemNumberAsync()
    {
        this.SeedPullRequest(repository: OLD_NAME, id: 7, age: TimeSpan.FromHours(1), status: "Closed");
        this.SeedPullRequest(repository: NEW_NAME, id: 7, age: TimeSpan.FromHours(3), status: "Open");
        this.SeedIssue(repository: OLD_NAME, id: 8, age: TimeSpan.FromHours(3), status: "Open");
        this.SeedIssue(repository: NEW_NAME, id: 8, age: TimeSpan.FromHours(1), status: "Closed");
        this.SeedLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: OLD_NAME, id: 7, logins: ["old-pr-assignee"]);
        this.SeedLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: NEW_NAME, id: 7, logins: ["new-pr-assignee"]);
        this.SeedLogins(hash: ISSUE_ASSIGNEES_HASH, repository: OLD_NAME, id: 8, logins: ["old-issue-assignee"]);
        this.SeedLogins(hash: ISSUE_ASSIGNEES_HASH, repository: NEW_NAME, id: 8, logins: ["new-issue-assignee"]);

        await this.RenameAsync();

        PullRequestRow pullRequest = Assert.Single(this.StoredPullRequests());
        Assert.Equal(expected: NEW_NAME, actual: pullRequest.Repository);
        Assert.Equal(expected: "Closed", actual: pullRequest.Status);
        Assert.Equal(
            expected: ["old-pr-assignee"],
            actual: this.StoredLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: NEW_NAME, id: 7)
        );
        IssueRow issue = Assert.Single(this.StoredIssues());
        Assert.Equal(expected: NEW_NAME, actual: issue.Repository);
        Assert.Equal(expected: "Closed", actual: issue.Status);
        Assert.Equal(
            expected: ["new-issue-assignee"],
            actual: this.StoredLogins(hash: ISSUE_ASSIGNEES_HASH, repository: NEW_NAME, id: 8)
        );
        Assert.Single(this._database.Fields(PULL_REQUEST_ASSIGNEES_HASH));
        Assert.Single(this._database.Fields(ISSUE_ASSIGNEES_HASH));
    }

    [Fact]
    public async Task RenameDropsTheNewNamesAssigneesWhenTheOlderNamesNewerRowHasNoneAsync()
    {
        this.SeedPullRequest(repository: OLD_NAME, id: 7, age: TimeSpan.FromHours(1));
        this.SeedPullRequest(repository: NEW_NAME, id: 7, age: TimeSpan.FromHours(3));
        this.SeedLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: NEW_NAME, id: 7, logins: ["stale"]);

        await this.RenameAsync();

        Assert.Empty(this._database.Fields(PULL_REQUEST_ASSIGNEES_HASH));
    }

    [Fact]
    public async Task RenameKeepsTheNewNamesDependencyBranchWhenItIsNewerAsync()
    {
        this.SeedBranch(repository: OLD_NAME, branch: "depends/a", age: TimeSpan.FromHours(3), pullRequestNumber: 1);
        this.SeedBranch(repository: NEW_NAME, branch: "depends/a", age: TimeSpan.FromHours(1), pullRequestNumber: 2);
        this.SeedBranch(repository: OLD_NAME, branch: "depends/b", age: TimeSpan.FromHours(1), pullRequestNumber: 3);

        await this.RenameAsync();

        IReadOnlyList<(string Repository, string Branch, int? PullRequestNumber)> branches =
        [
            .. this
                ._database.Rows(
                    hash: DEPENDENCY_BRANCHES_HASH,
                    typeInfo: StoredRowsSerializerContext.Default.DependencyBranchRow
                )
                .Select(static row => (row.Repository, row.Branch, row.PullRequestNumber))
                .OrderBy(static row => row.Branch, comparer: StringComparer.Ordinal),
        ];
        Assert.Equal(expected: [(NEW_NAME, "depends/a", 2), (NEW_NAME, "depends/b", 3)], actual: branches);
    }

    [Fact]
    public async Task RenameMovesTheRepositoryEventFeedStateButLeavesOtherKeysAloneAsync()
    {
        this.SeedPollingState(key: $"events.repo.etag:{OLD_NAME}", value: "old-etag");
        this.SeedPollingState(key: $"events.repo.lastid:{OLD_NAME}", value: "old-lastid");
        this.SeedPollingState(key: $"events.repo.seen:{OLD_NAME}", value: "old-seen");
        this.SeedPollingState(key: $"events.repo.seen:{NEW_NAME}", value: "new-seen");
        this.SeedPollingState(key: "events.owner.etag:owner", value: "owner-etag");

        await this.RenameAsync();

        Assert.Equal(expected: "old-etag", actual: this.StoredPollingState($"events.repo.etag:{NEW_NAME}"));
        Assert.Equal(expected: "old-lastid", actual: this.StoredPollingState($"events.repo.lastid:{NEW_NAME}"));
        Assert.Equal(expected: "new-seen", actual: this.StoredPollingState($"events.repo.seen:{NEW_NAME}"));
        Assert.Null(this.StoredPollingState($"events.repo.etag:{OLD_NAME}"));
        Assert.Null(this.StoredPollingState($"events.repo.seen:{OLD_NAME}"));
        Assert.Equal(expected: "owner-etag", actual: this.StoredPollingState("events.owner.etag:owner"));
    }

    [Fact]
    public async Task RenameOntoAnExistingRepoRowKeepsThatRowsActiveFlagAndRecordsTheIdAsync()
    {
        this.SeedRepo(repository: OLD_NAME, active: false);
        this.SeedRepo(repository: NEW_NAME, active: true);
        this.SeedRepositoryId(repository: OLD_NAME, repositoryId: REPOSITORY_ID);

        await this.RenameAsync();

        Assert.Equal(
            expected: [new StoredRepository(NEW_NAME, REPOSITORY_ID)],
            actual: await this.GetStoredRepositoriesAsync()
        );
        IReadOnlyList<string> active = await this._store.ReadAsync(
            read: static state => state.GetActiveRepos(),
            cancellationToken: this.CancellationToken()
        );
        Assert.Equal(expected: [NEW_NAME], actual: active);
    }

    [Fact]
    public async Task RenameByCaseOnlyMovesTheRowsAsync()
    {
        const string upperName = "Owner/Old-Name";
        this.SeedPullRequest(repository: OLD_NAME, id: 1, age: TimeSpan.FromHours(1));

        await this.RenameAsync(newName: upperName);

        PullRequestRow pullRequest = Assert.Single(this.StoredPullRequests());
        Assert.Equal(expected: upperName, actual: pullRequest.Repository);
    }

    [Fact]
    public async Task RenameMovesAssigneesAndCommitAuthorsThatHaveNoItemRowButKeepsTheNewNamesSetAsync()
    {
        this.SeedLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: OLD_NAME, id: 5, logins: ["orphan-pr-assignee"]);
        this.SeedLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: OLD_NAME, id: 9, logins: ["old-pr-assignee"]);
        this.SeedLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: NEW_NAME, id: 9, logins: ["new-pr-assignee"]);
        this.SeedLogins(hash: ISSUE_ASSIGNEES_HASH, repository: OLD_NAME, id: 6, logins: ["orphan-issue-assignee"]);
        this.SeedLogins(hash: COMMIT_AUTHORS_HASH, repository: OLD_NAME, id: 5, logins: ["orphan-author"]);

        await this.RenameAsync();

        Assert.Equal(
            expected: ["orphan-pr-assignee"],
            actual: this.StoredLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: NEW_NAME, id: 5)
        );
        Assert.Equal(
            expected: ["new-pr-assignee"],
            actual: this.StoredLogins(hash: PULL_REQUEST_ASSIGNEES_HASH, repository: NEW_NAME, id: 9)
        );
        Assert.Equal(
            expected: ["orphan-issue-assignee"],
            actual: this.StoredLogins(hash: ISSUE_ASSIGNEES_HASH, repository: NEW_NAME, id: 6)
        );
        Assert.Equal(
            expected: ["orphan-author"],
            actual: this.StoredLogins(hash: COMMIT_AUTHORS_HASH, repository: NEW_NAME, id: 5)
        );
        Assert.Equal(expected: 2, actual: this._database.Fields(PULL_REQUEST_ASSIGNEES_HASH).Count);
    }

    [Fact]
    public async Task RenameToTheSameNameWritesNothingAsync()
    {
        this.SeedRepo(repository: OLD_NAME, active: true);
        this.SeedRepositoryId(repository: OLD_NAME, repositoryId: 1);

        await this.RenameAsync(newName: OLD_NAME);

        Assert.Equal(expected: 0, actual: this._database.WriteCount);
        Assert.Equal(expected: [new StoredRepository(OLD_NAME, 1)], actual: await this.GetStoredRepositoriesAsync());
    }

    [Fact]
    public async Task GetStoredRepositoriesListsTheRepositoriesOfReposPullRequestsAndIssuesInNameOrderAsync()
    {
        this.SeedRepo(repository: "owner/c-repo", active: true);
        this.SeedPullRequest(repository: "owner/a-pull-request", id: 1, age: TimeSpan.FromHours(1));
        this.SeedIssue(repository: "owner/b-issue", id: 2, age: TimeSpan.FromHours(1));

        Assert.Equal(
            expected:
            [
                new StoredRepository("owner/a-pull-request", null),
                new StoredRepository("owner/b-issue", null),
                new StoredRepository("owner/c-repo", null),
            ],
            actual: await this.GetStoredRepositoriesAsync()
        );
    }

    [Fact]
    public async Task RenameIsIdempotentAsync()
    {
        this.SeedPullRequest(repository: OLD_NAME, id: 1, age: TimeSpan.FromHours(1));

        await this.RenameAsync();
        await this.RenameAsync();

        PullRequestRow pullRequest = Assert.Single(this.StoredPullRequests());
        Assert.Equal(expected: NEW_NAME, actual: pullRequest.Repository);
    }

    [Fact]
    public async Task RecordRepositoryIdsOnlyRecordsIdsForExistingRepoRowsAsync()
    {
        this.SeedRepo(repository: OLD_NAME, active: true);
        this.SeedIssue(repository: NEW_NAME, id: 1, age: TimeSpan.FromHours(1));

        await this._renames.RecordRepositoryIdsAsync(
            repositories:
            [
                new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: 1),
                new RepositoryIdentity(Repository: NEW_NAME, RepositoryId: 2),
                new RepositoryIdentity(Repository: "owner/unknown", RepositoryId: 3),
            ],
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(
            expected: [new StoredRepository(NEW_NAME, null), new StoredRepository(OLD_NAME, 1)],
            actual: await this.GetStoredRepositoriesAsync()
        );
    }

    [Fact]
    public async Task RecordRepositoryIdsDoesNotWriteWhenNothingChangesAsync()
    {
        this.SeedRepo(repository: OLD_NAME, active: true);
        RepositoryIdentity[] identities = [new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: 1)];
        await this._renames.RecordRepositoryIdsAsync(
            repositories: identities,
            cancellationToken: this.CancellationToken()
        );
        int writes = this._database.WriteCount;

        await this._renames.RecordRepositoryIdsAsync(
            repositories: identities,
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: 1, actual: writes);
        Assert.Equal(expected: writes, actual: this._database.WriteCount);
    }

    [Fact]
    public async Task RepositoryIdsSurviveARestartAsync()
    {
        this.SeedRepo(repository: OLD_NAME, active: true);
        await this._renames.RecordRepositoryIdsAsync(
            repositories: [new RepositoryIdentity(Repository: OLD_NAME, RepositoryId: REPOSITORY_ID)],
            cancellationToken: this.CancellationToken()
        );

        using ValkeyDispatcherStore restarted = new(database: this._database, timeProvider: MockDateTimeSources.Past);
        IReadOnlyList<StoredRepository> stored = await new ValkeyRepositoryRenameStore(
            restarted
        ).GetStoredRepositoriesAsync(this.CancellationToken());

        Assert.Equal(expected: [new StoredRepository(OLD_NAME, REPOSITORY_ID)], actual: stored);
    }
}
