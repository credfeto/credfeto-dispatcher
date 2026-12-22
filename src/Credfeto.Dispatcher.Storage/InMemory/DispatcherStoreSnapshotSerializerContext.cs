using System.Text.Json.Serialization;

namespace Credfeto.Dispatcher.Storage.InMemory;

[JsonSerializable(typeof(DispatcherStoreSnapshotData))]
public sealed partial class DispatcherStoreSnapshotSerializerContext : JsonSerializerContext;
