using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.Valkey;

// The dispatcher's state, held in memory and written through to one Valkey hash per collection.
// It is not thread safe: ValkeyDispatcherStore serialises every call to it.
// Repository names are compared ordinally (case-sensitively): every writer here sources the name
// from the GitHub API, which is already canonical.
public sealed partial class DispatcherState
{
    private const string OPEN_STATUS = "Open";
    private const string DRAFT_STATUS = "Draft";
    private const string CLOSED_STATUS = "Closed";

    private readonly TrackedHash<string, bool> _repos = new(
        name: "repos",
        encodeKey: ValkeyCodecs.Identity,
        decodeKey: ValkeyCodecs.Identity,
        encodeValue: ValkeyCodecs.EncodeFlag,
        decodeValue: ValkeyCodecs.DecodeFlag,
        comparer: StringComparer.Ordinal
    );

    private readonly TrackedHash<(string Repository, int Id), PullRequestRow> _pullRequests = new(
        name: "pull-requests",
        encodeKey: ValkeyCodecs.EncodeItemKey,
        decodeKey: ValkeyCodecs.DecodeItemKey,
        encodeValue: ValkeyCodecs.JsonEncoder(ValkeySerializerContext.Default.PullRequestRow),
        decodeValue: ValkeyCodecs.JsonDecoder(ValkeySerializerContext.Default.PullRequestRow)
    );

    private readonly TrackedHash<(string Repository, int Id), IssueRow> _issues = new(
        name: "issues",
        encodeKey: ValkeyCodecs.EncodeItemKey,
        decodeKey: ValkeyCodecs.DecodeItemKey,
        encodeValue: ValkeyCodecs.JsonEncoder(ValkeySerializerContext.Default.IssueRow),
        decodeValue: ValkeyCodecs.JsonDecoder(ValkeySerializerContext.Default.IssueRow)
    );

    private readonly TrackedHash<(string Repository, int Id), string[]> _pullRequestAssignees = CreateLoginHash(
        "pull-request-assignees"
    );

    private readonly TrackedHash<(string Repository, int Id), string[]> _issueAssignees = CreateLoginHash(
        "issue-assignees"
    );

    private readonly TrackedHash<(string Repository, int Id), string[]> _pullRequestCommitAuthors = CreateLoginHash(
        "pull-request-commit-authors"
    );

    private readonly TrackedHash<string, string> _pollingStates = new(
        name: "polling-states",
        encodeKey: ValkeyCodecs.Identity,
        decodeKey: ValkeyCodecs.Identity,
        encodeValue: ValkeyCodecs.Identity,
        decodeValue: ValkeyCodecs.Identity,
        comparer: StringComparer.Ordinal
    );

    private readonly TimeProvider _timeProvider;

    public DispatcherState(TimeProvider timeProvider)
    {
        this._timeProvider = timeProvider;
        this.Hashes =
        [
            this._repos,
            this._repositoryIds,
            this._pullRequests,
            this._issues,
            this._pullRequestAssignees,
            this._issueAssignees,
            this._pullRequestCommitAuthors,
            this._pollingStates,
            this._dependencyBranches,
        ];
    }

    // Unordered: every hash is loaded and flushed independently.
    internal IReadOnlyList<ITrackedHash> Hashes { get; }

    internal IReadOnlyList<ValkeyHashChange> TakeChanges()
    {
        return [.. this.Hashes.Select(static hash => hash.TakeChange()).OfType<ValkeyHashChange>()];
    }

    private static TrackedHash<(string Repository, int Id), string[]> CreateLoginHash(string name)
    {
        return new(
            name: name,
            encodeKey: ValkeyCodecs.EncodeItemKey,
            decodeKey: ValkeyCodecs.DecodeItemKey,
            encodeValue: ValkeyCodecs.JsonEncoder(ValkeySerializerContext.Default.StringArray),
            decodeValue: ValkeyCodecs.JsonDecoder(ValkeySerializerContext.Default.StringArray)
        );
    }

