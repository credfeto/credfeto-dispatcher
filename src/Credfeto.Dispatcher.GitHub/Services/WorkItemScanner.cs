using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Configuration;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.GitHub.Models;
using Credfeto.Dispatcher.GitHub.Services.LoggingExtensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Credfeto.Dispatcher.GitHub.Services;

public sealed class WorkItemScanner : IWorkItemScanner
{
    private readonly IReadOnlyList<string> _activeLabelFilter;
    private readonly IActiveRepoTracker _activeRepoTracker;
    private readonly PullRequestCheckTracker _checkTracker;
    private readonly IFeedFreshnessStore _feedFreshnessStore;
    private readonly GitHubRepoHelper _helper;
    private readonly ILogger<WorkItemScanner> _logger;
    private readonly INotificationStateTracker _notificationStateTracker;
    private readonly GitHubOptions _options;
    private readonly IPullRequestDetailFetcher _pullRequestDetailFetcher;
    private readonly IRepositoryRenameReconciler _renameReconciler;
    private readonly TimeProvider _timeProvider;
    private readonly IWorkItemRepository _workItemRepository;

    public WorkItemScanner(
        GitHubRepoHelper helper,
        IActiveRepoTracker activeRepoTracker,
        INotificationStateTracker notificationStateTracker,
        IWorkItemRepository workItemRepository,
        IPullRequestDetailFetcher pullRequestDetailFetcher,
        PullRequestCheckTracker checkTracker,
        IFeedFreshnessStore feedFreshnessStore,
        IRepositoryRenameReconciler renameReconciler,
        IOptions<GitHubOptions> options,
        TimeProvider timeProvider,
        ILogger<WorkItemScanner> logger
    )
    {
        this._renameReconciler = renameReconciler;
        this._checkTracker = checkTracker;
        this._feedFreshnessStore = feedFreshnessStore;
        this._helper = helper;
        this._activeRepoTracker = activeRepoTracker;
        this._notificationStateTracker = notificationStateTracker;
        this._workItemRepository = workItemRepository;
        this._pullRequestDetailFetcher = pullRequestDetailFetcher;
        this._options = options.Value;
        this._activeLabelFilter = LinkedIssueTrust.ActiveLabelFilter(this._options.Filter.LabelFilter);
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    public async Task ScanAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset scanStart = this._timeProvider.GetUtcNow();

        (
            bool discoveryComplete,
            IReadOnlyList<string> repos,
            IReadOnlyList<string> inactiveRepos,
            IReadOnlyList<RepositoryIdentity> identities
        ) = await this._helper.DiscoverReposAsync(
            shouldInclude: this.ShouldIncludeRepo,
            cancellationToken: cancellationToken
        );

        if (inactiveRepos.Count > 0)
        {
            this._logger.LogRemovingItemsForInactiveRepos(count: inactiveRepos.Count);
            await this._workItemRepository.RemoveItemsForRepositoriesAsync(
                repositories: inactiveRepos,
                cancellationToken: cancellationToken
            );
        }

        if (!discoveryComplete || repos.Count == 0)
        {
            this._logger.LogNoReposDiscovered();

            return;
        }

        await this._activeRepoTracker.UpdateActiveReposAsync(activeRepos: repos, cancellationToken: cancellationToken);

        // Moves anything stored under a repository's old name before the repositories are scanned under the new one.
        await this._renameReconciler.ReconcileAsync(discovered: identities, cancellationToken: cancellationToken);

        this._logger.LogDiscoveredRepos(count: repos.Count);

        bool allReposScanned = true;

        foreach (string repo in repos)
        {
            allReposScanned &= await this.ScanRepoAsync(repo: repo, cancellationToken: cancellationToken);
        }

        // The safety net: a complete scan is a full sync as of when it started, even if the event poller is down.
        if (allReposScanned)
        {
            await this._feedFreshnessStore.RecordSyncAsync(syncedAt: scanStart, cancellationToken: cancellationToken);
        }

        this._logger.LogScanComplete();
    }

    private bool ShouldIncludeRepo(ApiUserRepo repo)
    {
        if (repo.Archived || repo.Disabled)
        {
            this._logger.LogRepoSkippedInactive(repo.FullName);

            return false;
        }

        if (repo.Permissions?.Push != true)
        {
            this._logger.LogRepoSkippedNoPushPermission(repo.FullName);

            return false;
        }

        return this.PassesRepoFilter(repo.FullName);
    }

