using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Credfeto.Dispatcher.GitHub.Tests.Helpers;

[DebuggerDisplay("{FullName}: {Id}")]
public sealed record TestRepository(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("full_name")] string FullName
);