    public IReadOnlyList<string> GetActiveRepos()
    {
        return [.. this._repos.Entries.Where(static kvp => kvp.Value).Select(static kvp => kvp.Key)];
    }

    public void SetActiveRepos(IReadOnlyList<string> activeRepos)
    {
        HashSet<string> active = new(activeRepos, StringComparer.Ordinal);

        foreach (string repo in active)
        {
            this._repos[repo] = true;
        }

        foreach (string repo in this._repos.KeysWhere(repo => !active.Contains(repo)))
        {
            this._repos[repo] = false;
        }
    }

    public string? GetETag(string key)
    {
        return this._pollingStates.GetValueOrDefault(key);
    }

    public void SaveETag(string key, string eTag)
    {
        this._pollingStates[key] = eTag;
    }

    public void UpsertPullRequest(
        string repository,
        int id,
        string status,
        int priority,
        bool isOnHold,
        bool hasDetail,
        int commentCount,
        string? reviewDecision,
        int failedCheckCount,
        string? failedCheckNames,
        string? failedCheckSha,
        string? author,
        bool? isAdopted,
        IReadOnlyList<string>? assignees,
        IReadOnlyList<string>? commitAuthors
    )
    {
        (string Repository, int Id) key = (repository, id);
        (DateTimeOffset now, bool isClosed) = this.BeginUpsert(
            status: status,
            assigneeTarget: this._pullRequestAssignees,
            key: key,
            assignees: assignees
        );

        // Null keeps / empty clears, as for assignees; trackers pass null when the authors are unknown.
        ReplaceAssignees(target: this._pullRequestCommitAuthors, key: key, assignees: commitAuthors);

        if (this._pullRequests.TryGetValue(key, out PullRequestRow? existing))
        {
            this._pullRequests[key] = existing with
            {
                Status = status,
                Priority = priority,
                IsOnHold = isOnHold,
                CommentCount = hasDetail ? commentCount : existing.CommentCount,
                ReviewDecision = hasDetail ? reviewDecision : existing.ReviewDecision,
                FailedCheckCount = hasDetail ? failedCheckCount : existing.FailedCheckCount,
                FailedCheckNames = hasDetail ? failedCheckNames : existing.FailedCheckNames,
                FailedCheckSha = hasDetail ? failedCheckSha : existing.FailedCheckSha,
                Author = author ?? existing.Author,
                IsAdopted = isAdopted ?? existing.IsAdopted,
                LastUpdated = now,
                WhenClosed = isClosed ? existing.WhenClosed ?? now : null,
            };

            return;
        }

        this._pullRequests[key] = new PullRequestRow(
            Repository: repository,
            Id: id,
            Status: status,
            FirstSeen: now,
            LastUpdated: now,
            WhenClosed: isClosed ? now : null,
            Priority: priority,
            IsOnHold: isOnHold,
            CommentCount: commentCount,
            ReviewDecision: reviewDecision,
            FailedCheckCount: failedCheckCount,
            FailedCheckNames: failedCheckNames,
            FailedCheckSha: failedCheckSha,
            Author: author,
            IsAdopted: isAdopted ?? false
        );
    }

    public void UpsertIssue(
        string repository,
        int id,
        string status,
        int priority,
        bool isOnHold,
        int? linkedPrNumber,
        IReadOnlyList<string>? assignees
    )
    {
        (string Repository, int Id) key = (repository, id);
        (DateTimeOffset now, bool isClosed) = this.BeginUpsert(
            status: status,
            assigneeTarget: this._issueAssignees,
            key: key,
            assignees: assignees
        );

        if (this._issues.TryGetValue(key, out IssueRow? existing))
        {
            this._issues[key] = existing with
            {
                Status = status,
                Priority = priority,
                IsOnHold = isOnHold,
                LinkedPrNumber = linkedPrNumber ?? existing.LinkedPrNumber,
                LastUpdated = now,
                WhenClosed = isClosed ? existing.WhenClosed ?? now : null,
            };

            return;
        }

        this._issues[key] = new IssueRow(
            Repository: repository,
            Id: id,
            Status: status,
            FirstSeen: now,
            LastUpdated: now,
            WhenClosed: isClosed ? now : null,
            Priority: priority,
            IsOnHold: isOnHold,
            LinkedPrNumber: linkedPrNumber
        );
    }

