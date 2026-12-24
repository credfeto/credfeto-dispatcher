using System.Text.Json.Serialization;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

// Decodes the rows the store writes to Valkey, using the same default options as production, so a
// test reading a stored value also checks the stored format.
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Default)]
[JsonSerializable(typeof(DependencyBranchRow))]
[JsonSerializable(typeof(IssueRow))]
[JsonSerializable(typeof(PullRequestRow))]
[JsonSerializable(typeof(string[]))]
internal sealed partial class StoredRowsSerializerContext : JsonSerializerContext;
