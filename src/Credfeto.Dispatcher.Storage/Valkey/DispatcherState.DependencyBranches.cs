using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.Valkey;

// Dependency branches: created, deleted, linked to a pull request, rechecked and pruned.
public sealed partial class DispatcherState
{
    private readonly TrackedHash<(string Repository, string Branch), DependencyBranchRow> _dependencyBranches = new(
        name: "dependency-branches",
        encodeKey: ValkeyCodecs.EncodeBranchKey,
        decodeKey: ValkeyCodecs.DecodeBranchKey,
        encodeValue: ValkeyCodecs.JsonEncoder(ValkeySerializerContext.Default.DependencyBranchRow),
        decodeValue: ValkeyCodecs.JsonDecoder(ValkeySerializerContext.Default.DependencyBranchRow)
    );

    public void RecordDependencyBranchCreated(string repository, string branch, in DateTimeOffset createdAt)
    {
        (string Repository, string Branch) key = (repository, branch);

        if (
            this._dependencyBranches.TryGetValue(key, out DependencyBranchRow? existing)
            && (existing.DeletedAt is not { } deletedAt || deletedAt >= createdAt)
        )
        {
            return;
        }

        this._dependencyBranches[key] = new DependencyBranchRow(
            Repository: repository,
            Branch: branch,
            FirstSeen: createdAt,
            LastChecked: null,
            LastUpdated: this._timeProvider.GetUtcNow(),
            PullRequestNumber: null,
            DeletedAt: null,
            ETag: null
        );
    }

    public void RecordDependencyBranchDeleted(string repository, string branch, in DateTimeOffset deletedAt)
    {
        (string Repository, string Branch) key = (repository, branch);

        if (
            !this._dependencyBranches.TryGetValue(key, out DependencyBranchRow? existing)
            || existing.DeletedAt is not null
            || existing.FirstSeen > deletedAt
        )
        {
            return;
        }

        this._dependencyBranches[key] = existing with
        {
            DeletedAt = deletedAt,
            LastUpdated = this._timeProvider.GetUtcNow(),
        };
    }

    public void RecordDependencyBranchPullRequest(string repository, string branch, int pullRequestNumber)
    {
        (string Repository, string Branch) key = (repository, branch);

        if (!this._dependencyBranches.TryGetValue(key, out DependencyBranchRow? existing))
        {
            return;
        }

        this._dependencyBranches[key] = existing with
        {
            PullRequestNumber = pullRequestNumber,
            LastUpdated = this._timeProvider.GetUtcNow(),
        };
    }

    public void RecordDependencyBranchChecked(string repository, string branch, string? eTag)
    {
        (string Repository, string Branch) key = (repository, branch);

        if (!this._dependencyBranches.TryGetValue(key, out DependencyBranchRow? existing))
        {
            return;
        }

        this._dependencyBranches[key] = existing with
        {
            LastChecked = this._timeProvider.GetUtcNow(),
            ETag = eTag ?? existing.ETag,
        };
    }

    public void PruneDependencyBranches(in DateTimeOffset settledBefore, in DateTimeOffset firstSeenBefore)
    {
        DateTimeOffset settledCutOff = settledBefore;
        DateTimeOffset firstSeenCutOff = firstSeenBefore;

        (string Repository, string Branch)[] expired =
        [
            .. this
                ._dependencyBranches.Entries.Where(entry =>
                    IsSettled(entry.Value) && entry.Value.LastUpdated < settledCutOff
                    || entry.Value.FirstSeen < firstSeenCutOff
                )
                .Select(static entry => entry.Key),
        ];

        if (expired.Length == 0)
        {
            return;
        }

        foreach ((string Repository, string Branch) key in expired)
        {
            this._dependencyBranches.Remove(key);
        }
    }

    internal IReadOnlyList<DependencyBranchRow> GetDependencyBranchesDueForRecheck(
        int maxCount,
        in DateTimeOffset checkedBefore
    )
    {
        if (maxCount <= 0)
        {
            return [];
        }

        DateTimeOffset cutOff = checkedBefore;

        return
        [
            .. this
                ._dependencyBranches.Values.Where(row => IsUnresolved(row) && LastLookedAt(row) < cutOff)
                .OrderBy(LastLookedAt)
                .ThenBy(static row => row.Repository, comparer: StringComparer.Ordinal)
                .ThenBy(static row => row.Branch, comparer: StringComparer.Ordinal)
                .Take(maxCount),
        ];
    }

    public IReadOnlyList<DependencyBranchRow> GetOrphanedDependencyBranches(
        string? owner,
        string? repo,
        in DateTimeOffset firstSeenBefore
    )
    {
        DateTimeOffset cutOff = firstSeenBefore;

        return
        [
            .. this
                ._dependencyBranches.Values.Where(row =>
                    IsUnresolved(row)
                    && row.FirstSeen < cutOff
                    && MatchesRepository(repository: row.Repository, owner: owner, repo: repo)
                )
                .OrderBy(static row => row.FirstSeen)
                .ThenBy(static row => row.Repository, comparer: StringComparer.Ordinal)
                .ThenBy(static row => row.Branch, comparer: StringComparer.Ordinal),
        ];
    }

    private static bool IsUnresolved(DependencyBranchRow row)
    {
        return row.PullRequestNumber is null && row.DeletedAt is null;
    }

    private static bool IsSettled(DependencyBranchRow row)
    {
        return !IsUnresolved(row);
    }

    private static DateTimeOffset LastLookedAt(DependencyBranchRow row)
    {
        return row.LastChecked ?? row.FirstSeen;
    }
}