    private (DateTimeOffset Now, bool IsClosed) BeginUpsert(
        string status,
        TrackedHash<(string Repository, int Id), string[]> assigneeTarget,
        (string Repository, int Id) key,
        IReadOnlyList<string>? assignees
    )
    {
        ReplaceAssignees(target: assigneeTarget, key: key, assignees: assignees);

        return (this._timeProvider.GetUtcNow(), StringComparer.Ordinal.Equals(status, CLOSED_STATUS));
    }

    public void LinkIssueToPullRequest(string repository, int id, int linkedPrNumber)
    {
        (string Repository, int Id) key = (repository, id);

        if (
            this._issues.TryGetValue(key, out IssueRow? existing)
            && StringComparer.Ordinal.Equals(existing.Status, OPEN_STATUS)
        )
        {
            this._issues[key] = existing with
            {
                LinkedPrNumber = linkedPrNumber,
                LastUpdated = this._timeProvider.GetUtcNow(),
            };
        }
    }

    public (IReadOnlyList<PullRequestRow> PullRequests, IReadOnlyList<IssueRow> Issues) GetActiveWorkItems(string? user)
    {
        IReadOnlyList<PullRequestRow> activePullRequests =
        [
            .. this._pullRequests.Values.Where(pr =>
                IsOpenOrDraft(pr.Status)
                && !pr.IsOnHold
                && !this.IsRepoExplicitlyInactive(pr.Repository)
                && (
                    pr.IsAdopted
                    || IsVisibleTo(user: user, assigneesByItem: this._pullRequestAssignees, key: (pr.Repository, pr.Id))
                )
            ),
        ];

        IReadOnlyList<IssueRow> activeIssues =
        [
            .. this._issues.Values.Where(issue =>
                StringComparer.Ordinal.Equals(issue.Status, OPEN_STATUS)
                && !issue.IsOnHold
                && !this.IsRepoExplicitlyInactive(issue.Repository)
                && !this.IsLinkedPullRequestActive(issue.Repository, issue.LinkedPrNumber)
                && (
                    issue.Priority >= (int)WorkPriority.URGENT
                    || !this.HasActivePullRequest(repository: issue.Repository, user: user)
                )
                && IsVisibleTo(user: user, assigneesByItem: this._issueAssignees, key: (issue.Repository, issue.Id))
            ),
        ];

        return (activePullRequests, activeIssues);
    }

    public (IReadOnlyList<PullRequestStateRow> PullRequests, IReadOnlyList<IssueStateRow> Issues) GetAllWorkItems(
        string? owner,
        string? repo,
        string? user
    )
    {
        IReadOnlyList<PullRequestStateRow> pullRequests =
        [
            .. this
                ._pullRequests.Values.Where(pr =>
                    MatchesRepository(repository: pr.Repository, owner: owner, repo: repo)
                    && (
                        pr.IsAdopted
                        || IsVisibleTo(
                            user: user,
                            assigneesByItem: this._pullRequestAssignees,
                            key: (pr.Repository, pr.Id)
                        )
                    )
                )
                .OrderBy(static pr => pr.Repository, comparer: StringComparer.Ordinal)
                .ThenBy(static pr => pr.Id)
                .Select(pr => ToStateRow(row: pr, assignees: this._pullRequestAssignees)),
        ];

        IReadOnlyList<IssueStateRow> issues =
        [
            .. this
                ._issues.Values.Where(issue =>
                    MatchesRepository(repository: issue.Repository, owner: owner, repo: repo)
                    && IsVisibleTo(user: user, assigneesByItem: this._issueAssignees, key: (issue.Repository, issue.Id))
                )
                .OrderBy(static issue => issue.Repository, comparer: StringComparer.Ordinal)
                .ThenBy(static issue => issue.Id)
                .Select(issue => ToStateRow(row: issue, assignees: this._issueAssignees)),
        ];

        return (pullRequests, issues);
    }

