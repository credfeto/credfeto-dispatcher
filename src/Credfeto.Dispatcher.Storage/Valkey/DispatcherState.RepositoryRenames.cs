using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.Valkey;

// Repository ids and renames: a renamed repository moves its items, children and feed positions.
public sealed partial class DispatcherState
{
    // The per-repository keys RepoEventPoller.BuildFeeds writes; order is irrelevant, each is moved on its own.
    private static readonly string[] RepositoryPollingStatePrefixes =
    [
        "events.repo.etag:",
        "events.repo.lastid:",
        "events.repo.seen:",
    ];

    private readonly TrackedHash<string, long> _repositoryIds = new(
        name: "repository-ids",
        encodeKey: ValkeyCodecs.Identity,
        decodeKey: ValkeyCodecs.Identity,
        encodeValue: ValkeyCodecs.EncodeLong,
        decodeValue: ValkeyCodecs.DecodeLong,
        comparer: StringComparer.Ordinal
    );

    public IReadOnlyList<StoredRepository> GetStoredRepositories()
    {
        // Ordered by name so callers see a stable order.
        return
        [
            .. this
                ._repos.Keys.Concat(this._pullRequests.Keys.Select(static key => key.Repository))
                .Concat(this._issues.Keys.Select(static key => key.Repository))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .Select(repository => new StoredRepository(
                    Repository: repository,
                    RepositoryId: this._repositoryIds.TryGetValue(repository, out long id) ? id : null
                )),
        ];
    }

    public void RecordRepositoryIds(IReadOnlyList<RepositoryIdentity> repositories)
    {
        foreach (RepositoryIdentity repository in repositories)
        {
            if (
                !this._repos.ContainsKey(repository.Repository)
                || this._repositoryIds.TryGetValue(repository.Repository, out long existing)
                    && existing == repository.RepositoryId
            )
            {
                continue;
            }

            this._repositoryIds[repository.Repository] = repository.RepositoryId;
        }
    }

    internal void RenameRepository(string oldName, string newName, long repositoryId)
    {
        if (StringComparer.Ordinal.Equals(x: oldName, y: newName))
        {
            return;
        }

        MoveItems(
            items: this._pullRequests,
            children: [this._pullRequestAssignees, this._pullRequestCommitAuthors],
            oldName: oldName,
            newName: newName,
            lastUpdated: static row => row.LastUpdated,
            rename: static (row, name) => row with { Repository = name }
        );
        MoveItems(
            items: this._issues,
            children: [this._issueAssignees],
            oldName: oldName,
            newName: newName,
            lastUpdated: static row => row.LastUpdated,
            rename: static (row, name) => row with { Repository = name }
        );
        this.MoveDependencyBranches(oldName: oldName, newName: newName);
        this.MovePollingStates(oldName: oldName, newName: newName);
        this.MoveRepo(oldName: oldName, newName: newName, repositoryId: repositoryId);
    }

    // Each item keeps the row with the newer LastUpdated (the row already under the new name on a tie), and the
    // children (assignees, commit authors) of the row kept, never a union of both.
    private static void MoveItems<TRow>(
        TrackedHash<(string Repository, int Id), TRow> items,
        IReadOnlyList<TrackedHash<(string Repository, int Id), string[]>> children,
        string oldName,
        string newName,
        Func<TRow, DateTimeOffset> lastUpdated,
        Func<TRow, string, TRow> rename
    )
    {
        foreach (
            (string Repository, int Id) oldKey in items
                .Keys.Where(key => StringComparer.Ordinal.Equals(x: key.Repository, y: oldName))
                .ToArray()
        )
        {
            (string Repository, int Id) newKey = (newName, oldKey.Id);
            TRow oldRow = items[oldKey];
            items.Remove(oldKey);

            if (items.TryGetValue(newKey, out TRow? newRow) && lastUpdated(newRow) >= lastUpdated(oldRow))
            {
                RemoveChildren(children: children, key: oldKey);

                continue;
            }

            items[newKey] = rename(oldRow, newName);
            MoveChildren(children: children, oldKey: oldKey, newKey: newKey);
        }

        // Children with no item row of their own: the new name's set, if any, is kept.
        foreach (TrackedHash<(string Repository, int Id), string[]> child in children)
        {
            foreach (
                (string Repository, int Id) oldKey in child
                    .Keys.Where(key => StringComparer.Ordinal.Equals(x: key.Repository, y: oldName))
                    .ToArray()
            )
            {
                (string Repository, int Id) newKey = (newName, oldKey.Id);
                string[] logins = child[oldKey];
                child.Remove(oldKey);
                child.TryAdd(key: newKey, value: logins);
            }
        }
    }

    private static void RemoveChildren(
        IReadOnlyList<TrackedHash<(string Repository, int Id), string[]>> children,
        (string Repository, int Id) key
    )
    {
        foreach (TrackedHash<(string Repository, int Id), string[]> child in children)
        {
            child.Remove(key);
        }
    }

    private static void MoveChildren(
        IReadOnlyList<TrackedHash<(string Repository, int Id), string[]>> children,
        (string Repository, int Id) oldKey,
        (string Repository, int Id) newKey
    )
    {
        foreach (TrackedHash<(string Repository, int Id), string[]> child in children)
        {
            if (child.Remove(key: oldKey, out string[]? logins))
            {
                child[newKey] = logins;
            }
            else
            {
                child.Remove(newKey);
            }
        }
    }

    private void MoveDependencyBranches(string oldName, string newName)
    {
        foreach (
            (string Repository, string Branch) oldKey in this
                ._dependencyBranches.Keys.Where(key => StringComparer.Ordinal.Equals(x: key.Repository, y: oldName))
                .ToArray()
        )
        {
            (string Repository, string Branch) newKey = (newName, oldKey.Branch);
            DependencyBranchRow oldRow = this._dependencyBranches[oldKey];
            this._dependencyBranches.Remove(oldKey);

            if (
                this._dependencyBranches.TryGetValue(newKey, out DependencyBranchRow? newRow)
                && newRow.LastUpdated >= oldRow.LastUpdated
            )
            {
                continue;
            }

            this._dependencyBranches[newKey] = oldRow with { Repository = newName };
        }
    }

    // Only the per-repository event feed keys; the new name's value, if any, is kept.
    private void MovePollingStates(string oldName, string newName)
    {
        foreach (string prefix in RepositoryPollingStatePrefixes)
        {
            if (this._pollingStates.Remove(key: prefix + oldName, out string? value))
            {
                this._pollingStates.TryAdd(key: prefix + newName, value: value);
            }
        }
    }

    private void MoveRepo(string oldName, string newName, long repositoryId)
    {
        this._repositoryIds.Remove(oldName);

        if (this._repos.Remove(key: oldName, out bool isActive))
        {
            this._repos.TryAdd(key: newName, value: isActive);
        }

        if (this._repos.ContainsKey(newName))
        {
            this._repositoryIds[newName] = repositoryId;
        }
    }
}
