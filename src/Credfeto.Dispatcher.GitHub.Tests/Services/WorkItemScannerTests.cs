using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Configuration;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.GitHub.Services;
using Credfeto.Dispatcher.GitHub.Tests.Helpers;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests.Services;

public sealed class WorkItemScannerTests : TestBase
{
    private const string OWNER = "owner";
    private const string REPO = "owner/repo";

    private const string USER_REPOS_JSON = """
        [{
          "full_name": "owner/repo",
          "archived": false,
          "disabled": false,
          "permissions": {"push": true}
        }]
        """;

    private const string READ_ONLY_REPO_JSON = """
        [{
          "full_name": "owner/repo",
          "archived": false,
          "disabled": false,
          "permissions": {"push": false}
        }]
        """;

    private const string ARCHIVED_REPO_JSON = """
        [{
          "full_name": "owner/repo",
          "archived": true,
          "disabled": false,
          "permissions": {"push": true}
        }]
        """;

    private const string OPEN_PR_JSON = """
        [{
          "number": 1,
          "title": "Test PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/1",
          "assignees": [],
          "labels": [],
          "head": {"sha": "abc123"}
        }]
        """;

    private const string DRAFT_PR_JSON = """
        [{
          "number": 2,
          "title": "Draft PR",
          "state": "open",
          "draft": true,
          "html_url": "https://github.com/owner/repo/pull/2",
          "assignees": [],
          "labels": [],
          "head": {"sha": "def456"}
        }]
        """;

    private const string PR_WITH_URGENT_LABEL_JSON = """
        [{
          "number": 3,
          "title": "Urgent PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/3",
          "assignees": [],
          "labels": [{"name": "priority: urgent"}],
          "head": {"sha": "ghi789"}
        }]
        """;

    private const string PR_WITH_SECURITY_LABEL_JSON = """
        [{
          "number": 9,
          "title": "Security PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/9",
          "assignees": [],
          "labels": [{"name": "Security"}],
          "head": {"sha": "vwx234"}
        }]
        """;

    private const string PR_WITH_ON_HOLD_LABEL_JSON = """
        [{
          "number": 4,
          "title": "On-hold PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/4",
          "assignees": [],
          "labels": [{"name": "on-hold"}],
          "head": {"sha": "jkl012"}
        }]
        """;

    private const string PR_WITH_AI_WORK_LABEL_JSON = """
        [{
          "number": 5,
          "title": "AI Work PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/5",
          "assignees": [],
          "labels": [{"name": "AI-Work"}],
          "head": {"sha": "mno345"}
        }]
        """;

    private const string PR_WITH_UNRELATED_LABEL_JSON = """
        [{
          "number": 6,
          "title": "Unrelated PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/6",
          "assignees": [],
          "labels": [{"name": "bug"}],
          "head": {"sha": "pqr678"}
        }]
        """;

    private const string PR_WITH_AI_WORK_SPACE_LABEL_JSON = """
        [{
          "number": 7,
          "title": "AI Work PR (space variant)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/7",
          "assignees": [],
          "labels": [{"name": "AI Work"}],
          "head": {"sha": "stu901"}
        }]
        """;

    private const string PR_WITH_AI_WORK_LOWERCASE_LABEL_JSON = """
        [{
          "number": 8,
          "title": "AI Work PR (lowercase variant)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/8",
          "assignees": [],
          "labels": [{"name": "ai work"}],
          "head": {"sha": "vwx234"}
        }]
        """;

    private const string PR_WITH_ON_HOLD_SPACE_LABEL_JSON = """
        [{
          "number": 9,
          "title": "On-hold PR (space variant)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/9",
          "assignees": [],
          "labels": [{"name": "on hold"}],
          "head": {"sha": "yza567"}
        }]
        """;

    private const string PR_PAGE1_JSON = """
        [{
          "number": 10,
          "title": "PR Page 1",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/10",
          "assignees": [],
          "labels": [],
          "head": {"sha": "stu901"}
        }]
        """;

    private const string PR_PAGE2_JSON = """
        [{
          "number": 11,
          "title": "PR Page 2",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/11",
          "assignees": [],
          "labels": [],
          "head": {"sha": "vwx234"}
        }]
        """;

