using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.InMemory;

// Repository ids and renames (migration 022), with the same rules as the Repos_* procedures.
public sealed partial class InMemoryDispatcherStore
{
    // The per-repository keys RepoEventPoller.BuildFeeds writes; order is irrelevant, each is moved on its own.
    private static readonly string[] RepositoryPollingStatePrefixes =
    [
        "events.repo.etag:",
        "events.repo.lastid:",
        "events.repo.seen:",
    ];

    private readonly Dictionary<string, long> _repositoryIds = [with(StringComparer.Ordinal)];

    internal IReadOnlyList<StoredRepository> GetStoredRepositories()
    {
        lock (this._gate)
        {
            // Ordered by name so callers see a stable order, as Repos_GetStored returns it.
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
    }

    internal void RecordRepositoryIds(IReadOnlyList<RepositoryIdentity> repositories)
    {
        lock (this._gate)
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

                this._version++;
                this._repositoryIds[repository.Repository] = repository.RepositoryId;
            }
        }
    }

    internal void RenameRepository(string oldName, string newName, long repositoryId)
    {
        if (string.Equals(a: oldName, b: newName, comparisonType: StringComparison.Ordinal))
        {
            return;
        }

        lock (this._gate)
        {
            this._version++;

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
            this.MoveDependencyBranchesNoLock(oldName: oldName, newName: newName);
            this.MovePollingStatesNoLock(oldName: oldName, newName: newName);
            this.MoveRepoNoLock(oldName: oldName, newName: newName, repositoryId: repositoryId);
        }
    }

    // Each item keeps the row with the newer LastUpdated (the row already under the new name on a tie), and the
    // children (assignees, commit authors) of the row kept, never a union of both.
    private static void MoveItems<TRow>(
        Dictionary<(string Repository, int Id), TRow> items,
        IReadOnlyList<Dictionary<(string Repository, int Id), string[]>> children,
        string oldName,
        string newName,
        Func<TRow, DateTimeOffset> lastUpdated,
        Func<TRow, string, TRow> rename
    )
    {
        foreach (
            (string Repository, int Id) oldKey in items
                .Keys.Where(key =>
                    string.Equals(a: key.Repository, b: oldName, comparisonType: StringComparison.Ordinal)
                )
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
        foreach (Dictionary<(string Repository, int Id), string[]> child in children)
        {
            foreach (
                (string Repository, int Id) oldKey in child
                    .Keys.Where(key =>
                        string.Equals(a: key.Repository, b: oldName, comparisonType: StringComparison.Ordinal)
                    )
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
        IReadOnlyList<Dictionary<(string Repository, int Id), string[]>> children,
        (string Repository, int Id) key
    )
    {
        foreach (Dictionary<(string Repository, int Id), string[]> child in children)
        {
            child.Remove(key);
        }
    }

    private static void MoveChildren(
        IReadOnlyList<Dictionary<(string Repository, int Id), string[]>> children,
        (string Repository, int Id) oldKey,
        (string Repository, int Id) newKey
    )
    {
        foreach (Dictionary<(string Repository, int Id), string[]> child in children)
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

    private void MoveDependencyBranchesNoLock(string oldName, string newName)
    {
        foreach (
            (string Repository, string Branch) oldKey in this
                ._dependencyBranches.Keys.Where(key =>
                    string.Equals(a: key.Repository, b: oldName, comparisonType: StringComparison.Ordinal)
                )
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
    private void MovePollingStatesNoLock(string oldName, string newName)
    {
        foreach (string prefix in RepositoryPollingStatePrefixes)
        {
            if (this._pollingStates.Remove(key: prefix + oldName, out string? value))
            {
                this._pollingStates.TryAdd(key: prefix + newName, value: value);
            }
        }
    }

    private void MoveRepoNoLock(string oldName, string newName, long repositoryId)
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

    private Dictionary<string, long> ExportRepositoryIdsNoLock()
    {
        return new(this._repositoryIds, StringComparer.Ordinal);
    }

    // Snapshots written before repository ids were tracked have none.
    private void ImportRepositoryIdsNoLock(Dictionary<string, long>? source)
    {
        this._repositoryIds.Clear();

        foreach (KeyValuePair<string, long> entry in source ?? [])
        {
            this._repositoryIds[entry.Key] = entry.Value;
        }
    }
}
