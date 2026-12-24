using System.Text.Json.Serialization;
using Credfeto.Dispatcher.Storage.Database.Rows;

namespace Credfeto.Dispatcher.Storage.Valkey;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Default)]
[JsonSerializable(typeof(DependencyBranchRow))]
[JsonSerializable(typeof(IssueRow))]
[JsonSerializable(typeof(PullRequestRow))]
[JsonSerializable(typeof(string[]))]
internal sealed partial class ValkeySerializerContext : JsonSerializerContext;
