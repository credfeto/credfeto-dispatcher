using System.Collections.Generic;
using System.Diagnostics;

namespace Credfeto.Dispatcher.Storage.Valkey;

[DebuggerDisplay("{Hash}: {Set.Count} set, {Delete.Count} deleted")]
public sealed record ValkeyHashChange(
    string Hash,
    IReadOnlyList<KeyValuePair<string, string>> Set,
    IReadOnlyList<string> Delete
);