    private const string OPEN_ISSUE_JSON = """
        [{
          "number": 20,
          "title": "Test Issue",
          "state": "open",
          "html_url": "https://github.com/owner/repo/issues/20",
          "assignees": [],
          "labels": [],
          "pull_request": null
        }]
        """;

    private const string ISSUE_WITH_LINKED_PR_JSON = """
        [{
          "number": 21,
          "title": "Issue with PR",
          "state": "open",
          "html_url": "https://github.com/owner/repo/issues/21",
          "assignees": [],
          "labels": [],
          "pull_request": {"html_url": "https://github.com/owner/repo/pull/21"}
        }]
        """;

    private const string TWO_REPOS_JSON = """
        [
          {
            "full_name": "owner/repo",
            "archived": false,
            "disabled": false,
            "permissions": {"push": true}
          },
          {
            "full_name": "owner/repo2",
            "archived": false,
            "disabled": false,
            "permissions": {"push": true}
          }
        ]
        """;

    private const string BOT_PR_STUCK_JSON = """
        [{
          "number": 30,
          "title": "Bot Stuck PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/30",
          "assignees": [],
          "labels": [],
          "head": {"sha": "aaa111", "ref": "depends/update-thing"},
          "user": {"login": "app/github-actions[bot]"},
          "created_at": "1975-01-01T00:00:00Z"
        }]
        """;

    private const string BOT_PR_STUCK_SECURITY_LABEL_JSON = """
        [{
          "number": 36,
          "title": "Bot Stuck PR (security label)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/36",
          "assignees": [],
          "labels": [{"name": "Security"}],
          "head": {"sha": "ggg777", "ref": "depends/update-thing"},
          "user": {"login": "app/github-actions[bot]"},
          "created_at": "1975-01-01T00:00:00Z"
        }]
        """;

    private const string BOT_PR_STUCK_URGENT_LABEL_JSON = """
        [{
          "number": 37,
          "title": "Bot Stuck PR (urgent label)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/37",
          "assignees": [],
          "labels": [{"name": "priority: urgent"}],
          "head": {"sha": "hhh888", "ref": "depends/update-thing"},
          "user": {"login": "app/github-actions[bot]"},
          "created_at": "1975-01-01T00:00:00Z"
        }]
        """;

    private const string BOT_PR_RECENT_JSON = """
        [{
          "number": 31,
          "title": "Bot Recent PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/31",
          "assignees": [],
          "labels": [],
          "head": {"sha": "bbb222", "ref": "depends/update-thing"},
          "user": {"login": "app/github-actions[bot]"},
          "created_at": "1975-03-15T12:00:00Z"
        }]
        """;

    private const string BOT_PR_WRONG_BRANCH_JSON = """
        [{
          "number": 32,
          "title": "Bot Wrong Branch PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/32",
          "assignees": [],
          "labels": [],
          "head": {"sha": "ccc333", "ref": "feature/something"},
          "user": {"login": "app/github-actions[bot]"},
          "created_at": "1975-01-01T00:00:00Z"
        }]
        """;

    private const string BOT_PR_STUCK_NO_LABELS_JSON = """
        [{
          "number": 33,
          "title": "Bot Stuck PR (no managed labels)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/33",
          "assignees": [],
          "labels": [],
          "head": {"sha": "ddd444", "ref": "depends/update-thing"},
          "user": {"login": "app/github-actions[bot]"},
          "created_at": "1975-01-01T00:00:00Z"
        }]
        """;

    private const string BOT_PR_RECENT_NO_LABELS_JSON = """
        [{
          "number": 34,
          "title": "Bot Recent PR (no managed labels)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/34",
          "assignees": [],
          "labels": [],
          "head": {"sha": "eee555", "ref": "depends/update-thing"},
          "user": {"login": "app/github-actions[bot]"},
          "created_at": "1975-03-15T12:00:00Z"
        }]
        """;

    private const string UNRELATED_BOT_PR_STUCK_NO_LABELS_JSON = """
        [{
          "number": 35,
          "title": "Unrelated Bot Stuck PR (no managed labels)",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/35",
          "assignees": [],
          "labels": [],
          "head": {"sha": "fff666", "ref": "feature/something"},
          "user": {"login": "some-other-bot[bot]"},
          "created_at": "1975-01-01T00:00:00Z"
        }]
        """;

