using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;

namespace Credfeto.Dispatcher.Storage.Valkey;

public sealed class ValkeyNotificationStateTracker : INotificationStateTracker
{
    private readonly ValkeyDispatcherStore _store;

    public ValkeyNotificationStateTracker(ValkeyDispatcherStore store)
    {
        this._store = store;
    }

    public ValueTask UpdateStateAsync(
        GitHubNotification notification,
        PullRequestDetails details,
        WorkPriority priority,
        bool isOnHold,
        bool? isAdopted,
        CancellationToken cancellationToken
    )
    {
        string repository = notification.Repository.FullName;

        return this._store.WriteAsync(
            write: state =>
                ApplyPullRequest(
                    state: state,
                    repository: repository,
                    details: details,
                    priority: priority,
                    isOnHold: isOnHold,
                    isAdopted: isAdopted
                ),
            cancellationToken: cancellationToken
        );
    }

    public ValueTask UpdateStateAsync(
        GitHubNotification notification,
        IssueDetails details,
        WorkPriority priority,
        bool isOnHold,
        CancellationToken cancellationToken
    )
    {
        return this._store.WriteAsync(
            write: state =>
                state.UpsertIssue(
                    repository: notification.Repository.FullName,
                    id: details.Number,
                    status: details.Status,
                    priority: (int)priority,
                    isOnHold: isOnHold,
                    linkedPrNumber: NotificationDetailMapping.ExtractPrNumber(details.LinkedPullRequestUrl),
                    assignees: details.Assignees
                ),
            cancellationToken: cancellationToken
        );
    }

    // One write, so the pull request, its dependency branch and its linked issues are stored together.
    private static void ApplyPullRequest(
        DispatcherState state,
        string repository,
        PullRequestDetails details,
        WorkPriority priority,
        bool isOnHold,
        bool? isAdopted
    )
    {
        state.UpsertPullRequest(
            repository: repository,
            id: details.Number,
            status: details.Status,
            priority: (int)priority,
            isOnHold: isOnHold,
            hasDetail: details.HasDetail,
            commentCount: details.Comments.Count,
            reviewDecision: NotificationDetailMapping.ComputeReviewDecision(details.Reviews),
            failedCheckCount: NotificationDetailMapping.CountFailedChecks(details.Runs),
            failedCheckNames: NotificationDetailMapping.BuildFailedCheckNames(details.Runs),
            failedCheckSha: NotificationDetailMapping.BuildFailedCheckSha(details.Runs),
            author: details.Author,
            isAdopted: isAdopted,
            assignees: details.Assignees,
            commitAuthors: NotificationDetailMapping.KnownCommitAuthors(details.CommitAuthors)
        );

        if (DependencyBranchNames.IsDependencyBranch(details.HeadRef))
        {
            state.RecordDependencyBranchPullRequest(
                repository: repository,
                branch: details.HeadRef,
                pullRequestNumber: details.Number
            );
        }

        foreach (int linkedIssueNumber in details.LinkedItems.Select(static item => item.Number).Distinct())
        {
            state.LinkIssueToPullRequest(repository: repository, id: linkedIssueNumber, linkedPrNumber: details.Number);
        }
    }
}
