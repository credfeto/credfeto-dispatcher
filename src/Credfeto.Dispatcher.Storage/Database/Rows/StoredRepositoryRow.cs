using System.Diagnostics;

namespace Credfeto.Dispatcher.Storage.Database.Rows;

[DebuggerDisplay("{Repository} ({RepositoryId})")]
public sealed record StoredRepositoryRow(string Repository, long? RepositoryId);
