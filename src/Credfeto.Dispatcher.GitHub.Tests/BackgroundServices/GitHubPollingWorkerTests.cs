using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.BackgroundServices;
using Credfeto.Dispatcher.GitHub.Configuration;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.GitHub.Services;
using Credfeto.Dispatcher.GitHub.Tests.Helpers;
using FunFair.Test.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests.BackgroundServices;

public sealed class GitHubPollingWorkerTests : TestBase
{
    private readonly INotificationFilter _filter;
    private readonly ILogger<GitHubPollingWorker> _logger;
    private readonly INotificationStateTracker _stateTracker;

    public GitHubPollingWorkerTests()
    {
        this._filter = GetSubstitute<INotificationFilter>();
        this._stateTracker = GetSubstitute<INotificationStateTracker>();
        this._logger = GetSubstitute<ILogger<GitHubPollingWorker>>();
        this._logger.MockLoggerIsEnabled();
    }

    private static GitHubNotification BuildPrNotification(string reason)
    {
        return new GitHubNotification(
            Id: "1",
            Reason: reason,
            Subject: new NotificationSubject(
                Title: "Test PR",
                Url: new Uri("https://api.github.com/repos/owner/repo/pulls/42"),
                Type: "PullRequest"
            ),
            Repository: new NotificationRepository(
                FullName: "owner/repo",
                Url: new Uri("https://github.com/owner/repo")
            ),
            UpdatedAt: new DateTimeOffset(
                year: 2024,
                month: 1,
                day: 1,
                hour: 0,
                minute: 0,
                second: 0,
                offset: TimeSpan.Zero
            ),
            Unread: true
        );
    }

    private static GitHubNotification BuildIssueNotification()
    {
        return new GitHubNotification(
            Id: "2",
            Reason: "mention",
            Subject: new NotificationSubject(
                Title: "Test Issue",
                Url: new Uri("https://api.github.com/repos/owner/repo/issues/10"),
                Type: "Issue"
            ),
            Repository: new NotificationRepository(
                FullName: "owner/repo",
                Url: new Uri("https://github.com/owner/repo")
            ),
            UpdatedAt: new DateTimeOffset(
                year: 2024,
                month: 1,
                day: 1,
                hour: 0,
                minute: 0,
                second: 0,
                offset: TimeSpan.Zero
            ),
            Unread: true
        );
    }

    private static ItemRepository BuildTestRepository()
    {
        return new ItemRepository(Owner: "owner", Name: "repo", Url: new Uri("https://github.com/owner/repo"));
    }

    private static LastNotification BuildTestLastNotification(string id)
    {
        return new LastNotification(
            Id: id,
            Timestamp: new DateTimeOffset(
                year: 2024,
                month: 1,
                day: 1,
                hour: 0,
                minute: 0,
                second: 0,
                offset: TimeSpan.Zero
            )
        );
    }

    private static PullRequestDetails BuildPrDetails(
        string status = "Open",
        IReadOnlyList<string>? labels = null,
        string? author = null,
        IReadOnlyList<string>? commitAuthors = null,
        IReadOnlyList<LinkedItem>? linkedItems = null
    )
    {
        return new PullRequestDetails(
            Number: 42,
            Title: "Test PR",
            Status: status,
            HtmlUrl: new Uri("https://github.com/owner/repo/pull/42"),
            Assignees: [],
            Labels: labels ?? [],
            Body: null,
            Comments: [],
            Reviews: [],
            Runs: [],
            LinkedItems: linkedItems ?? [],
            Repository: BuildTestRepository(),
            LastNotification: BuildTestLastNotification("1"),
            Author: author,
            CommitAuthors: commitAuthors ?? [],
            HasDetail: true
        );
    }

    private static IssueDetails BuildIssueDetails(string status = "Open")
    {
        return new IssueDetails(
            Number: 10,
            Title: "Test Issue",
            Status: status,
            HtmlUrl: new Uri("https://github.com/owner/repo/issues/10"),
            Assignees: [],
            Labels: [],
            LinkedPullRequestUrl: null,
            Repository: BuildTestRepository(),
            LastNotification: BuildTestLastNotification("2")
        );
    }