    private const string PR_RESOLVING_OWN_ISSUE_JSON = """
        [{
          "number": 40,
          "title": "Resolves own issue",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/40",
          "assignees": [],
          "labels": [{"name": "auto-pr"}],
          "head": {"sha": "aaa999"}
        }]
        """;

    private const string PR_WITH_ASSIGNEES_JSON = """
        [{
          "number": 60,
          "title": "Assigned PR",
          "state": "open",
          "draft": false,
          "html_url": "https://github.com/owner/repo/pull/60",
          "assignees": [{"login": "octocat"}, {"login": "hubot"}],
          "labels": [],
          "head": {"sha": "fff666"}
        }]
        """;

    private const string ISSUE_WITH_ASSIGNEES_JSON = """
        [{
          "number": 61,
          "title": "Assigned Issue",
          "state": "open",
          "html_url": "https://github.com/owner/repo/issues/61",
          "assignees": [{"login": "octocat"}],
          "labels": [],
          "pull_request": null
        }]
        """;

    private const string EMPTY_JSON = "[]";

    private readonly IActiveRepoTracker _activeRepoTracker;
    private readonly System.Net.Http.IHttpClientFactory _httpClientFactory;
    private readonly INotificationStateTracker _notificationStateTracker;
    private readonly IWorkItemRepository _workItemRepository;
    private readonly IFeedFreshnessStore _feedFreshnessStore;
    private readonly PullRequestCheckTracker _checkTracker;
    private readonly IRepositoryRenameReconciler _renameReconciler;

    public WorkItemScannerTests()
    {
        this._httpClientFactory = GetSubstitute<System.Net.Http.IHttpClientFactory>();
        this._activeRepoTracker = GetSubstitute<IActiveRepoTracker>();
        this._notificationStateTracker = GetSubstitute<INotificationStateTracker>();
        this._workItemRepository = GetSubstitute<IWorkItemRepository>();
        this._feedFreshnessStore = GetSubstitute<IFeedFreshnessStore>();
        this._renameReconciler = GetSubstitute<IRepositoryRenameReconciler>();
        this._checkTracker = new PullRequestCheckTracker(MockDateTimeSources.Past);
    }

    private WorkItemScanner CreateScanner(
        GitHubOptions? options = null,
        TimeProvider? timeProvider = null,
        IPullRequestDetailFetcher? pullRequestDetailFetcher = null
    )
    {
        GitHubRepoHelper helper = new(
            httpClientFactory: this._httpClientFactory,
            logger: this.GetTypedLogger<GitHubRepoHelper>()
        );

        return new WorkItemScanner(
            helper: helper,
            activeRepoTracker: this._activeRepoTracker,
            notificationStateTracker: this._notificationStateTracker,
            workItemRepository: this._workItemRepository,
            pullRequestDetailFetcher: pullRequestDetailFetcher ?? new FakePullRequestDetailFetcher(result: null),
            checkTracker: this._checkTracker,
            feedFreshnessStore: this._feedFreshnessStore,
            renameReconciler: this._renameReconciler,
            options: Options.Create(options ?? new GitHubOptions()),
            timeProvider: timeProvider ?? MockDateTimeSources.Past,
            logger: this.GetTypedLogger<WorkItemScanner>()
        );
    }

    private sealed class FakePullRequestDetailFetcher : IPullRequestDetailFetcher
    {
        private readonly PullRequestDetails? _result;

        public FakePullRequestDetailFetcher(PullRequestDetails? result)
        {
            this._result = result;
        }

        public int CallCount { get; private set; }

        public ValueTask<PullRequestDetails?> FetchAsync(
            GitHubNotification notification,
            CancellationToken cancellationToken
        )
        {
            this.CallCount++;

            return ValueTask.FromResult(this._result);
        }
    }

    private PullRequestDetails SinglePullRequestUpdate()
    {
        return Assert.Single(
            this._notificationStateTracker.ReceivedCalls()
                .Select(call => call.GetArguments()[1])
                .OfType<PullRequestDetails>()
        );
    }

