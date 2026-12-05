using System;
using System.Net;
using System.Net.Http;
using Credfeto.Dispatcher.GitHub.Services;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests.Services;

public sealed class GitHubRedirectsTests : TestBase
{
    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public static void TryGetRedirectPath_WhenRedirectedToAnAbsoluteUrl_KeepsOnlyThePathAndQuery(
        HttpStatusCode statusCode
    )
    {
        using HttpResponseMessage response = new(statusCode);
        response.Headers.Location = new Uri("https://api.github.com/repositories/42/issues?page=2");

        bool found = GitHubRedirects.TryGetRedirectPath(response: response, out string? relativeUrl);

        Assert.True(found, userMessage: "Expected the redirect to be followed");
        Assert.Equal(expected: "repositories/42/issues?page=2", actual: relativeUrl);
    }

    [Fact]
    public void TryGetRedirectPath_WhenRedirectedToARelativeUrl_DropsTheLeadingSlash()
    {
        using HttpResponseMessage response = new(HttpStatusCode.MovedPermanently);
        response.Headers.Location = new Uri("/repositories/42", UriKind.Relative);

        bool found = GitHubRedirects.TryGetRedirectPath(response: response, out string? relativeUrl);

        Assert.True(found, userMessage: "Expected the redirect to be followed");
        Assert.Equal(expected: "repositories/42", actual: relativeUrl);
    }

    [Fact]
    public void TryGetRedirectPath_WhenNotARedirect_ReturnsFalse()
    {
        using HttpResponseMessage response = new(HttpStatusCode.OK);
        response.Headers.Location = new Uri("https://api.github.com/repositories/42");

        bool found = GitHubRedirects.TryGetRedirectPath(response: response, out string? relativeUrl);

        Assert.False(found, userMessage: "Expected a non-redirect to be left alone");
        Assert.Null(relativeUrl);
    }

    [Fact]
    public void TryGetRedirectPath_WhenTheRedirectHasNoPath_ReturnsFalse()
    {
        using HttpResponseMessage response = new(HttpStatusCode.MovedPermanently);
        response.Headers.Location = new Uri("https://api.github.com/");

        bool found = GitHubRedirects.TryGetRedirectPath(response: response, out string? _);

        Assert.False(found, userMessage: "Expected a redirect to the root to be left alone");
    }
}