    private GitHubPollingWorker CreateWorker(
        INotificationPoller poller,
        IPullRequestDetailFetcher fetcher,
        IIssueDetailFetcher? issueFetcher = null,
        IModifiedIssueMentionPoller? mentionPoller = null,
        GitHubOptions? options = null
    )
    {
        IOptions<GitHubOptions> workerOptions = Options.Create(
            options ?? new GitHubOptions { PollIntervalSeconds = 30 }
        );

        WorkItemRefresher refresher = new(
            pullRequestDetailFetcher: fetcher,
            issueDetailFetcher: issueFetcher ?? new FakeIssueFetcher(result: null),
            notificationStateTracker: this._stateTracker,
            checkTracker: new PullRequestCheckTracker(TimeProvider.System),
            renameReconciler: GetSubstitute<IRepositoryRenameReconciler>(),
            options: workerOptions,
            timeProvider: TimeProvider.System,
            logger: this.GetTypedLogger<WorkItemRefresher>()
        );

        return new GitHubPollingWorker(
            poller: poller,
            modifiedIssueMentionPoller: mentionPoller ?? new FakeMentionPoller(),
            notificationFilter: this._filter,
            workItemRefresher: refresher,
            options: workerOptions,
            logger: this._logger
        );
    }

    private async Task RunWorkerAsync(
        INotificationPoller poller,
        IPullRequestDetailFetcher fetcher,
        IIssueDetailFetcher? issueFetcher = null,
        IModifiedIssueMentionPoller? mentionPoller = null,
        GitHubOptions? options = null
    )
    {
        CancellationToken token = TestContext.Current.CancellationToken;

        using GitHubPollingWorker worker = this.CreateWorker(
            poller: poller,
            fetcher: fetcher,
            issueFetcher: issueFetcher,
            mentionPoller: mentionPoller,
            options: options
        );
        await worker.StartAsync(token);
        await Task.Delay(millisecondsDelay: 200, cancellationToken: token);
        await worker.StopAsync(token);
    }

    [Fact]
    public async Task PullRequestWhenProcessedUpdatesStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");
        PullRequestDetails details = BuildPrDetails();

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(poller: new FakePoller([notification]), fetcher: new FakeFetcher(details));

        await this
            ._stateTracker.Received(1)
            .UpdateStateAsync(
                notification: notification,
                details: details,
                priority: WorkPriority.UNKNOWN,
                isOnHold: false,
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task PullRequestWhenFetcherReturnsNullDoesNotUpdateStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(poller: new FakePoller([notification]), fetcher: new FakeFetcher(result: null));

        Assert.Empty(this._stateTracker.ReceivedCalls());
    }

    [Fact]
    public async Task IssueWhenProcessedUpdatesStateAsync()
    {
        GitHubNotification notification = BuildIssueNotification();
        IssueDetails details = BuildIssueDetails();

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(
            poller: new FakePoller([notification]),
            fetcher: new FakeFetcher(result: null),
            issueFetcher: new FakeIssueFetcher(details)
        );

        await this
            ._stateTracker.Received(1)
            .UpdateStateAsync(
                notification: notification,
                details: details,
                priority: WorkPriority.UNKNOWN,
                isOnHold: false,
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task FilteredNotificationDoesNotUpdateStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");

        this._filter.ShouldProcess(notification).Returns(false);

        await this.RunWorkerAsync(poller: new FakePoller([notification]), fetcher: new FakeFetcher(result: null));

        Assert.Empty(this._stateTracker.ReceivedCalls());
    }

    [Fact]
    public async Task PullRequestFailingOwnLabelFilterButResolvingOwnAssignedIssueUpdatesStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");
        LinkedItem linkedIssue = new(Number: 442, Labels: ["AI-Work"], Assignees: ["dnyw4l3n13"]);
        PullRequestDetails details = BuildPrDetails(
            labels: ["auto-pr"],
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13"],
            linkedItems: [linkedIssue]
        );

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(
            poller: new FakePoller([notification]),
            fetcher: new FakeFetcher(details),
            options: new GitHubOptions { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } }
        );

        await this
            ._stateTracker.Received(1)
            .UpdateStateAsync(
                notification: notification,
                details: details,
                priority: WorkPriority.UNKNOWN,
                isOnHold: false,
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task PullRequestWithLinkedIssueAssignedToSomeoneElseDoesNotUpdateStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");
        LinkedItem linkedIssue = new(Number: 442, Labels: ["AI-Work"], Assignees: ["someone-else"]);
        PullRequestDetails details = BuildPrDetails(
            labels: ["auto-pr"],
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13"],
            linkedItems: [linkedIssue]
        );

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(
            poller: new FakePoller([notification]),
            fetcher: new FakeFetcher(details),
            options: new GitHubOptions { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } }
        );

