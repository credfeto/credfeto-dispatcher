using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.GitHub.Interfaces;
using Credfeto.Dispatcher.GitHub.Services;
using Credfeto.Dispatcher.GitHub.Tests.Helpers;
using FunFair.Test.Common;
using NSubstitute;
using Xunit;

namespace Credfeto.Dispatcher.GitHub.Tests.Services;

public sealed class PullRequestDetailFetcherTests : TestBase
{
    private const string PR_API_URL = "https://api.github.com/repos/owner/repo/pulls/42";

    private const string OPEN_PR_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "headRefName": "feature/x",
                "createdAt": "2026-11-20T10:00:00Z",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": []}
              }
            }
          }
        }
        """;

    private const string DRAFT_PR_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": true,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": []}
              }
            }
          }
        }
        """;

    private const string CLOSED_PR_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "CLOSED",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": []}
              }
            }
          }
        }
        """;

    private const string MERGED_PR_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "MERGED",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": []}
              }
            }
          }
        }
        """;

    private const string PR_WITH_ASSIGNEES_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": [{"login": "alice"}, {"login": "bob"}]},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": []}
              }
            }
          }
        }
        """;

    private const string PR_WITH_LABELS_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": [{"name": "bug"}, {"name": "enhancement"}]},
                "comments": {"nodes": []},
                "reviews": {"nodes": []}
              }
            }
          }
        }
        """;

    private const string OPEN_PR_WITH_COMMENT_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": [{"body": "A test comment", "author": {"login": "reviewer"}, "url": "https://github.com/owner/repo/issues/42#issuecomment-1", "createdAt": "2024-01-01T00:00:00Z"}]},
                "reviews": {"nodes": []}
              }
            }
          }
        }
        """;

    private const string OPEN_PR_WITH_CHANGES_REQUESTED_REVIEW_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": [{"state": "CHANGES_REQUESTED", "body": "Please fix this", "author": {"login": "reviewer"}, "url": "https://github.com/owner/repo/pull/42#pullrequestreview-1", "submittedAt": "2024-01-01T00:00:00Z"}]}
              }
            }
          }
        }
        """;

    private const string OPEN_PR_WITH_APPROVED_REVIEW_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": [{"state": "APPROVED", "body": "Looks good", "author": {"login": "reviewer"}, "url": "https://github.com/owner/repo/pull/42#pullrequestreview-1", "submittedAt": "2024-01-01T00:00:00Z"}]}
              }
            }
          }
        }
        """;

    private const string OPEN_PR_WITH_PENDING_REVIEW_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": [
                  {"state": "APPROVED", "body": "Looks good", "author": {"login": "reviewer"}, "url": "https://github.com/owner/repo/pull/42#pullrequestreview-1", "submittedAt": "2024-01-01T00:00:00Z"},
                  {"state": "PENDING", "body": null, "author": {"login": "owner"}, "url": "https://github.com/owner/repo/pull/42#pullrequestreview-2", "submittedAt": null}
                ]}
              }
            }
          }
        }
        """;

    private const string OPEN_PR_WITH_LINKED_ITEMS_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": "Closes #10\nFixes #11",
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": []},
                "closingIssuesReferences": {
                  "nodes": [
                    {"number": 10, "labels": {"nodes": [{"name": "AI-Work"}]}, "assignees": {"nodes": [{"login": "alice"}]}},
                    {"number": 11, "labels": {"nodes": []}, "assignees": {"nodes": []}}
                  ]
                }
              }
            }
          }
        }
        """;

    private const string OPEN_PR_WITH_COMMITS_JSON = """
        {
          "data": {
            "repository": {
              "pullRequest": {
                "number": 42,
                "title": "Test PR",
                "state": "OPEN",
                "isDraft": false,
                "url": "https://github.com/owner/repo/pull/42",
                "body": null,
                "headRefOid": "abc123",
                "baseRef": {"name": "main"},
                "assignees": {"nodes": []},
                "labels": {"nodes": []},
                "comments": {"nodes": []},
                "reviews": {"nodes": []},
                "commits": {
                  "nodes": [
                    {"commit": {"author": {"user": {"login": "alice"}}}},
                    {"commit": {"author": {"user": {"login": "alice"}}}},
                    {"commit": {"author": {"user": null}}}
                  ]
                }
              }
            }
          }
        }
        """;

    private const string WORKFLOW_RUNS_WITH_FAILURE_JSON = """
        {
          "workflow_runs": [{
            "name": "CI",
            "status": "completed",
            "conclusion": "failure",
            "html_url": "https://github.com/owner/repo/actions/runs/123"
          }]
        }
        """;

    private const string WORKFLOW_RUNS_ALL_PASSED_JSON = """
        {
          "workflow_runs": [{
            "name": "CI",
            "status": "completed",
            "conclusion": "success",
            "html_url": "https://github.com/owner/repo/actions/runs/123"
          }]
        }
        """;

    private readonly System.Net.Http.IHttpClientFactory _httpClientFactory;
    private readonly IPullRequestDetailFetcher _fetcher;

    public PullRequestDetailFetcherTests()
    {
        this._httpClientFactory = GetSubstitute<System.Net.Http.IHttpClientFactory>();
        this._fetcher = new PullRequestDetailFetcher(
            httpClientFactory: this._httpClientFactory,
            logger: this.GetTypedLogger<PullRequestDetailFetcher>()
        );
    }

    private static HttpClient CreateClient(HttpStatusCode statusCode, string? content = null)
    {
        FixedResponseHandler? handler = new(statusCode: statusCode, content: content);

        try
        {
            HttpClient client = new(handler: handler, disposeHandler: true)
            {
                BaseAddress = new Uri("https://api.github.com/"),
            };
            handler = null;

            return client;
        }
        finally
        {
            handler?.Dispose();
        }
    }

    private static GitHubNotification BuildNotification(string type, string reason) =>
        CreateNotification(type: type, reason: reason, subjectUrl: new Uri(PR_API_URL));

    private static GitHubNotification BuildNotificationWithNullUrl(string type, string reason) =>
        CreateNotification(type: type, reason: reason, subjectUrl: null);

    private static GitHubNotification CreateNotification(string type, string reason, Uri? subjectUrl)
    {
        return new GitHubNotification(
            Id: "1",
            Reason: reason,
            Subject: new NotificationSubject(Title: "Test PR", Url: subjectUrl, Type: type),
            Repository: new NotificationRepository(
                FullName: "owner/repo",
                Url: new Uri("https://github.com/owner/repo")
            ),
            UpdatedAt: new DateTimeOffset(
                year: 2024,
                month: 1,
                day: 1,
                hour: 0,
                minute: 0,
                second: 0,
                offset: TimeSpan.Zero
            ),
            Unread: true
        );
    }

    [Fact]
    public async Task ReturnsNullWhenSubjectUrlIsNullAsync()
    {
        GitHubNotification notification = BuildNotificationWithNullUrl(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task ReturnsNullForNonPullRequestTypeAsync()
    {
        GitHubNotification notification = BuildNotification(type: "Issue", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task ReturnsNullWhenPullRequestApiFailsAsync()
    {
        using HttpClient client = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(client);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task ReturnsPullRequestDetailsForOpenPrAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "Open", actual: result.Status);
        Assert.True(
            result.HasDetail,
            userMessage: "Expected notification-fetched details to be marked as having detail"
        );
    }

    [Fact]
    public async Task TakesTheRepositoryNameFromThePullRequestUrlWhenTheRepositoryWasRenamedAsync()
    {
        string renamedPrJson = OPEN_PR_JSON.Replace(
            oldValue: "https://github.com/owner/repo/pull/42",
            newValue: "https://github.com/owner/renamed/pull/42",
            comparisonType: StringComparison.Ordinal
        );
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, renamedPrJson);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "owner", actual: result.Repository.Owner);
        Assert.Equal(expected: "renamed", actual: result.Repository.Name);
        Assert.Equal(expected: new Uri("https://github.com/owner/renamed"), actual: result.Repository.Url);
    }

    [Fact]
    public async Task MapsHeadCommitBranchAndCreationTimeAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: BuildNotification(type: "PullRequest", reason: "mention"),
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "abc123", actual: result.HeadSha);
        Assert.Equal(expected: "feature/x", actual: result.HeadRef);
        Assert.Equal(
            expected: new DateTimeOffset(
                year: 2026,
                month: 11,
                day: 20,
                hour: 10,
                minute: 0,
                second: 0,
                offset: TimeSpan.Zero
            ),
            actual: result.CreatedAt
        );
    }

    [Fact]
    public async Task ReturnsPullRequestDetailsForDraftPrAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, DRAFT_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "Draft", actual: result.Status);
    }

    [Fact]
    public async Task ReturnsPullRequestDetailsForClosedPrAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, CLOSED_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "Closed", actual: result.Status);
    }

    [Fact]
    public async Task ReturnsPullRequestDetailsForMergedPrAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, MERGED_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "Closed", actual: result.Status);
    }

    [Fact]
    public async Task MapsTitleFromPullRequestAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "Test PR", actual: result.Title);
    }

    [Fact]
    public async Task MapsNumberFromPullRequestAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: 42, actual: result.Number);
    }

    [Fact]
    public async Task MapsHtmlUrlFromPullRequestAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: new Uri("https://github.com/owner/repo/pull/42"), actual: result.HtmlUrl);
    }

    [Fact]
    public async Task MapsAssigneesFromPullRequestAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, PR_WITH_ASSIGNEES_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: 2, actual: result.Assignees.Count);
        Assert.Contains(expected: "alice", collection: result.Assignees, comparer: StringComparer.Ordinal);
        Assert.Contains(expected: "bob", collection: result.Assignees, comparer: StringComparer.Ordinal);
    }

    [Fact]
    public async Task MapsLabelsFromPullRequestAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, PR_WITH_LABELS_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: 2, actual: result.Labels.Count);
        Assert.Contains(expected: "bug", collection: result.Labels, comparer: StringComparer.Ordinal);
        Assert.Contains(expected: "enhancement", collection: result.Labels, comparer: StringComparer.Ordinal);
    }

    [Fact]
    public async Task ReturnsCommentsRegardlessOfNotificationReasonAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_WITH_COMMENT_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Single(result.Comments);
        Assert.Equal(expected: "reviewer", actual: result.Comments[0].Author);
        Assert.Equal(expected: "A test comment", actual: result.Comments[0].Body);
        Assert.Equal(
            expected: new Uri("https://github.com/owner/repo/issues/42#issuecomment-1"),
            actual: result.Comments[0].Url
        );
    }

    [Fact]
    public async Task ReturnsEmptyCommentsWhenCommentListIsEmptyAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Empty(result.Comments);
    }

    [Fact]
    public async Task ReturnsAllReviewsRegardlessOfNotificationReasonAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_WITH_CHANGES_REQUESTED_REVIEW_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Single(result.Reviews);
        Assert.Equal(expected: "CHANGES_REQUESTED", actual: result.Reviews[0].State);
        Assert.Equal(expected: "Please fix this", actual: result.Reviews[0].Body);
        Assert.Equal(expected: "reviewer", actual: result.Reviews[0].Author);
    }

    [Fact]
    public async Task ReturnsApprovedReviewInReviewsListAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_WITH_APPROVED_REVIEW_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Single(result.Reviews);
        Assert.Equal(expected: "APPROVED", actual: result.Reviews[0].State);
    }

    [Fact]
    public async Task SkipsPendingReviewWithNullSubmittedAtAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_WITH_PENDING_REVIEW_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Single(result.Reviews);
        Assert.Equal(expected: "APPROVED", actual: result.Reviews[0].State);
    }

    [Fact]
    public async Task ReturnsRunsAlwaysNotOnlyForCiActivityAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient runsClient = CreateClient(HttpStatusCode.OK, WORKFLOW_RUNS_WITH_FAILURE_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, runsClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Single(result.Runs);
        Assert.Equal(expected: "CI", actual: result.Runs[0].Name);
        Assert.Equal(expected: "failure", actual: result.Runs[0].Conclusion);
        Assert.Equal(expected: new Uri("https://github.com/owner/repo/actions/runs/123"), actual: result.Runs[0].Url);
    }

    [Fact]
    public async Task ReturnsSuccessRunsInRunsListAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient runsClient = CreateClient(HttpStatusCode.OK, WORKFLOW_RUNS_ALL_PASSED_JSON);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, runsClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Single(result.Runs);
        Assert.Equal(expected: "success", actual: result.Runs[0].Conclusion);
    }

    [Fact]
    public async Task ReturnsEmptyRunsWhenNoRunsExistAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Empty(result.Runs);
    }

    [Fact]
    public async Task ParsesLinkedItemsFromClosingIssuesReferencesAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_WITH_LINKED_ITEMS_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: 2, actual: result.LinkedItems.Count);
        Assert.Contains(result.LinkedItems, item => item.Number == 10);
        Assert.Contains(result.LinkedItems, item => item.Number == 11);

        LinkedItem issueTen = result.LinkedItems.Single(item => item.Number == 10);
        Assert.Contains(expected: "AI-Work", collection: issueTen.Labels, comparer: StringComparer.Ordinal);
        Assert.Contains(expected: "alice", collection: issueTen.Assignees, comparer: StringComparer.Ordinal);
    }

    [Fact]
    public async Task ReturnsEmptyLinkedItemsWhenNoClosingIssuesReferencesAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Empty(result.LinkedItems);
    }

    [Fact]
    public async Task ParsesDistinctCommitAuthorsFromPullRequestAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_WITH_COMMITS_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Equal(expected: ["alice"], actual: result.CommitAuthors);
    }

    [Fact]
    public async Task ReturnsEmptyCommitAuthorsWhenNoCommitsExistAsync()
    {
        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, OPEN_PR_JSON);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Empty(result.CommitAuthors);
    }

    [Fact]
    public async Task TruncatesLongCommentBodyAsync()
    {
        string longBody = new(c: 'x', count: 400);
        string prWithLongComment = $$$"""
            {
              "data": {
                "repository": {
                  "pullRequest": {
                    "number": 42,
                    "title": "Test PR",
                    "state": "OPEN",
                    "isDraft": false,
                    "url": "https://github.com/owner/repo/pull/42",
                    "body": null,
                    "headRefOid": "abc123",
                    "baseRef": {"name": "main"},
                    "assignees": {"nodes": []},
                    "labels": {"nodes": []},
                    "comments": {"nodes": [{"body": "{{{longBody}}}", "author": {"login": "reviewer"}, "url": "https://github.com/owner/repo/issues/42#issuecomment-1", "createdAt": "2024-01-01T00:00:00Z"}]},
                    "reviews": {"nodes": []}
                  }
                }
              }
            }
            """;

        using HttpClient graphQlClient = CreateClient(HttpStatusCode.OK, prWithLongComment);
        using HttpClient notFoundClient = CreateClient(HttpStatusCode.NotFound);
        this._httpClientFactory.CreateClient("GitHub").Returns(graphQlClient, notFoundClient);

        GitHubNotification notification = BuildNotification(type: "PullRequest", reason: "mention");

        PullRequestDetails? result = await this._fetcher.FetchAsync(
            notification: notification,
            cancellationToken: this.CancellationToken()
        );

        Assert.NotNull(result);
        Assert.Single(result.Comments);
        Assert.Equal(expected: 301, actual: result.Comments[0].Body.Length);
        Assert.True(
            result.Comments[0].Body.EndsWith(value: '…', comparisonType: StringComparison.Ordinal),
            userMessage: "Expected body to end with ellipsis"
        );
    }
}