    private static PullRequestDetails BuildEnrichedDetails(
        string? author,
        IReadOnlyList<string> commitAuthors,
        IReadOnlyList<LinkedItem> linkedItems
    )
    {
        return new PullRequestDetails(
            Number: 40,
            Title: "Enriched PR",
            Status: "Open",
            HtmlUrl: new Uri("https://github.com/owner/repo/pull/40"),
            Assignees: [],
            Labels: [],
            Body: null,
            Comments: [],
            Reviews: [],
            Runs: [],
            LinkedItems: linkedItems,
            Repository: new ItemRepository(Owner: "owner", Name: "repo", Url: new Uri("https://github.com/owner/repo")),
            LastNotification: new LastNotification(Id: "scan:owner/repo:pr:40", Timestamp: DateTimeOffset.MinValue),
            Author: author,
            CommitAuthors: commitAuthors,
            HasDetail: true
        );
    }

    private static HttpClient CreateClient(HttpStatusCode statusCode, string? content = null, string? linkUrl = null)
    {
        return HttpClientTestFactory.Create(statusCode: statusCode, content: content, linkUrl: linkUrl);
    }

    [Fact]
    public async Task ScanAsync_WhenRepoDiscoveryReturnsEmpty_MakesNoStateUpdatesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<IssueDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenRepoIsReadOnly_MakesNoStateUpdatesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, READ_ONLY_REPO_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenRepoIsArchived_MakesNoStateUpdatesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, ARCHIVED_REPO_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenRepoIsArchived_RemovesStoredItemsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, ARCHIVED_REPO_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.Received(1)
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenOwnerNotInAllowedOwners_MakesNoStateUpdatesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { AllowedOwners = ["other-owner"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenRepoIsExcluded_MakesNoStateUpdatesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { ExcludedRepos = [REPO] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithOpenPullRequest_CallsUpdateWithOpenStatusAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Is<GitHubNotification>(n => n.Repository.FullName == REPO),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 1 && d.Status == "Open" && !d.HasDetail),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithOpenPullRequest_TracksItsHeadForTheCheckRefreshAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        await this.CreateScanner().ScanAsync(this.CancellationToken());

        PullRequestCheckState tracked = Assert.Single(this._checkTracker.SelectCandidates(5));
        Assert.Equal(expected: 1, actual: tracked.Number);
        Assert.Equal(expected: "abc123", actual: tracked.HeadSha);
    }

    [Fact]
    public async Task ScanAsync_WhenEveryRepoIsScanned_RecordsTheSyncAsOfTheStartOfTheScanAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        await this.CreateScanner().ScanAsync(this.CancellationToken());

        await this
            ._feedFreshnessStore.Received(1)
            .RecordSyncAsync(
                syncedAt: MockDateTimeSources.Past.GetUtcNow(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenARepoScanFails_DoesNotRecordTheSyncAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.InternalServerError);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        await this.CreateScanner().ScanAsync(this.CancellationToken());

        await this
            ._feedFreshnessStore.DidNotReceive()
            .RecordSyncAsync(syncedAt: Arg.Any<DateTimeOffset>(), cancellationToken: Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScanAsync_WithDraftPullRequest_CallsUpdateWithDraftStatusAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, DRAFT_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Is<GitHubNotification>(n => n.Repository.FullName == REPO),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 2 && d.Status == "Draft"),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithUrgentPriorityLabel_CallsUpdateWithUrgentPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_URGENT_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 3),
                priority: WorkPriority.URGENT,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithSecurityPriorityLabel_CallsUpdateWithSecurityPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_SECURITY_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 9),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithOnHoldLabel_CallsUpdateWithIsOnHoldTrueAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_ON_HOLD_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { NoWorkFilter = ["on-hold"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 4),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: true,
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithMatchingLabelFilter_CallsUpdateAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_AI_WORK_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 5),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithNonMatchingLabelFilter_DoesNotCallUpdateAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_UNRELATED_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithPrFailingLabelFilterButResolvingOwnAssignedIssue_CallsUpdateWithElevatedPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_RESOLVING_OWN_ISSUE_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        LinkedItem linkedIssue = new(Number: 442, Labels: ["AI-Work", "urgent"], Assignees: ["dnyw4l3n13"]);
        PullRequestDetails enriched = BuildEnrichedDetails(
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13"],
            linkedItems: [linkedIssue]
        );
        FakePullRequestDetailFetcher fetcher = new(enriched);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };

        WorkItemScanner scanner = this.CreateScanner(options: options, pullRequestDetailFetcher: fetcher);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 40),
                priority: WorkPriority.URGENT,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithPrFailingLabelFilterButResolvingOwnAssignedIssue_StoresEnrichedCommitAuthorsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_RESOLVING_OWN_ISSUE_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        LinkedItem linkedIssue = new(Number: 442, Labels: ["AI-Work", "urgent"], Assignees: ["dnyw4l3n13"]);
        PullRequestDetails enriched = BuildEnrichedDetails(
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13"],
            linkedItems: [linkedIssue]
        );
        FakePullRequestDetailFetcher fetcher = new(enriched);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };
        WorkItemScanner scanner = this.CreateScanner(options: options, pullRequestDetailFetcher: fetcher);

        await scanner.ScanAsync(this.CancellationToken());

        PullRequestDetails details = this.SinglePullRequestUpdate();
        Assert.Equal(expected: 40, actual: details.Number);
        Assert.Equal(expected: ["dnyw4l3n13"], actual: details.CommitAuthors);
    }

    [Fact]
    public async Task ScanAsync_WithPrMatchingLabelFilter_DoesNotEnrichAndStoresUnknownCommitAuthorsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_AI_WORK_SPACE_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        PullRequestDetails enriched = BuildEnrichedDetails(
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13"],
            linkedItems: []
        );
        FakePullRequestDetailFetcher fetcher = new(enriched);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };
        WorkItemScanner scanner = this.CreateScanner(options: options, pullRequestDetailFetcher: fetcher);

        await scanner.ScanAsync(this.CancellationToken());

        PullRequestDetails details = this.SinglePullRequestUpdate();
        Assert.Equal(expected: 7, actual: details.Number);
        Assert.Empty(details.CommitAuthors);
        Assert.Equal(expected: 0, actual: fetcher.CallCount);
    }

    [Fact]
    public async Task ScanAsync_WithPrFailingLabelFilterAndLinkedIssueAssignedToSomeoneElse_DoesNotCallUpdateAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_RESOLVING_OWN_ISSUE_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        LinkedItem linkedIssue = new(Number: 442, Labels: ["AI-Work"], Assignees: ["someone-else"]);
        PullRequestDetails enriched = BuildEnrichedDetails(
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13"],
            linkedItems: [linkedIssue]
        );
        FakePullRequestDetailFetcher fetcher = new(enriched);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };

        WorkItemScanner scanner = this.CreateScanner(options: options, pullRequestDetailFetcher: fetcher);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithSpaceVariantLabelFilter_CallsUpdateAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_AI_WORK_SPACE_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 7),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithLowercaseVariantLabelFilter_CallsUpdateAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_AI_WORK_LOWERCASE_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 8),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithSpaceVariantOnHoldLabel_CallsUpdateWithIsOnHoldTrueAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_ON_HOLD_SPACE_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { NoWorkFilter = ["on-hold"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 9),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: true,
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithPullRequestApiFailure_DoesNotThrowAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.InternalServerError);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithOpenIssue_CallsUpdateStateAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, OPEN_ISSUE_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<IssueDetails>(d => d.Number == 20 && d.Status == "Open"),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithIssueLinkedToPr_SkipsIssueAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, ISSUE_WITH_LINKED_PR_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<IssueDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithIssueApiFailure_DoesNotThrowAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.InternalServerError);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<IssueDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenPrScanFailsTransiently_DoesNotDeleteStoredItemsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.InternalServerError);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, OPEN_ISSUE_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.DidNotReceive()
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenIssueScanFailsTransiently_DoesNotDeleteStoredItemsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.InternalServerError);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.DidNotReceive()
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task ScanAsync_WhenPullRequestListingConfirmsRepoGoneOnFirstPage_RemovesStoredItemsAsync(
        HttpStatusCode statusCode
    )
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(statusCode);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.Received(1)
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Is<IReadOnlyList<string>>(r => r.Count == 1 && r[0] == REPO),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenIssueListingReturnsNotFoundOnFirstPage_RemovesStoredItemsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.Received(1)
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Is<IReadOnlyList<string>>(r => r.Count == 1 && r[0] == REPO),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenIssueListingReturnsGoneOnFirstPage_TreatsAsNoActiveIssuesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.Gone);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.DidNotReceive()
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );

        await this
            ._workItemRepository.Received(1)
            .CloseStaleItemsForRepoAsync(
                repository: REPO,
                activePullRequestNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 1 && l[0] == 1),
                activeIssueNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 0),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenPullRequestSecondPageFailsWithNotFound_DoesNotDeleteStoredItemsAsync()
    {
        const string page2Url = "https://api.github.com/repos/owner/repo/pulls?state=open&per_page=100&page=2";

        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prPage1Client = CreateClient(HttpStatusCode.OK, PR_PAGE1_JSON, linkUrl: page2Url);
        using HttpClient prPage2Client = CreateClient(HttpStatusCode.NotFound);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prPage1Client, prPage2Client, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.DidNotReceive()
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenIssueListingSecondPageFailsWithNotFound_DoesNotDeleteStoredItemsAsync()
    {
        const string issuePage2Url = "https://api.github.com/repos/owner/repo/issues?state=open&per_page=100&page=2";

        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issuePage1Client = CreateClient(HttpStatusCode.OK, OPEN_ISSUE_JSON, linkUrl: issuePage2Url);
        using HttpClient issuePage2Client = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub")
            .Returns(repoClient, prClient, issuePage1Client, issuePage2Client);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.DidNotReceive()
            .RemoveItemsForRepositoriesAsync(
                repositories: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithPaginatedPullRequests_ProcessesBothPagesAsync()
    {
        const string page2Url = "https://api.github.com/repos/owner/repo/pulls?state=open&per_page=100&page=2";

        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prPage1Client = CreateClient(HttpStatusCode.OK, PR_PAGE1_JSON, linkUrl: page2Url);
        using HttpClient prPage2Client = CreateClient(HttpStatusCode.OK, PR_PAGE2_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prPage1Client, prPage2Client, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 10),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 11),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithMultipleDiscoveredRepos_ScansEachRepoAsync()
    {
        const string repo2 = "owner/repo2";

        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, TWO_REPOS_JSON);
        using HttpClient prClient1 = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient1 = CreateClient(HttpStatusCode.OK, OPEN_ISSUE_JSON);
        using HttpClient prClient2 = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient2 = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub")
            .Returns(repoClient, prClient1, issueClient1, prClient2, issueClient2);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Is<GitHubNotification>(n => n.Repository.FullName == REPO),
                details: Arg.Is<IssueDetails>(d => d.Number == 20),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Is<GitHubNotification>(n => n.Repository.FullName == repo2),
                details: Arg.Any<IssueDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenAllowedOwnerMatches_ScansRepoAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { AllowedOwners = [OWNER] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Is<GitHubNotification>(n => n.Repository.FullName == REPO),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 1),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenRepoDiscoveryApiFails_DoesNotCallUpdateActiveReposAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.InternalServerError);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._activeRepoTracker.DidNotReceive()
            .UpdateActiveReposAsync(
                activeRepos: Arg.Any<System.Collections.Generic.IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenSecondPageOfRepoDiscoveryFails_DoesNotCallUpdateActiveReposAsync()
    {
        const string page2Url = "https://api.github.com/repos?page=2";

        using HttpClient repoPage1Client = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON, linkUrl: page2Url);
        using HttpClient repoPage2Client = CreateClient(HttpStatusCode.InternalServerError);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoPage1Client, repoPage2Client);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._activeRepoTracker.DidNotReceive()
            .UpdateActiveReposAsync(
                activeRepos: Arg.Any<System.Collections.Generic.IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    // GitHub's real Link header always advertises https://api.github.com, even when the request was
    // routed through a proxy configured as the client's BaseAddress. Following that absolute URL
    // verbatim would send the next-page request straight past the proxy, re-using an Authorization
    // header that is only valid against it. The next-page request must stay on the client's own
    // BaseAddress regardless of what host the Link header names.
    [Fact]
    public async Task ScanAsync_WhenLinkHeaderNamesAForeignHost_RequestsNextPageFromClientBaseAddressAsync()
    {
        const string foreignHostNextPageUrl = "https://foreign-host.example/user/repos?page=2";

        using HttpClient repoPage1Client = CreateClient(
            HttpStatusCode.OK,
            USER_REPOS_JSON,
            linkUrl: foreignHostNextPageUrl
        );
        (HttpClient repoPage2Client, FixedResponseHandler repoPage2Handler) = HttpClientTestFactory.CreateWithHandler(
            HttpStatusCode.OK,
            EMPTY_JSON
        );

        using (repoPage2Client)
        {
            this._httpClientFactory.CreateClient("GitHub").Returns(repoPage1Client, repoPage2Client);

            WorkItemScanner scanner = this.CreateScanner();

            await scanner.ScanAsync(this.CancellationToken());

            Uri? requestUri = repoPage2Handler.LastRequestUri;
            Assert.NotNull(requestUri);
            Assert.Equal(expected: "api.github.com", actual: requestUri.Host);
        }
    }

    [Fact]
    public async Task ScanAsync_WithDiscoveredRepos_CallsUpdateActiveReposWithRepoListAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._activeRepoTracker.Received(1)
            .UpdateActiveReposAsync(
                activeRepos: Arg.Is<System.Collections.Generic.IReadOnlyList<string>>(r =>
                    r.Count == 1 && r[0] == REPO
                ),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithDiscoveredRepos_ReconcilesRenamesWithTheirRepositoryIdsAsync()
    {
        const string userReposWithIdJson = """
            [{
              "id": 42,
              "full_name": "owner/repo",
              "archived": false,
              "disabled": false,
              "permissions": {"push": true}
            }]
            """;

        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, userReposWithIdJson);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._renameReconciler.Received(1)
            .ReconcileAsync(
                discovered: Arg.Is<IReadOnlyList<RepositoryIdentity>>(r =>
                    r.Count == 1 && r[0].Repository == REPO && r[0].RepositoryId == 42
                ),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenNoReposDiscovered_DoesNotCallUpdateActiveReposAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._activeRepoTracker.DidNotReceive()
            .UpdateActiveReposAsync(
                activeRepos: Arg.Any<System.Collections.Generic.IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenRepoIsArchived_DoesNotCallUpdateActiveReposAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, ARCHIVED_REPO_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._activeRepoTracker.DidNotReceive()
            .UpdateActiveReposAsync(
                activeRepos: Arg.Any<System.Collections.Generic.IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithSuccessfulScan_CallsCloseStaleItemsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, OPEN_ISSUE_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.Received(1)
            .CloseStaleItemsForRepoAsync(
                repository: REPO,
                activePullRequestNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 1 && l[0] == 1),
                activeIssueNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 1 && l[0] == 20),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenPrScanFails_DoesNotCallCloseStaleItemsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.InternalServerError);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, OPEN_ISSUE_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.DidNotReceive()
            .CloseStaleItemsForRepoAsync(
                repository: Arg.Any<string>(),
                activePullRequestNumbers: Arg.Any<IReadOnlyList<int>>(),
                activeIssueNumbers: Arg.Any<IReadOnlyList<int>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WhenIssueScanFails_DoesNotCallCloseStaleItemsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.InternalServerError);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.DidNotReceive()
            .CloseStaleItemsForRepoAsync(
                repository: Arg.Any<string>(),
                activePullRequestNumbers: Arg.Any<IReadOnlyList<int>>(),
                activeIssueNumbers: Arg.Any<IReadOnlyList<int>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithStuckBotPr_CallsUpdateWithSecurityPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_STUCK_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions { PullRequests = new() { AdoptionRules = [rule] } },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 30),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithStuckBotPrAndLabelPriorityAboveRulePriority_CallsUpdateWithLabelPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_STUCK_SECURITY_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
            Priority = WorkPriority.HIGH,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions { PullRequests = new() { AdoptionRules = [rule] } },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 36),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithStuckBotPrAndRulePriorityAboveLabelPriority_CallsUpdateWithRulePriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_STUCK_URGENT_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
            Priority = WorkPriority.SECURITY,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions { PullRequests = new() { AdoptionRules = [rule] } },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 37),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithStuckBotPr_PersistsAsAdoptedAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_STUCK_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions { PullRequests = new() { AdoptionRules = [rule] } },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 30),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Is<bool?>(true),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithOrdinaryPullRequest_PersistsAsNotAdoptedAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 1),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Is<bool?>(false),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithAssignedPullRequest_PersistsAssigneesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_ASSIGNEES_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d =>
                    d.Number == 60 && d.Assignees.Count == 2 && d.Assignees[0] == "octocat" && d.Assignees[1] == "hubot"
                ),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Is<bool?>(false),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithAssignedIssue_PersistsAssigneesAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, ISSUE_WITH_ASSIGNEES_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<IssueDetails>(d =>
                    d.Number == 61 && d.Assignees.Count == 1 && d.Assignees[0] == "octocat"
                ),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithRecentBotPr_DoesNotCallUpdateWithSecurityPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_RECENT_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions { PullRequests = new() { AdoptionRules = [rule] } },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithBotPrWrongBranch_DoesNotCallUpdateWithSecurityPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_WRONG_BRANCH_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions { PullRequests = new() { AdoptionRules = [rule] } },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithBotPrAndNoRulesConfigured_DoesNotCallUpdateWithSecurityPriorityAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_STUCK_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithEmptyRepo_CallsCloseStaleItemsWithEmptyListsAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        WorkItemScanner scanner = this.CreateScanner();

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.Received(1)
            .CloseStaleItemsForRepoAsync(
                repository: REPO,
                activePullRequestNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 0),
                activeIssueNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 0),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithFilteredOutPr_StillIncludesItInActiveListForReconciliationAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, PR_WITH_UNRELATED_LABEL_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        GitHubOptions options = new() { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } };

        WorkItemScanner scanner = this.CreateScanner(options);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._workItemRepository.Received(1)
            .CloseStaleItemsForRepoAsync(
                repository: REPO,
                activePullRequestNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 1 && l[0] == 6),
                activeIssueNumbers: Arg.Is<IReadOnlyList<int>>(l => l.Count == 0),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithStuckBotPrAndActiveLabelFilter_CallsUpdateBypassingLabelFilterAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_STUCK_NO_LABELS_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions
            {
                LabelFilter = ["AI-Work"],
                PullRequests = new() { AdoptionRules = [rule] },
            },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 33),
                priority: WorkPriority.SECURITY,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithRecentBotPrAndActiveLabelFilter_CallsUpdateWithDefaultPriorityBypassingLabelFilterAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, BOT_PR_RECENT_NO_LABELS_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
            DefaultPriority = WorkPriority.LOW,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions
            {
                LabelFilter = ["AI-Work"],
                PullRequests = new() { AdoptionRules = [rule] },
            },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.Received(1)
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Is<PullRequestDetails>(d => d.Number == 34),
                priority: WorkPriority.LOW,
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ScanAsync_WithNonAdoptedBotPrAndActiveLabelFilter_DoesNotCallUpdateAsync()
    {
        using HttpClient repoClient = CreateClient(HttpStatusCode.OK, USER_REPOS_JSON);
        using HttpClient prClient = CreateClient(HttpStatusCode.OK, UNRELATED_BOT_PR_STUCK_NO_LABELS_JSON);
        using HttpClient issueClient = CreateClient(HttpStatusCode.OK, EMPTY_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(repoClient, prClient, issueClient);

        BotPrRule rule = new()
        {
            Author = "app/github-actions[bot]",
            BranchPrefix = "depends/",
            TimeoutHours = 24,
        };
        GitHubOptions options = new()
        {
            Filter = new GitHubFilterOptions
            {
                LabelFilter = ["AI-Work"],
                PullRequests = new() { AdoptionRules = [rule] },
            },
        };

        WorkItemScanner scanner = this.CreateScanner(options: options, timeProvider: MockDateTimeSources.Past);

        await scanner.ScanAsync(this.CancellationToken());

        await this
            ._notificationStateTracker.DidNotReceive()
            .UpdateStateAsync(
                notification: Arg.Any<GitHubNotification>(),
                details: Arg.Any<PullRequestDetails>(),
                priority: Arg.Any<WorkPriority>(),
                isOnHold: Arg.Any<bool>(),
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }
}
