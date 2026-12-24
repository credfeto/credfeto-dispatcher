using System;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.Storage.Configuration;
using Credfeto.Dispatcher.Storage.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Credfeto.Dispatcher.Storage.Valkey;

public static class ValkeyStorageSetup
{
    public static IServiceCollection AddValkeyStorage(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        return services
            .AddSingleton<IValidateOptions<ValkeyConfiguration>, ValkeyConfigurationValidator>()
            .AddSingleton<IValkeyDatabase, ValkeyDatabase>()
            .AddSingleton<ValkeyDispatcherStore>()
            .AddSingleton<IActiveRepoTracker, ValkeyActiveRepoTracker>()
            .AddSingleton<IETagStore, ValkeyETagStore>()
            .AddSingleton<IFeedFreshnessStore, FeedFreshnessStore>()
            .AddSingleton<INotificationStateTracker, ValkeyNotificationStateTracker>()
            .AddSingleton<IDependencyBranchStore, ValkeyDependencyBranchStore>()
            .AddSingleton<IRepositoryRenameStore, ValkeyRepositoryRenameStore>()
            .AddSingleton<IWorkItemRepository, ValkeyWorkItemRepository>();
    }
}
