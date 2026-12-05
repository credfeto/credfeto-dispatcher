using System;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Services;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests.Services;

public sealed class RepositoryNamesTests : TestBase
{
    private static readonly NotificationRepository NotificationRepository = new(
        FullName: "owner/repo",
        Url: new Uri("https://api.github.com/repos/owner/repo")
    );

    [Fact]
    public void ToItemRepository_WhenServedUnderTheRequestedName_KeepsTheNotificationUrl()
    {
        ItemRepository repository = RepositoryNames.ToItemRepository(
            htmlUrl: "https://github.com/owner/repo/issues/10",
            notificationRepository: NotificationRepository
        );

        Assert.Equal(expected: "owner", actual: repository.Owner);
        Assert.Equal(expected: "repo", actual: repository.Name);
        Assert.Equal(expected: NotificationRepository.Url, actual: repository.Url);
    }

    [Fact]
    public void ToItemRepository_WhenServedUnderAnotherName_UsesTheCurrentName()
    {
        ItemRepository repository = RepositoryNames.ToItemRepository(
            htmlUrl: "https://github.com/new-owner/renamed/pull/7",
            notificationRepository: NotificationRepository
        );

        Assert.Equal(expected: "new-owner", actual: repository.Owner);
        Assert.Equal(expected: "renamed", actual: repository.Name);
        Assert.Equal(expected: new Uri("https://github.com/new-owner/renamed"), actual: repository.Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("issues/10")]
    [InlineData("https://github.com/owner")]
    public static void ToItemRepository_WhenTheUrlHasNoRepository_FallsBackToTheNotificationRepository(string? htmlUrl)
    {
        ItemRepository repository = RepositoryNames.ToItemRepository(
            htmlUrl: htmlUrl,
            notificationRepository: NotificationRepository
        );

        Assert.Equal(expected: "owner", actual: repository.Owner);
        Assert.Equal(expected: "repo", actual: repository.Name);
        Assert.Equal(expected: NotificationRepository.Url, actual: repository.Url);
    }
}
