using Credfeto.Dispatcher.Storage.Valkey;
using Microsoft.Extensions.DependencyInjection;

namespace Credfeto.Dispatcher.Storage;

public static class StorageSetup
{
    public static IServiceCollection AddStorage(this IServiceCollection services)
    {
        return services.AddValkeyStorage();
    }
}