    private static bool MatchesRepository(string repository, string? owner, string? repo)
    {
        if (owner is null && repo is null)
        {
            return true;
        }

        (string repositoryOwner, string repositoryName) = WorkItemMapping.SplitRepository(repository);

        return MatchesFilter(value: repositoryOwner, filter: owner)
            && MatchesFilter(value: repositoryName, filter: repo);
    }

    private static bool MatchesFilter(string value, string? filter)
    {
        return filter is null || StringComparer.OrdinalIgnoreCase.Equals(x: value, y: filter);
    }

    private static string? JoinAssignees(
        TrackedHash<(string Repository, int Id), string[]> assignees,
        (string Repository, int Id) key
    )
    {
        return assignees.TryGetValue(key: key, out string[]? logins)
            ? string.Join(separator: ',', values: logins.Order(StringComparer.Ordinal))
            : null;
    }

    private static PullRequestStateRow ToStateRow(
        PullRequestRow row,
        TrackedHash<(string Repository, int Id), string[]> assignees
    )
    {
        return new PullRequestStateRow(
            Repository: row.Repository,
            Id: row.Id,
            Status: row.Status,
            FirstSeen: row.FirstSeen,
            LastUpdated: row.LastUpdated,
            WhenClosed: row.WhenClosed,
            Priority: row.Priority,
            IsOnHold: row.IsOnHold,
            CommentCount: row.CommentCount,
            ReviewDecision: row.ReviewDecision,
            FailedCheckCount: row.FailedCheckCount,
            FailedCheckNames: row.FailedCheckNames,
            FailedCheckSha: row.FailedCheckSha,
            Author: row.Author,
            IsAdopted: row.IsAdopted,
            Assignees: JoinAssignees(assignees: assignees, key: (row.Repository, row.Id))
        );
    }

    private static IssueStateRow ToStateRow(IssueRow row, TrackedHash<(string Repository, int Id), string[]> assignees)
    {
        return new IssueStateRow(
            Repository: row.Repository,
            Id: row.Id,
            Status: row.Status,
            FirstSeen: row.FirstSeen,
            LastUpdated: row.LastUpdated,
            WhenClosed: row.WhenClosed,
            Priority: row.Priority,
            IsOnHold: row.IsOnHold,
            LinkedPrNumber: row.LinkedPrNumber,
            Assignees: JoinAssignees(assignees: assignees, key: (row.Repository, row.Id))
        );
    }

    public void CloseStalePullRequests(string repository, IReadOnlyCollection<int>? activeIds)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        HashSet<int>? active = ToIdSet(activeIds);

