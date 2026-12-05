using System.Net.Http;
using Credfeto.Dispatcher.GitHub.Configuration;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.GitHub.Services;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests;

public sealed class GitHubSetupTests : DependencyInjectionTestsBase
{
    public GitHubSetupTests(ITestOutputHelper output)
        : base(output: output, dependencyInjectionRegistration: Configure) { }

    private static IServiceCollection Configure(IServiceCollection services)
    {
        return services
            .AddGitHub()
            .AddMockedService<IOptions<GitHubOptions>>(static o => o.Value.Returns(new GitHubOptions()))
            .AddMockedService<IActiveRepoTracker>()
            .AddMockedService<IETagStore>()
            .AddMockedService<IDependencyBranchStore>()
            .AddMockedService<IFeedFreshnessStore>()
            .AddMockedService<INotificationStateTracker>()
            .AddMockedService<IRepositoryRenameStore>()
            .AddMockedService<IWorkItemRepository>();
    }

    [Fact]
    public void GitHubHttpClientShouldNotFollowRedirectsItself()
    {
        using ServiceProvider serviceProvider = Configure(new ServiceCollection()).BuildServiceProvider();
        IHttpMessageHandlerFactory factory = serviceProvider.GetRequiredService<IHttpMessageHandlerFactory>();

        HttpMessageHandler handler = factory.CreateHandler("GitHub");

        while (handler is DelegatingHandler { InnerHandler: { } inner })
        {
            handler = inner;
        }

        SocketsHttpHandler primary = Assert.IsType<SocketsHttpHandler>(handler);
        Assert.False(
            condition: primary.AllowAutoRedirect,
            userMessage: "Redirects must be followed by GetFollowingRedirectAsync"
        );
    }

    [Fact]
    public void RepositoryRenameReconcilerShouldBeRegistered()
    {
        this.RequireService<IRepositoryRenameReconciler>();
    }

    [Fact]
    public void RepositoryRenameReconcilerShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IRepositoryRenameReconciler, RepositoryRenameReconciler>();
    }

    [Fact]
    public void WorkItemRefresherShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IWorkItemRefresher, WorkItemRefresher>();
    }

    [Fact]
    public void PullRequestCheckRefresherShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IPullRequestCheckRefresher, PullRequestCheckRefresher>();
    }

    [Fact]
    public void DependencyBranchMonitorShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IDependencyBranchMonitor, DependencyBranchMonitor>();
    }

    [Fact]
    public void PullRequestCheckTrackerShouldBeRegistered()
    {
        this.RequireService<PullRequestCheckTracker>();
    }

    [Fact]
    public void GitHubAuthVerifierShouldBeRegistered()
    {
        this.RequireService<IGitHubAuthVerifier>();
    }

    [Fact]
    public void GitHubAuthVerifierShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IGitHubAuthVerifier, GitHubAuthVerifier>();
    }

    [Fact]
    public void NotificationPollerShouldBeRegistered()
    {
        this.RequireService<INotificationPoller>();
    }

    [Fact]
    public void NotificationPollerShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<INotificationPoller, NotificationPoller>();
    }

    [Fact]
    public void NotificationFilterShouldBeRegistered()
    {
        this.RequireService<INotificationFilter>();
    }

    [Fact]
    public void NotificationFilterShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<INotificationFilter, NotificationFilter>();
    }

    [Fact]
    public void PullRequestDetailFetcherShouldBeRegistered()
    {
        this.RequireService<IPullRequestDetailFetcher>();
    }

    [Fact]
    public void PullRequestDetailFetcherShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IPullRequestDetailFetcher, PullRequestDetailFetcher>();
    }

    [Fact]
    public void WorkItemScannerShouldBeRegistered()
    {
        this.RequireService<IWorkItemScanner>();
    }

    [Fact]
    public void WorkItemScannerShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IWorkItemScanner, WorkItemScanner>();
    }

    [Fact]
    public void RepoEventPollerShouldBeRegistered()
    {
        this.RequireService<IRepoEventPoller>();
    }

    [Fact]
    public void RepoEventPollerShouldBeOfCorrectType()
    {
        this.RequireServiceInCollectionFor<IRepoEventPoller, RepoEventPoller>();
    }
}
