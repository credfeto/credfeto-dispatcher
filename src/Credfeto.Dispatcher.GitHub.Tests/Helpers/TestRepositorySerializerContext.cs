using System.Text.Json.Serialization;

namespace Credfeto.Dispatcher.GitHub.Tests.Helpers;

[JsonSerializable(typeof(TestRepository))]
[JsonSerializable(typeof(TestRepository[]))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
public sealed partial class TestRepositorySerializerContext : JsonSerializerContext;
