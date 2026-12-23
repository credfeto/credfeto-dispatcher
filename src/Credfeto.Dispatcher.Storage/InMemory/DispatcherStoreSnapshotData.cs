using System.Collections.Generic;
using System.Diagnostics;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.InMemory;

// The on-disk shape of an InMemoryDispatcherStore snapshot. Repos/PollingStates have string
// keys, so System.Text.Json source generation handles them natively; only the tuple-keyed
// PullRequests/Issues dictionaries need flattening to a row array to round-trip.
[DebuggerDisplay(
    "Repos={Repos.Count}, PullRequests={PullRequests.Count}, Issues={Issues.Count}, PollingStates={PollingStates.Count}"
)]
public sealed record DispatcherStoreSnapshotData(
    Dictionary<string, bool> Repos,
    IReadOnlyList<PullRequestRow> PullRequests,
    IReadOnlyList<IssueRow> Issues,
    Dictionary<string, string> PollingStates,
    IReadOnlyList<AssigneeSnapshotRow>? PullRequestAssignees,
    IReadOnlyList<AssigneeSnapshotRow>? IssueAssignees,
    IReadOnlyList<AssigneeSnapshotRow>? PullRequestCommitAuthors,
    IReadOnlyList<DependencyBranchRow>? DependencyBranches = null,
    Dictionary<string, long>? RepositoryIds = null
);
