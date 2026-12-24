using System.Linq;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.Storage.Configuration;
using Credfeto.Dispatcher.Storage.Services;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests;

public sealed class StorageSetupTests : TestBase
{
    [Fact]
    public void AddStorageRegistersTheValkeyImplementations()
    {
        IServiceCollection services = new ServiceCollection().AddStorage();

        AssertRegistered<IValidateOptions<ValkeyConfiguration>, ValkeyConfigurationValidator>(services);
        AssertRegistered<IValkeyDatabase, ValkeyDatabase>(services);
        AssertRegistered<ValkeyDispatcherStore, ValkeyDispatcherStore>(services);
        AssertRegistered<IActiveRepoTracker, ValkeyActiveRepoTracker>(services);
        AssertRegistered<IDependencyBranchStore, ValkeyDependencyBranchStore>(services);
        AssertRegistered<IETagStore, ValkeyETagStore>(services);
        AssertRegistered<IFeedFreshnessStore, FeedFreshnessStore>(services);
        AssertRegistered<INotificationStateTracker, ValkeyNotificationStateTracker>(services);
        AssertRegistered<IRepositoryRenameStore, ValkeyRepositoryRenameStore>(services);
        AssertRegistered<IWorkItemRepository, ValkeyWorkItemRepository>(services);
    }

    private static void AssertRegistered<TService, TImplementation>(IServiceCollection services)
        where TImplementation : TService
    {
        Assert.Contains(
            collection: services.Where(descriptor => descriptor.ServiceType == typeof(TService)),
            filter: descriptor => descriptor.ImplementationType == typeof(TImplementation)
        );
    }
}
