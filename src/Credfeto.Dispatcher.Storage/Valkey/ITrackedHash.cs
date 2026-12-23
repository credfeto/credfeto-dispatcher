using System.Collections.Generic;

namespace Credfeto.Dispatcher.Storage.Valkey;

public interface ITrackedHash
{
    string Name { get; }

    void Load(IReadOnlyDictionary<string, string> fields);

    ValkeyHashChange? TakeChange();
}
