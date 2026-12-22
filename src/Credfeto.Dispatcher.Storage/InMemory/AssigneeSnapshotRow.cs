using System.Collections.Generic;
using System.Diagnostics;

namespace Credfeto.Dispatcher.Storage.InMemory;

[DebuggerDisplay("{Repository}#{Id}: {Logins.Count} assignees")]
public sealed record AssigneeSnapshotRow(string Repository, int Id, IReadOnlyList<string> Logins);