    private bool PassesRepoFilter(string fullName)
    {
        if (this._options.Filter.AllowedOwners.Count > 0)
        {
            string owner = GetOwner(fullName);

            if (!this._options.Filter.AllowedOwners.Any(o => StringComparer.OrdinalIgnoreCase.Equals(o, owner)))
            {
                this._logger.LogRepoSkippedOwnerFilter(repo: fullName, owner: owner);

                return false;
            }
        }

        if (this._options.Filter.ExcludedRepos.Count > 0)
        {
            if (this._options.Filter.ExcludedRepos.Any(r => StringComparer.OrdinalIgnoreCase.Equals(r, fullName)))
            {
                this._logger.LogRepoSkippedExcludedRepoFilter(repo: fullName);

                return false;
            }
        }

        return true;
    }

    private static string GetOwner(string fullName)
    {
        int slash = fullName.IndexOf(value: '/', comparisonType: StringComparison.Ordinal);

        return slash >= 0 ? fullName[..slash] : fullName;
    }

    private async Task<bool> ScanRepoAsync(string repo, CancellationToken cancellationToken)
    {
        this._logger.LogScanningRepo(repo: repo);

        (IReadOnlyList<int>? activePrNumbers, bool prConfirmedGone) = await this.ScanPullRequestsAsync(
            repo: repo,
            cancellationToken: cancellationToken
        );
        (IReadOnlyList<int>? activeIssueNumbers, bool issueConfirmedGone) = await this.ScanIssuesAsync(
            repo: repo,
            cancellationToken: cancellationToken
        );

        if (activePrNumbers is not null)
        {
            this._checkTracker.RetainOnly(repo: repo, openNumbers: activePrNumbers);
        }

        if (activePrNumbers is not null && activeIssueNumbers is not null)
        {
            await this._workItemRepository.CloseStaleItemsForRepoAsync(
                repository: repo,
                activePullRequestNumbers: activePrNumbers,
                activeIssueNumbers: activeIssueNumbers,
                cancellationToken: cancellationToken
            );

            return true;
        }

        if (prConfirmedGone || issueConfirmedGone)
        {
            this._logger.LogRepoConfirmedGone(repo: repo);
            this._checkTracker.RetainOnly(repo: repo, openNumbers: []);
            await this._workItemRepository.RemoveItemsForRepositoriesAsync(
                repositories: [repo],
                cancellationToken: cancellationToken
            );

            return true;
        }

        this._logger.LogRepoScanFailed(repo: repo);

        return false;
    }

    private static bool IsGoneStatus(HttpStatusCode? status)
    {
        return status is HttpStatusCode.NotFound or HttpStatusCode.Gone;
    }

    private async Task<(IReadOnlyList<int>? ActiveNumbers, bool RepoConfirmedGone)> ScanPullRequestsAsync(
        string repo,
        CancellationToken cancellationToken
    )
    {
        string? url = $"repos/{repo}/pulls?state=open&per_page=100";
        List<int> activePrNumbers = [];
        bool isFirstPage = true;

        while (url is not null)
        {
            (IReadOnlyList<ApiPullRequest>? items, string? nextUrl, HttpStatusCode? failureStatus) =
                await this._helper.GetPagedAsync(
                    url: url,
                    jsonTypeInfo: NotificationSerializerContext.Default.ApiPullRequestArray,
                    cancellationToken: cancellationToken
                );

            if (items is null)
            {
                return (null, isFirstPage && IsGoneStatus(failureStatus));
            }

            foreach (ApiPullRequest pr in items)
            {
                await this.ProcessScannedPullRequestAsync(
                    pr: pr,
                    repo: repo,
                    activePrNumbers: activePrNumbers,
                    cancellationToken: cancellationToken
                );
            }

            url = nextUrl;
            isFirstPage = false;
        }

        return (activePrNumbers, false);
    }

    private async Task<(IReadOnlyList<int>? ActiveNumbers, bool RepoConfirmedGone)> ScanIssuesAsync(
        string repo,
        CancellationToken cancellationToken
    )
    {
        string? url = $"repos/{repo}/issues?state=open&per_page=100";
        List<int> activeIssueNumbers = [];
        bool isFirstPage = true;

        while (url is not null)
        {
            (IReadOnlyList<ApiIssue>? items, string? nextUrl, HttpStatusCode? failureStatus) =
                await this._helper.GetPagedAsync(
                    url: url,
                    jsonTypeInfo: NotificationSerializerContext.Default.ApiIssueArray,
                    cancellationToken: cancellationToken
                );

            if (items is null)
            {
                // Checked ahead of IsGoneStatus: for the issues endpoint, 410 Gone on the first page means
                // issues are disabled for the repo, not that the repo itself is gone - IsGoneStatus treats
                // Gone as repo-confirmed-gone, which does not apply here.
                if (isFirstPage && failureStatus == HttpStatusCode.Gone)
                {
                    this._logger.LogIssuesDisabledForRepo(repo: repo);

                    return (activeIssueNumbers, false);
                }

                return (null, isFirstPage && IsGoneStatus(failureStatus));
            }

            foreach (ApiIssue issue in items)
            {
                if (issue.PullRequest is not null)
                {
                    continue;
                }

                activeIssueNumbers.Add(issue.Number);

                await this.ProcessFilteredIssueAsync(issue: issue, repo: repo, cancellationToken: cancellationToken);
            }

            url = nextUrl;
            isFirstPage = false;
        }

        return (activeIssueNumbers, false);
    }

