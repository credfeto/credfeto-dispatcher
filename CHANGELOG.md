# Changelog
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

<!--
Please ADD ALL Changes to the UNRELEASED SECTION and not a specific release
-->

## [Unreleased]
### Security
- Docker - move the runtime image to distroless cc-debian13 with ICU, pinned by digest - #317
- Stop /priorities leaking raw exception details (incl. SQL connection info); log them server-side
- Pin System.Security.Cryptography.Pkcs to 10.0.13 (GHSA-846f-f764-76mx, GHSA-2fmv-rv2c-59x7)
- Issue detail fetches use a relative path via the ApiBaseUrl proxy, failing if leaving it (#180)
- Remove committed server.pfx TLS private key; add a script to generate a dev certificate (#193)
### Added
- Track `depends/*`/`dependabot/*` branches in `DependencyBranches`; `db` MCP lists orphans (#294)
- `--self-test` switch: build the service provider and exit 0; Dockerfile runs it at build (#276)
- Enable Native AOT publishing for the server project
- Work item scanner background service polling repos for open PRs and issues to update state
- Work item scanner auto-discovers writable repos; AllowedOwners, AllowedRepos, ExcludedRepos filter
- Enable PublishTrimmed for release builds with trim-compatible EF config and options binding
- Store whether a PR branch is up-to-date with its base, exposed via WorkItem and /priorities
- LastUpdated field included in /priorities API response work items
- smoke-test script and Dockerfile gate checking the trimmed binary serves /priorities with HTTP 200
- Fuzzy case-insensitive label matching for LabelFilter and NoWorkFilter
- Expanded PullRequestDetails with comments, reviews, runs, linked items, body and up-to-date (#36)
- ItemRepository and LastNotification context to PullRequestDetails and IssueDetails for issue #35
- Return all work item details (status, whenClosed, isOnHold, hasLinkedPr) from /priorities
- Persist and return comment count, review decision, and failed CI check details for pull requests
- Include stuck dependabot PRs in /priorities at Security priority after a timeout (default 3h)
- Polling for modified issues that contain mentions of the configured user
- Freshness metadata (as_of, lag_seconds) on /priorities response to detect stale snapshots
- Poll GitHub Events API per-repo and per-owner feeds between full scans (Filter.PollEvents)
- Default PollIssueEdits and PollEvents to true so event polling is on without configuration
- Added Credfeto.Dispatcher.Storage.Database project using MSBuild.Sdk.SqlProj to build a DACPAC
- Fixed 001_InitialCreate to use IF NOT EXISTS guards for databases with EF Core-created tables
- Added X-Version response header middleware to expose server version on all HTTP responses
- Configurable rules to upgrade bot-authored PR priority by author, branch prefix and inactivity
- DefaultPriority on BotPrRule sets a baseline priority on match, escalating after the timeout
- Add X-Server response header containing the hostname of the machine serving the request
- Healthcheck entrypoint support in server binary
- GitHub API base URL configurable via GitHub:ApiBaseUrl so calls can be routed through a proxy
- Add in-memory implementations of the storage repositories as an alternative to SQL Server
- Add DatabaseConfiguration.Provider (SqlServer or InMemory) to select the storage backend at startup
- Order priorities globally by band (Security/Urgent PRs, PRs, issues), with owner/repo boosts
- Persist the in-memory store to a periodic JSON snapshot reloaded at startup (#210)
- Optional `user` query on GET /priorities excludes items assigned to others; persist PR assignees
- Add stateless MCP server on /mcp exposing priorities and db tools for AI assistants (#247)
- Event poller refreshes PRs on new dependency branches and issues on issue-numbered branches (#292)
### Fixed
- SQLFluff LT02: reindent Repos_Rename VALUES rows in db/ and migration 022 (whitespace only)
- Apply the Logging:LogLevel levels and category overrides to Serilog (#308)
- Move container base to runtime-deps 11.0 resolute chiseled-extra so the AOT binary starts (#276)
- /priorities no longer hides issues behind an unadopted open PR assigned only to others (#260)
- EF Core comparers trimmed away causing MissingMethodException; keep EF Core and Ben.Demystifier
- preserve EF Core migration types as trimmer roots to prevent missing-table errors at runtime
- suppress IL2026 trim errors in EF Core migration Up methods and snapshot using composite keys
- Debug logging for repo exclusion reasons in WorkItemScanner discovery
- Use EphemeralKeySet when loading HTTPS certificate to fix Docker container startup failure
- Priorities endpoint: exclude PRs and issues from deleted, archived or inaccessible repos
- Priorities endpoint: only exclude issues whose linked PR is currently open
- Filter out PRs and issues from archived or disabled repositories from /priorities output
- Urgent and Security priority issues are no longer suppressed when a repo has an open or draft PR
- Closed issues and merged PRs no longer appear as open in /priorities (closes #105)
- Replaced SQLite EF Core migrations with a SQL Server InitialCreate; removed dead Provider property
- Stop crashing with ArgumentNullException on GitHub PR or issue events with a null html_url
- Create SQL Server database catalog on startup if it does not already exist before running migrations
- Filter issues with open linked PRs from priorities endpoint
- Remove work items for repos that become inaccessible during scan
- Fixed SQLFLUFF RF04 lint violations by quoting [Target] and [Source] aliases in MERGE procedures
- Docker smoke test skips database migrations when no connection string is configured
- Rewrote stored procedures to use CTEs instead of functions in filter predicates (non-sargable)
- LabelFilter ignores empty/whitespace entries, so an override of [""] disables label filtering
- DateTimeOffset columns read correctly; updated Credfeto.Database.Source.Generation to 1.2.209.2134
- /priorities endpoint returns a structured error response rather than an empty HTTP 500
- Repo discovery partial failure (nil page) no longer updates the active repo list with partial data
- Fixed DACPAC not generated on Linux by renaming SQL project from .sqlproj to .csproj
- Fixed SQL analyzer violations in stored procedures: NOT IN, CASE without ELSE, one-letter aliases
- Added .tsqllintignore to exclude generated build artefacts in bin/obj directories from SQL linting
- SQL code analysis violations in stored procedures: replaced IN predicate, added ELSE NULL to CASE
- Suppress IL2104 trim warnings by preserving Microsoft.Data.SqlClient and ConfigurationManager
- Urgent and security priority issues always appear in the work item list, bypassing maxIssues
- Closed issues and PRs with a reason outside the Reasons filter now leave the queue within one poll
- Link issues to open PRs from PR-linked references so /priorities returns the PR, not the issue
- Notification poller forces a fresh poll on empty ETag; scan every 30 min; DB timestamp columns
- Issues_LinkPullRequest computes @now internally, fixing a runtime error when linking PRs
- Suppress Polly HTTP resilience telemetry noise and fix Task.Delay cancellation on shutdown
- Handle missing URL in RepoEventPoller notifications without throwing ArgumentNullException
- Adopted bot PRs bypass the label filter when an adoption rule matches
- Pollers read the cached active repo list instead of calling DiscoverReposAsync every cycle
- Return a generic 500 ProblemDetails from /priorities on unhandled exceptions, not stack traces
- Rethrow OperationCanceledException from /priorities so ASP.NET Core aborts the response cleanly
- Updated MSBuild.Sdk.SqlProj from 4.2.0 to 4.3.0 to fix a SQLPROJ0002 --warnaserror build failure
- PRs resolving their own assigned AI-Work issue appear in /priorities without a matching label
- Apply the AI-Work linked-issue bypass in full scan and Events poller; Events poller filters labels
- Discovery pagination stays on the configured API base, not GitHub's Link host, fixing proxy use
- Add HOLDLOCK to Upsert MERGE statements to prevent PK violations from concurrent pollers
- Align DACPAC project with deployed migrations (drop dead NotificationQueue, fix procedure drift)
- scripts/smoke-test.sh writes its log and response under PUBLISH_DIR, not fixed /tmp paths
- Repo scan only deletes stored PRs and issues when the repo is confirmed gone (404/410)
- Preserve notification-derived PR fields (review decision, failed checks) across upserts
- Startup GitHub auth check no longer consumes the notifications ETag, dropping the backlog
- Notifications ETag persisted only after a polled batch is fully processed
- Container healthcheck now detects an unresponsive server instead of always reporting healthy
- Dedupe repository CSV in Repos_SetActive and *_RemoveForRepositories to avoid MERGE/PK errors (#189)
- Poll GitHub repo/owner event feeds with ETags and honour X-Poll-Interval to avoid rate limits
- Pending (unsubmitted) pull request reviews no longer abort notification processing
- RepoEventPoller applies polled events oldest-first so the newest event's state wins (#181)
- Background polling loops exit only on the stopping token; other cancellations are logged (#196)
- Bot-PR adoption timeout keeps the higher of the rule and label-derived priority (#195)
- Issue detail fetching uses a relative URL via the ApiBaseUrl proxy instead of bypassing it (#180)
- Repo event poller handles late events and reads past the first page, catching label changes fast
- /priorities no longer hides issues behind Blocked PRs or PRs the user has not committed to (#255)
- Full scan and repo event poller store commit authors of enriched PRs for the committer rule (#255)
- Priorities endpoint: MaxIssues now caps regular issues per owner (#257)
- Priority labels read regardless of order, so the highest priority label wins (#184)
- Notification poller pages through all notifications, committing the ETag only after all (#183)
- Mention poller no longer advances its since watermark when a page fetch fails (#182)
- Failed check names stored as a JSON array so names with commas round-trip; legacy still read (#194)
- Health check now logs failure reason to console instead of using NullLogger
- Database and GitHub options use ValidateOnStart() so invalid config fails at startup (#284)
- /priorities refreshes continuously: event poller re-reads touched PRs and re-checks CI state (#292)
- Event poller re-reads plain issues when a human comments, within MaxEventRefreshesPerPoll (#292)
- PullRequestEvents no longer dropped: every PR event re-reads that PR by number (#292)
- Event poller carries over-budget re-reads to the next poll; /priorities asOf no longer stalls (#296)
- Repository renames followed by GitHub repository id; old-name rows merged, auto-migrated (#303)
- Set persist-credentials: false on repo-owned actions/checkout steps
- AOT binary starts on Debian 13: glibc-compat shim for libm float calls bound to GLIBC_2.43 (#317)
- Import NativeAot.props in Credfeto.Dispatcher.Server as required for PublishAot projects
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.124.1183
- Dependencies - Updated SonarAnalyzer.CSharp to 10.25.0.139117
- Dependencies - Updated Credfeto.Date to 1.1.151.1695
- Dependencies - Updated Credfeto.Random to 1.0.150.1663
- Dependencies - Updated Credfeto.Services.Startup to 1.1.145.1592
- Dependencies - Updated FunFair.Test.Common to 6.2.22.2198
- Dependencies - Updated FunFair.Test.Source.Generator to 6.2.22.2198
- Migrated NotificationStateTracker and GitHubPollingWorker from ICurrentTimeSource to TimeProvider
- Replaced REST calls in PullRequestDetailFetcher with a single GitHub GraphQL query
- Simplified INotificationStateTracker API to accept notification and details objects
- INotificationStateTracker: changed return types to ValueTask/ValueTask<bool>, renamed to overloads
- Structured WorkItem fields: LinkedPrNumbers, ReviewDecision enum, FailedCheckNames, FailedCheckSha
- Security label now has higher priority than Urgent in issue priority ordering
- Priorities endpoint: suppress issues from repos with open PRs, one issue per repo, MaxIssues cap
- Replaced Entity Framework Core with Credfeto.Database.SourceGenerator and DbUp in storage layer
- Added 'blocked' label to default NoWorkFilter so blocked items are excluded from work queues
- Consolidated filtering config: removed PrioritiesOptions; MaxIssues etc. now under GitHub:Filter
- Renamed Database config section to DatabaseConfiguration
- Rename AddStorage to AddSqlServerStorage; AddStorage now picks SQL Server or in-memory backend
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.76.1094
- Shrink PullRequests/Issues Status to NVARCHAR(16) and add filtered active-row covering indexes
- Updated MSBuild.Sdk.SqlProj SDK to 4.4.0 in the database project to satisfy the SDK version check
- Updated test dependencies (NSubstitute, xunit.v3.aot.mtp-v2, FunFair.Test.Common) and build checks
- Docker image uses Azure Linux 3.0 distroless-extra runtime-deps base and runs as non-root
- Extracted shared polling loop from background services into PollingBackgroundService base class
- Enable the configuration binding source generator so options binding is trim/AOT safe
- Repo event poller logs per-feed event counts and upserted items at Information level
- Label filter list is whitespace-filtered once at poller creation, not per item on every scan (#199)
- /priorities ordering, filtering and cap computed in the WorkItems_GetPrioritised stored procedure
- Target .NET 11 and enable runtime-async (#270)
- Filter:IgnoredCommenters lists logins whose issue comments skip re-reads; MentionedUser not (#292)
- Updated MSBuild.Sdk.SqlProj SDK to 5.0.0 in the database project to satisfy the SDK version check
- Target linux-x64 only so restore no longer downloads runtime packs for other platforms (#304)
- SDK - Updated DotNet SDK to 11.0.101
- Dependencies - Updated FunFair.CodeAnalysis to 7.2.33.2891
- Dependencies - Updated Meziantou.Analyzer to 3.0.359
- Dependencies - Updated xunit.v3.aot.mtp-v2 to 4.0.4
- Dependencies - Updated xunit.analyzers to 2.4.0
- Made test-visible types public, replacing InternalsVisibleTo banned by FunFair FFS0051
- Replace SQL Server and the in-memory store with Valkey as the only storage (#325)
### Deprecated
### Removed
- Removed IsUpToDate from WorkItem and PullRequestDetails as it was never populated
- Removed Docker smoke test from Dockerfile as it had too many gaps to be reliable
- Removed tracked .idea IDE metadata files now covered by .gitignore
- Removed Discord integration and notification queue; notifications update work-item state directly
- Serilog.Enrichers.Demystifier package as it is not AOT-compatible
- Ben.Demystifier dependency (via Serilog.Enrichers.Demystifier) as it is not AOT-compatible
- Removed the unused src/FunFair.props file
- Removed unused Credfeto.Random package and AddRandomNumbers registration (#283)
- Removed deprecated ErikEJ.DacFX.TSQLSmellSCA package reference - #320
- Removed unused StronglyTypedId package reference (1.0.0-beta07 no longer restorable)
- Obsolete SecurityCodeScan.VS2019 and SourceLink.Create.CommandLine package references
### Deployment Changes
- Removed Priorities config section; StuckDependabotTimeoutHours and MaxIssues now under GitHub:Filter

<!--
Releases that have at least been deployed to staging, BUT NOT necessarily released to live.  Changes should be moved from [Unreleased] into here as they are merged into the appropriate release branch
-->

## [0.0.1] - 2026-05-01
### Added
- `GET /ping` lightweight health check returning `{"value":"Pong!"}` without touching the database
- `docker-compose.yml` with port mappings for HTTP (8080) and HTTPS (8081)
- `EXPOSE 8081` added to Dockerfile for the HTTPS Kestrel endpoint
- `.http` test file for all server endpoints (localhost:8080)
- `GET /priorities` endpoint returning active work items ordered by owner, repo, type, urgency, age
- `Priorities` configuration section with `Owners` and `Repos` arrays to control ordering
- `WorkPriority` enum (Unknown, Low, Medium, High, Urgent) derived from GitHub labels
- Priority and on-hold state stored per pull request and issue in the database
- `HasLinkedPr` flag stored per issue to exclude issues that already have a linked pull request
- Kestrel HTTP (8080) and HTTPS (8081, requires `server.pfx`) endpoints replacing the generic host
- Initial C# project structure for GitHub to Discord dispatcher
- GitHub Notifications API polling with ETag caching (zero-cost when idle via 304 Not Modified)
- Notification filtering by reason, label, owner, and excluded repos
- Discord outbound webhook dispatcher
- `DebuggerDisplay` attributes on all data types and value classes
- One-type-per-file convention for all C# source files
- `LabelFilter` and `NoWorkFilter` as arrays in configuration
- `AllowedOwners` and `ExcludedRepos` filter options for repo-level filtering
- GitHubOptionsValidator checks the GitHub API token is set and PollIntervalSeconds is at least 30
- DiscordOptionsValidator to validate Discord WebhookUrl is configured
- Standard resilience handler via Microsoft.Extensions.Http.Resilience on GitHub and Discord clients
- Documentation instructions to keep README.md configuration section current when options change
- Structured `ILogger<T>` logging throughout the polling and dispatch pipeline
- Post startup and GitHub auth status messages to Discord on launch
- AllowedRepos filter option to restrict notifications to specific repositories only
- Pull request detail enrichment via `IPullRequestDetailFetcher` (status, comments, reviews, CI)
- `DiscordEmbedField` type and `Fields` collection on `DiscordEmbed` for Discord embed fields
- Rich PR notification embeds in Discord with Status, Reason, Assignees, Labels and context fields
- `FixedResponseHandler` HTTP test helper and comprehensive `PullRequestDetailFetcherTests`
- PR number, reason and HTML URL in Discord `Content` for PR notifications (e.g. `PR #42`)
- `GitHubPollingWorkerTests` covering Content format, fallbacks, issues and filtered notifications
- SQLite database via Entity Framework Core with automatic migration on startup; data folder ignored
- Persist GitHub notifications API ETag in database to resume polling after restart (#21)
- Track open/closed state of PRs and issues to suppress repeat Discord notifications (#26)
- Rich issue notification embeds in Discord with Status, Reason, Assignees, Labels, Linked PR (#16)
### Fixed
- EF Core SQLite DateTimeOffset comparisons: store DispatchAfter, QueuedAt, UpdatedAt as UtcTicks
- Removed unused `Mediator` runtime package from `Credfeto.Dispatcher.Server`; generator suffices
- Updated gitleaks configuration to suppress a false positive on a logging extension class name
### Changed
- Configure HttpClient base address and headers at registration via IHttpClientFactory
- Renamed IGitHubNotificationPoller to INotificationPoller and implementation to NotificationPoller
- Moved internal GitHub API model types to Models namespace and removed GitHub prefix from type names
- Replaced try/finally pattern with using declaration for HttpResponseMessage disposal
- Updated X-GitHub-Api-Version header to 2026-03-10
- Simplified DiscordWebhookDispatcher.SendAsync to use PostAsync directly
- Dependencies - Updated Credfeto.Enumeration to 1.2.141.1822
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.123.1157
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.39.1841
- Dependencies - Updated Meziantou.Analyzer to 3.0.54
- Dependencies - Updated SonarAnalyzer.CSharp to 10.24.0.138807
- Dependencies - Updated Credfeto.Random to 1.0.149.1635
- Dependencies - Updated Credfeto.Services.Startup to 1.1.144.1565
- Dependencies - Updated Microsoft.Extensions to 10.0.7

## [0.0.0] - Project created