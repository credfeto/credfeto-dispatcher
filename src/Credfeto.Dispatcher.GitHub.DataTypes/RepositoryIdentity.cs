using System.Diagnostics;

namespace Credfeto.Dispatcher.GitHub.DataTypes;

// A repository's current full name and its GitHub database id, which survives a rename or transfer.
[DebuggerDisplay("{Repository} ({RepositoryId})")]
public sealed record RepositoryIdentity(string Repository, long RepositoryId);