    private async Task ProcessScannedPullRequestAsync(
        ApiPullRequest pr,
        string repo,
        List<int> activePrNumbers,
        CancellationToken cancellationToken
    )
    {
        activePrNumbers.Add(pr.Number);

        IReadOnlyList<string> labelNames = [.. pr.Labels.Select(l => l.Name)];

        PullRequestEligibility eligibility = await this.ResolvePullRequestEligibilityAsync(
            pr: pr,
            repo: repo,
            labelNames: labelNames,
            cancellationToken: cancellationToken
        );

        if (!eligibility.Allowed || pr.HtmlUrl is not { } prHtmlUrl)
        {
            this._checkTracker.Remove(repo: repo, number: pr.Number);

            return;
        }

        WorkPriority priority = LinkedIssueTrust.ElevatePriority(
            this.CalculatePullRequestPriority(pr: pr, labelNames: labelNames),
            eligibility.TrustedLinkedIssue
        );

        bool isOnHold = LabelParser.IsOnHold(labels: labelNames, noWorkFilter: this._options.Filter.NoWorkFilter);
        string status = pr.Draft ? "Draft" : "Open";

        await this._notificationStateTracker.UpdateStateAsync(
            notification: BuildScanNotification(repo),
            details: BuildScannedPullRequestDetails(
                pr: pr,
                repo: repo,
                labelNames: labelNames,
                status: status,
                htmlUrl: new Uri(prHtmlUrl),
                linkedItems: eligibility.LinkedItems,
                commitAuthors: eligibility.CommitAuthors
            ),
            priority: priority,
            isOnHold: isOnHold,
            isAdopted: this.IsAdoptedBotPr(pr),
            cancellationToken: cancellationToken
        );

        this._checkTracker.Observe(
            repo: repo,
            number: pr.Number,
            headSha: pr.Head.Sha,
            isOnHold: isOnHold,
            isOpen: true
        );

        this._logger.LogScannedPullRequest(repo: repo, number: pr.Number, status: status);
    }

    // Adoption rules take precedence over the label filter: a bot PR that matches an adoption rule must
    // reach the work-item repository even if it carries no managed labels. Failing both, the PR is still
    // trusted when it unambiguously resolves the author's own assigned, label-passing issue.
    private async Task<PullRequestEligibility> ResolvePullRequestEligibilityAsync(
        ApiPullRequest pr,
        string repo,
        IReadOnlyList<string> labelNames,
        CancellationToken cancellationToken
    )
    {
        if (this.IsAdoptedBotPr(pr) || this.PassesLabelFilter(labelNames))
        {
            return PullRequestEligibility.AllowedWithoutEnrichment;
        }

        PullRequestDetails? enriched = await this.FetchEnrichedDetailsAsync(
            repo: repo,
            number: pr.Number,
            cancellationToken: cancellationToken
        );

        if (enriched is null)
        {
            return PullRequestEligibility.Rejected;
        }

        LinkedItem? trustedLinkedIssue = LinkedIssueTrust.FindTrustedLinkedIssue(
            author: enriched.Author,
            commitAuthors: enriched.CommitAuthors,
            linkedItems: enriched.LinkedItems,
            activeLabelFilter: this._activeLabelFilter
        );

        return trustedLinkedIssue is null
            ? PullRequestEligibility.Rejected
            : PullRequestEligibility.Trusted(enriched: enriched, trustedLinkedIssue: trustedLinkedIssue);
    }

    private async Task<PullRequestDetails?> FetchEnrichedDetailsAsync(
        string repo,
        int number,
        CancellationToken cancellationToken
    )
    {
        GitHubNotification notification = SyntheticNotifications.BuildPullRequestApiNotification(
            idPrefix: "scan",
            repo: repo,
            number: number
        );

        return await this._pullRequestDetailFetcher.FetchAsync(
            notification: notification,
            cancellationToken: cancellationToken
        );
    }