        Assert.Empty(this._stateTracker.ReceivedCalls());
    }

    [Fact]
    public async Task PullRequestWithCommitsFromSomeoneElseDoesNotUpdateStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");
        LinkedItem linkedIssue = new(Number: 442, Labels: ["AI-Work"], Assignees: ["dnyw4l3n13"]);
        PullRequestDetails details = BuildPrDetails(
            labels: ["auto-pr"],
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13", "someone-else"],
            linkedItems: [linkedIssue]
        );

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(
            poller: new FakePoller([notification]),
            fetcher: new FakeFetcher(details),
            options: new GitHubOptions { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } }
        );

        Assert.Empty(this._stateTracker.ReceivedCalls());
    }

    [Fact]
    public async Task PullRequestWithLinkedIssueFailingLabelFilterDoesNotUpdateStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");
        LinkedItem linkedIssue = new(Number: 442, Labels: ["bug"], Assignees: ["dnyw4l3n13"]);
        PullRequestDetails details = BuildPrDetails(
            labels: ["auto-pr"],
            author: "dnyw4l3n13",
            commitAuthors: ["dnyw4l3n13"],
            linkedItems: [linkedIssue]
        );

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(
            poller: new FakePoller([notification]),
            fetcher: new FakeFetcher(details),
            options: new GitHubOptions { Filter = new GitHubFilterOptions { LabelFilter = ["AI-Work"] } }
        );

        Assert.Empty(this._stateTracker.ReceivedCalls());
    }

    [Fact]
    public async Task ClosedPullRequestWhenProcessedUpdatesStateAsync()
    {
        GitHubNotification notification = BuildPrNotification("subscribed");
        PullRequestDetails details = BuildPrDetails(status: "Closed");

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(poller: new FakePoller([notification]), fetcher: new FakeFetcher(details));

        await this
            ._stateTracker.Received(1)
            .UpdateStateAsync(
                notification: notification,
                details: details,
                priority: WorkPriority.UNKNOWN,
                isOnHold: false,
                isAdopted: Arg.Any<bool?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ClosedIssueWhenProcessedUpdatesStateAsync()
    {
        GitHubNotification notification = BuildIssueNotification();
        IssueDetails details = BuildIssueDetails(status: "Closed");

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(
            poller: new FakePoller([notification]),
            fetcher: new FakeFetcher(result: null),
            issueFetcher: new FakeIssueFetcher(details)
        );

        await this
            ._stateTracker.Received(1)
            .UpdateStateAsync(
                notification: notification,
                details: details,
                priority: WorkPriority.UNKNOWN,
                isOnHold: false,
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task MentionNotificationsWhenEnabledUpdatesStateAsync()
    {
        GitHubNotification notification = BuildIssueNotification();
        IssueDetails details = BuildIssueDetails();

        this._filter.ShouldProcess(notification).Returns(true);

        await this.RunWorkerAsync(
            poller: new FakePoller([]),
            fetcher: new FakeFetcher(result: null),
            issueFetcher: new FakeIssueFetcher(details),
            mentionPoller: new FakeMentionPoller([notification])
        );

        await this
            ._stateTracker.Received(1)
            .UpdateStateAsync(
                notification: notification,
                details: details,
                priority: WorkPriority.UNKNOWN,
                isOnHold: false,
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("\"new-etag\"")]
    [InlineData(null)]
    public async Task CommitsCandidateETagAfterNotificationsAreProcessedAsync(string? candidateETag)
    {
        GitHubNotification notification = BuildPrNotification("mention");
        PullRequestDetails details = BuildPrDetails();

        this._filter.ShouldProcess(notification).Returns(true);

        FakePoller poller = new([notification], candidateETag: candidateETag);

        await this.RunWorkerAsync(poller: poller, fetcher: new FakeFetcher(details));

        Assert.Equal(expected: candidateETag, actual: poller.CommittedETag);
    }

    [Fact]
    public async Task DoesNotCommitETagWhenProcessingNotificationThrowsAsync()
    {
        GitHubNotification notification = BuildPrNotification("mention");

        this._filter.ShouldProcess(notification).Returns(true);

        FakePoller poller = new([notification], candidateETag: "\"new-etag\"");

        await this.RunWorkerAsync(poller: poller, fetcher: new FakeThrowingFetcher());

        Assert.Null(poller.CommittedETag);
    }

    [Fact]
    public async Task ContinuesPollingWhenPollerThrowsOperationCanceledExceptionWithoutShutdownAsync()
    {
        TaskCompletionSource polledAgain = new();
        int pollCount = 0;
        FakeCallbackPoller poller = new(_ =>
        {
            if (Interlocked.Increment(ref pollCount) >= 2)
            {
                polledAgain.TrySetResult();
            }

            return ValueTask.FromException<NotificationPollResult>(new OperationCanceledException());
        });

        CancellationToken token = TestContext.Current.CancellationToken;

        using GitHubPollingWorker worker = this.CreateWorker(
            poller: poller,
            fetcher: new FakeFetcher(result: null),
            options: new GitHubOptions { PollIntervalSeconds = 1 }
        );
        await worker.StartAsync(token);
        await polledAgain.Task.WaitAsync(timeout: TimeSpan.FromSeconds(5), cancellationToken: token);
        await worker.StopAsync(token);

        Assert.Contains(this._logger.LoggedErrors(), exception => exception is OperationCanceledException);
    }

    [Fact]
    public async Task StopsWhenStoppingTokenIsCancelledDuringPollAsync()
    {
        TaskCompletionSource pollStarted = new();
        FakeCallbackPoller poller = new(cancellationToken =>
        {
            pollStarted.TrySetResult();

            return WaitForCancellationAsync(cancellationToken);
        });

        CancellationToken token = TestContext.Current.CancellationToken;

        using GitHubPollingWorker worker = this.CreateWorker(poller: poller, fetcher: new FakeFetcher(result: null));
        await worker.StartAsync(token);
        await pollStarted.Task.WaitAsync(timeout: TimeSpan.FromSeconds(5), cancellationToken: token);
        await worker.StopAsync(token);

        Assert.True(worker.ExecuteTask?.IsCompletedSuccessfully, "Expected the poll loop to exit cleanly on shutdown");
        Assert.Empty(this._logger.LoggedErrors());
        Assert.Equal(expected: 1, actual: poller.PollCount);
    }

    private static async ValueTask<NotificationPollResult> WaitForCancellationAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(millisecondsDelay: Timeout.Infinite, cancellationToken: cancellationToken);

        return new NotificationPollResult(Notifications: [], CandidateETag: null);
    }

    private sealed class FakeMentionPoller : IModifiedIssueMentionPoller
    {
        private readonly IReadOnlyList<GitHubNotification> _notifications;

        public FakeMentionPoller(IReadOnlyList<GitHubNotification>? notifications = null)
        {
            this._notifications = notifications ?? [];
        }

        public ValueTask<IReadOnlyList<GitHubNotification>> PollAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(this._notifications);
        }
    }

    private sealed class FakePoller : INotificationPoller
    {
        private readonly string? _candidateETag;
        private readonly IReadOnlyList<GitHubNotification> _notifications;

        public FakePoller(IReadOnlyList<GitHubNotification> notifications, string? candidateETag = null)
        {
            this._notifications = notifications;
            this._candidateETag = candidateETag;
        }

        public string? CommittedETag { get; private set; }

        public ValueTask<NotificationPollResult> PollAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(
                new NotificationPollResult(Notifications: this._notifications, CandidateETag: this._candidateETag)
            );
        }

        public ValueTask CommitETagAsync(string candidateETag, CancellationToken cancellationToken)
        {
            this.CommittedETag = candidateETag;

            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeCallbackPoller : INotificationPoller
    {
        private readonly Func<CancellationToken, ValueTask<NotificationPollResult>> _onPoll;
        private int _pollCount;

        public FakeCallbackPoller(Func<CancellationToken, ValueTask<NotificationPollResult>> onPoll)
        {
            this._onPoll = onPoll;
        }

        public int PollCount => this._pollCount;

        public ValueTask<NotificationPollResult> PollAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref this._pollCount);

            return this._onPoll(cancellationToken);
        }

        public ValueTask CommitETagAsync(string candidateETag, CancellationToken cancellationToken)
        {
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeFetcher : IPullRequestDetailFetcher
    {
        private readonly PullRequestDetails? _result;

        public FakeFetcher(PullRequestDetails? result)
        {
            this._result = result;
        }

        public ValueTask<PullRequestDetails?> FetchAsync(
            GitHubNotification notification,
            CancellationToken cancellationToken
        )
        {
            return ValueTask.FromResult(this._result);
        }
    }

    private sealed class FakeThrowingFetcher : IPullRequestDetailFetcher
    {
        public ValueTask<PullRequestDetails?> FetchAsync(
            GitHubNotification notification,
            CancellationToken cancellationToken
        )
        {
            throw new InvalidOperationException("Simulated processing failure");
        }
    }

    private sealed class FakeIssueFetcher : IIssueDetailFetcher
    {
        private readonly IssueDetails? _result;

        public FakeIssueFetcher(IssueDetails? result)
        {
            this._result = result;
        }

        public ValueTask<IssueDetails?> FetchAsync(GitHubNotification notification, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(this._result);
        }
    }
}