        foreach (
            (string Repository, int Id) key in this._pullRequests.KeysWhere(k =>
                StringComparer.Ordinal.Equals(k.Repository, repository)
            )
        )
        {
            PullRequestRow row = this._pullRequests[key];

            if (!IsOpenOrDraft(row.Status) || active?.Contains(row.Id) == true)
            {
                continue;
            }

            this._pullRequests[key] = row with
            {
                Status = CLOSED_STATUS,
                WhenClosed = row.WhenClosed ?? now,
                LastUpdated = now,
            };
        }
    }

    public void CloseStaleIssues(string repository, IReadOnlyCollection<int>? activeIds)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        HashSet<int>? active = ToIdSet(activeIds);

        foreach (
            (string Repository, int Id) key in this._issues.KeysWhere(k =>
                StringComparer.Ordinal.Equals(k.Repository, repository)
            )
        )
        {
            IssueRow row = this._issues[key];

            if (!StringComparer.Ordinal.Equals(row.Status, OPEN_STATUS) || active?.Contains(row.Id) == true)
            {
                continue;
            }

            this._issues[key] = row with
            {
                Status = CLOSED_STATUS,
                WhenClosed = row.WhenClosed ?? now,
                LastUpdated = now,
            };
        }
    }

    private static HashSet<int>? ToIdSet(IReadOnlyCollection<int>? ids)
    {
        return ids is null ? null : [.. ids];
    }

    public void RemoveForRepositories(IReadOnlyCollection<string> repositories)
    {
        if (repositories.Count == 0)
        {
            return;
        }

        HashSet<string> repos = new(repositories, StringComparer.Ordinal);

        RemoveForRepositories(target: this._pullRequests, repos: repos);
        RemoveForRepositories(target: this._issues, repos: repos);
        RemoveForRepositories(target: this._pullRequestAssignees, repos: repos);
        RemoveForRepositories(target: this._issueAssignees, repos: repos);
        RemoveForRepositories(target: this._pullRequestCommitAuthors, repos: repos);
    }

    private static void RemoveForRepositories<TValue>(
        TrackedHash<(string Repository, int Id), TValue> target,
        HashSet<string> repos
    )
    {
        foreach ((string Repository, int Id) key in target.KeysWhere(k => repos.Contains(k.Repository)))
        {
            target.Remove(key);
        }
    }

    // A null list means the caller had no assignee information, so the stored set is left alone;
    // an empty list means the item is genuinely unassigned.
    private static void ReplaceAssignees(
        TrackedHash<(string Repository, int Id), string[]> target,
        (string Repository, int Id) key,
        IReadOnlyList<string>? assignees
    )
    {
        if (assignees is null)
        {
            return;
        }

        string[] logins = [.. assignees.Distinct(StringComparer.OrdinalIgnoreCase)];

        if (logins.Length == 0)
        {
            target.Remove(key);

            return;
        }

        target[key] = logins;
    }

    private static bool IsVisibleTo(
        string? user,
        TrackedHash<(string Repository, int Id), string[]> assigneesByItem,
        (string Repository, int Id) key
    )
    {
        return user is null
            || !assigneesByItem.TryGetValue(key: key, out string[]? assignees)
            || assignees.Contains(value: user, comparer: StringComparer.OrdinalIgnoreCase);
    }

    private bool IsRepoExplicitlyInactive(string repository)
    {
        return this._repos.TryGetValue(repository, out bool isActive) && !isActive;
    }

    private bool IsLinkedPullRequestActive(string repository, int? linkedPrNumber)
    {
        return linkedPrNumber is { } prNumber
            && this._pullRequests.TryGetValue((repository, prNumber), out PullRequestRow? pr)
            && IsOpenOrDraft(pr.Status);
    }

    // A repository is busy only for an open/draft PR that is not on hold and, when a user is given,
    // that the user would be given (adopted, unassigned or assigned to them) and is committing to.
    // A PR assigned only to other people is ignored for that user, as it is in the active PR list.
    // A PR whose commit authors are unknown still counts, so missing data never lets concurrent work
    // into a repository.
    private bool HasActivePullRequest(string repository, string? user)
    {
        return this._pullRequests.Values.Any(pr =>
            StringComparer.Ordinal.Equals(pr.Repository, repository)
            && IsOpenOrDraft(pr.Status)
            && !pr.IsOnHold
            && (
                pr.IsAdopted
                || IsVisibleTo(user: user, assigneesByItem: this._pullRequestAssignees, key: (pr.Repository, pr.Id))
            )
            && this.IsCommittedToBy(user: user, key: (pr.Repository, pr.Id))
        );
    }

    private bool IsCommittedToBy(string? user, (string Repository, int Id) key)
    {
        return IsVisibleTo(user: user, assigneesByItem: this._pullRequestCommitAuthors, key: key);
    }

    private static bool IsOpenOrDraft(string status)
    {
        return StringComparer.Ordinal.Equals(status, OPEN_STATUS)
            || StringComparer.Ordinal.Equals(status, DRAFT_STATUS);
    }
}