    private bool IsAdoptedBotPr(ApiPullRequest pr)
    {
        return PullRequestAdoption.IsAdopted(
            rules: this._options.Filter.PullRequests.AdoptionRules,
            author: pr.User?.Login,
            headRef: pr.Head.Ref
        );
    }

    private WorkPriority CalculatePullRequestPriority(ApiPullRequest pr, IReadOnlyList<string> labelNames)
    {
        return PullRequestAdoption.CalculatePriority(
            rules: this._options.Filter.PullRequests.AdoptionRules,
            author: pr.User?.Login,
            headRef: pr.Head.Ref,
            createdAt: pr.CreatedAt,
            labelPriority: LabelParser.ParsePriority(labelNames),
            now: this._timeProvider.GetUtcNow()
        );
    }

    private async Task ProcessFilteredIssueAsync(ApiIssue issue, string repo, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> labelNames = issue.Labels is null ? [] : [.. issue.Labels.Select(l => l.Name)];

        if (!this.PassesLabelFilter(labelNames))
        {
            return;
        }

        if (issue.HtmlUrl is not { } issueHtmlUrl)
        {
            return;
        }

        WorkPriority priority = LabelParser.ParsePriority(labelNames);
        bool isOnHold = LabelParser.IsOnHold(labels: labelNames, noWorkFilter: this._options.Filter.NoWorkFilter);

        await this._notificationStateTracker.UpdateStateAsync(
            notification: BuildScanNotification(repo),
            details: BuildScannedIssueDetails(
                issue: issue,
                repo: repo,
                labelNames: labelNames,
                htmlUrl: new Uri(issueHtmlUrl)
            ),
            priority: priority,
            isOnHold: isOnHold,
            cancellationToken: cancellationToken
        );

        this._logger.LogScannedIssue(repo: repo, number: issue.Number);
    }

    private bool PassesLabelFilter(IReadOnlyList<string> labelNames)
    {
        return LinkedIssueTrust.PassesLabelFilter(labelNames, this._activeLabelFilter);
    }

    private static string GetRepoName(string fullName)
    {
        int slash = fullName.IndexOf(value: '/', comparisonType: StringComparison.Ordinal);

        return slash >= 0 ? fullName[(slash + 1)..] : fullName;
    }

    private static GitHubNotification BuildScanNotification(string repo)
    {
        Uri repoUri = new($"https://github.com/{repo}");

        return new GitHubNotification(
            Id: $"scan:{repo}",
            Reason: "scan",
            Subject: new NotificationSubject(Title: string.Empty, Url: repoUri, Type: string.Empty),
            Repository: new NotificationRepository(FullName: repo, Url: repoUri),
            UpdatedAt: DateTimeOffset.MinValue,
            Unread: false
        );
    }

    private static PullRequestDetails BuildScannedPullRequestDetails(
        ApiPullRequest pr,
        string repo,
        IReadOnlyList<string> labelNames,
        string status,
        Uri htmlUrl,
        IReadOnlyList<LinkedItem> linkedItems,
        IReadOnlyList<string> commitAuthors
    )
    {
        return PullRequestDetailsFactory.Build(
            pr: pr,
            repo: repo,
            labelNames: labelNames,
            status: status,
            htmlUrl: htmlUrl,
            linkedItems: linkedItems,
            commitAuthors: commitAuthors,
            lastNotificationId: $"scan:{repo}:pr:{pr.Number}",
            lastNotificationTimestamp: DateTimeOffset.MinValue
        );
    }

    private static IssueDetails BuildScannedIssueDetails(
        ApiIssue issue,
        string repo,
        IReadOnlyList<string> labelNames,
        Uri htmlUrl
    )
    {
        string owner = GetOwner(repo);
        string name = GetRepoName(repo);
        Uri repoUri = new($"https://github.com/{repo}");

        return new IssueDetails(
            Number: issue.Number,
            Title: issue.Title,
            Status: "Open",
            HtmlUrl: htmlUrl,
            Assignees: [.. issue.Assignees?.Select(a => a.Login) ?? []],
            Labels: labelNames,
            LinkedPullRequestUrl: null,
            Repository: new ItemRepository(Owner: owner, Name: name, Url: repoUri),
            LastNotification: new LastNotification(
                Id: $"scan:{repo}:issue:{issue.Number}",
                Timestamp: DateTimeOffset.MinValue
            )
        );
    }
}
