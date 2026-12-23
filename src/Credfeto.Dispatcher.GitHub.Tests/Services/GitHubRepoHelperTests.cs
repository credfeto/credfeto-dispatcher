using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.Services;
using Credfeto.Dispatcher.GitHub.Tests.Helpers;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Extensions;
using NSubstitute;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests.Services;

public sealed class GitHubRepoHelperTests : TestBase
{
    private const string EMPTY_JSON = "[]";

    private readonly IHttpClientFactory _httpClientFactory;

    public GitHubRepoHelperTests()
    {
        this._httpClientFactory = GetSubstitute<IHttpClientFactory>();
    }

    private GitHubRepoHelper CreateHelper()
    {
        return new(httpClientFactory: this._httpClientFactory, logger: this.GetTypedLogger<GitHubRepoHelper>());
    }

    [Fact]
    public async Task GetPagedAsync_WhenSuccessful_ReturnsNoFailureStatusAsync()
    {
        this._httpClientFactory.MockCreateClientWithResponse(
            clientName: "GitHub",
            httpStatusCode: HttpStatusCode.OK,
            responseMessage: EMPTY_JSON
        );

        GitHubRepoHelper helper = this.CreateHelper();

        (IReadOnlyList<TestRepository>? items, string? nextUrl, HttpStatusCode? failureStatus) =
            await helper.GetPagedAsync(
                url: "user/repos",
                jsonTypeInfo: TestRepositorySerializerContext.Default.TestRepositoryArray,
                cancellationToken: this.CancellationToken()
            );

        Assert.NotNull(items);
        Assert.Null(nextUrl);
        Assert.Null(failureStatus);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetPagedAsync_WhenRequestFails_ReturnsMatchingFailureStatusAsync(HttpStatusCode statusCode)
    {
        this._httpClientFactory.MockCreateClientWithResponse(clientName: "GitHub", httpStatusCode: statusCode);

        GitHubRepoHelper helper = this.CreateHelper();

        (IReadOnlyList<TestRepository>? items, string? nextUrl, HttpStatusCode? failureStatus) =
            await helper.GetPagedAsync(
                url: "user/repos",
                jsonTypeInfo: TestRepositorySerializerContext.Default.TestRepositoryArray,
                cancellationToken: this.CancellationToken()
            );

        Assert.Null(items);
        Assert.Null(nextUrl);
        Assert.Equal(expected: statusCode, actual: failureStatus);
    }

    [Fact]
    public async Task GetWithETagAsync_WhenRepositoryWasRenamed_FollowsTheRedirectOnTheBaseAddressAsync()
    {
        const string renamedRepoJson = """{"id": 42, "full_name": "owner/renamed"}""";

        using SequencedResponseHandler handler = new(
            new SequencedResponse(
                StatusCode: HttpStatusCode.MovedPermanently,
                Content: null,
                ETag: null,
                LinkUrl: null,
                Location: new System.Uri("https://api.github.com/repositories/42")
            ),
            new SequencedResponse(StatusCode: HttpStatusCode.OK, Content: renamedRepoJson, ETag: null, LinkUrl: null)
        );
        using HttpClient client = new(handler: handler, disposeHandler: false)
        {
            BaseAddress = new System.Uri("https://proxy.example/api/"),
        };
        this._httpClientFactory.CreateClient("GitHub").Returns(client);

        GitHubRepoHelper helper = this.CreateHelper();

        ETagResult<TestRepository> result = await helper.GetWithETagAsync(
            url: "repos/owner/repo",
            jsonTypeInfo: TestRepositorySerializerContext.Default.TestRepository,
            eTag: null,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result.Item);
        Assert.Equal(expected: 42, actual: result.Item.Id);
        Assert.Equal(expected: "owner/renamed", actual: result.Item.FullName);
        Assert.Equal(
            expected:
            [
                new System.Uri("https://proxy.example/api/repos/owner/repo"),
                new System.Uri("https://proxy.example/api/repositories/42"),
            ],
            actual: handler.RequestUris
        );
    }

    [Fact]
    public async Task GetWithETagAsync_WhenRedirectHasNoLocation_ReturnsTheRedirectAsAFailureAsync()
    {
        using SequencedResponseHandler handler = new(
            new SequencedResponse(StatusCode: HttpStatusCode.MovedPermanently, Content: null, ETag: null, LinkUrl: null)
        );
        using HttpClient client = new(handler: handler, disposeHandler: false)
        {
            BaseAddress = new System.Uri("https://proxy.example/"),
        };
        this._httpClientFactory.CreateClient("GitHub").Returns(client);

        GitHubRepoHelper helper = this.CreateHelper();

        ETagResult<TestRepository> result = await helper.GetWithETagAsync(
            url: "repos/owner/repo",
            jsonTypeInfo: TestRepositorySerializerContext.Default.TestRepository,
            eTag: null,
            cancellationToken: this.CancellationToken()
        );

        Assert.Null(result.Item);
        Assert.Equal(expected: HttpStatusCode.MovedPermanently, actual: result.FailureStatus);
        Assert.Single(handler.RequestUris);
    }

    [Fact]
    public async Task GetPagedWithETagAsync_WhenStoredETagProvided_SendsIfNoneMatchHeaderAsync()
    {
        (HttpClient client, FixedResponseHandler handler) = HttpClientTestFactory.CreateWithHandler(
            statusCode: HttpStatusCode.OK,
            content: EMPTY_JSON
        );
        this._httpClientFactory.CreateClient("GitHub").Returns(client);

        GitHubRepoHelper helper = this.CreateHelper();

        _ = await helper.GetPagedWithETagAsync(
            url: "repos/owner/repo/events",
            jsonTypeInfo: TestRepositorySerializerContext.Default.TestRepositoryArray,
            eTag: "\"stored-etag\"",
            cancellationToken: this.CancellationToken()
        );

        Assert.Equal(expected: "\"stored-etag\"", actual: handler.LastRequestIfNoneMatch);
    }

    [Fact]
    public async Task GetPagedWithETagAsync_WhenNotModified_ReturnsNotModifiedWithNoItemsAsync()
    {
        this._httpClientFactory.CreateClient("GitHub")
            .Returns(HttpClientTestFactory.Create(HttpStatusCode.NotModified));

        GitHubRepoHelper helper = this.CreateHelper();

        PagedETagResult<TestRepository> result = await helper.GetPagedWithETagAsync(
            url: "repos/owner/repo/events",
            jsonTypeInfo: TestRepositorySerializerContext.Default.TestRepositoryArray,
            eTag: "\"stored-etag\"",
            cancellationToken: this.CancellationToken()
        );

        Assert.Null(result.Items);
        Assert.Null(result.NextUrl);
        Assert.Null(result.ETag);
        Assert.True(result.NotModified, userMessage: "Expected response to be reported as not modified");
        Assert.Null(result.PollIntervalSeconds);
    }

    [Fact]
    public async Task GetPagedWithETagAsync_WhenSuccessful_ReturnsResponseETagAndPollIntervalAsync()
    {
        (HttpClient client, FixedResponseHandler _) = HttpClientTestFactory.CreateWithHandler(
            statusCode: HttpStatusCode.OK,
            content: EMPTY_JSON,
            eTag: "\"new-etag\"",
            pollIntervalSeconds: 90
        );
        this._httpClientFactory.CreateClient("GitHub").Returns(client);

        GitHubRepoHelper helper = this.CreateHelper();

        PagedETagResult<TestRepository> result = await helper.GetPagedWithETagAsync(
            url: "repos/owner/repo/events",
            jsonTypeInfo: TestRepositorySerializerContext.Default.TestRepositoryArray,
            eTag: null,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result.Items);
        Assert.Null(result.NextUrl);
        Assert.Equal(expected: "\"new-etag\"", actual: result.ETag);
        Assert.False(result.NotModified, userMessage: "Expected response to not be reported as not modified");
        Assert.Equal(expected: 90, actual: result.PollIntervalSeconds);
    }
}
