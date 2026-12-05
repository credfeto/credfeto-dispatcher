using System.Diagnostics;

namespace Credfeto.Dispatcher.GitHub.DataTypes;

// A repository name the store holds rows for; RepositoryId is null until the id has been recorded.
[DebuggerDisplay("{Repository} ({RepositoryId})")]
public sealed record StoredRepository(string Repository, long? RepositoryId);
