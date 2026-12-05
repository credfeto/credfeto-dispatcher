# Database Instructions

[Back to index](index.md)

## Architecture Rule (MANDATORY)

**Filtering and ordering of data belongs in the database, not in application code.**

- Never filter or order result sets in C# after fetching rows from the database.
- Never fetch more rows than needed and discard the excess in code.
- Pass configuration values (owner lists, repo lists, caps, timeouts) as parameters to stored procedures and let the database do the work.
- The database can use indexes, statistics, and execution plans to optimise queries far beyond what application-level LINQ can achieve.
- When a stored procedure needs a list of values (e.g. allowed owners), pass it as a comma-separated `NVARCHAR(MAX)` parameter and use `STRING_SPLIT` inside the procedure.

## Database Engine

SQL Server, accessed via the `Credfeto.Database` source-generated client. All data access goes through stored procedures — no inline SQL in application code.

## Migrations

- Migration scripts live in `src/Credfeto.Dispatcher.Storage/migrations/` and are numbered sequentially (`001_`, `002_`, …).
- Every schema change (table, stored procedure, index) must be in a migration script.
- Use `CREATE OR ALTER PROCEDURE` for stored procedures so migrations are re-runnable.
- Never modify an existing migration — add a new one.

## Schema

### `dbo.Repos`

Tracks which repositories are currently active (discovered by the scanner).

| Column | Type | Description |
| --- | --- | --- |
| `Repository` | `NVARCHAR(450)` PK | Full repo name, e.g. `owner/repo` |
| `IsActive` | `BIT` | `1` = active (seen in last scan), `0` = inactive |
| `LastUpdated` | `DATETIMEOFFSET` | When `IsActive` was last changed |
| `RepositoryId` | `BIGINT` | GitHub's repository database id, which survives a rename or transfer; `NULL` until it is first learned |

### `dbo.PullRequests`

| Column | Type | Description |
| --- | --- | --- |
| `Repository` | `NVARCHAR(450)` PK | Full repo name |
| `Id` | `INT` PK | PR number |
| `Status` | `NVARCHAR(16)` | `Open`, `Draft`, or `Closed` |
| `Priority` | `INT` | Maps to `WorkPriority` enum (0=UNKNOWN … 5=SECURITY) |
| `IsOnHold` | `BIT` | Label-driven hold flag |
| `CommentCount` | `INT` | |
| `ReviewDecision` | `NVARCHAR(MAX)` | `Approved`, `ChangesRequested`, or `NULL` |
| `FailedCheckCount` | `INT` | |
| `FailedCheckNames` | `NVARCHAR(MAX)` | Comma-separated list of failed check names |
| `FailedCheckSha` | `NVARCHAR(MAX)` | HEAD SHA when checks last failed |
| `Author` | `NVARCHAR(MAX)` | GitHub login of the PR author |
| `FirstSeen` | `DATETIMEOFFSET` | When the PR was first stored |
| `LastUpdated` | `DATETIMEOFFSET` | Most recent upsert timestamp |
| `WhenClosed` | `DATETIMEOFFSET` | Set when status first becomes `Closed`; `NULL` otherwise |
| `IsAdopted` | `BIT` | `1` when the PR is a bot PR matched by an `AdoptionRules` entry; kept unchanged when the upsert passes `NULL` |

### `dbo.Issues`

| Column | Type | Description |
| --- | --- | --- |
| `Repository` | `NVARCHAR(450)` PK | Full repo name |
| `Id` | `INT` PK | Issue number |
| `Status` | `NVARCHAR(16)` | `Open` or `Closed` |
| `Priority` | `INT` | Maps to `WorkPriority` enum |
| `IsOnHold` | `BIT` | |
| `LinkedPrNumber` | `INT` | PR number if a linked PR exists; `NULL` otherwise |
| `FirstSeen` | `DATETIMEOFFSET` | |
| `LastUpdated` | `DATETIMEOFFSET` | |
| `WhenClosed` | `DATETIMEOFFSET` | |

### `dbo.PullRequestAssignees` / `dbo.IssueAssignees`

One row per assignee of a PR or issue: `Repository` `NVARCHAR(450)`, `Id` `INT` and `Login` `NVARCHAR(100)` (case-insensitive through the database's default collation), with a non-clustered primary key on all three and a clustered index on `Repository` and `Id`. The upsert procedures replace an item's rows when `@assignees` (comma-separated logins) is not `NULL`; an empty string clears them and `NULL` leaves them untouched.

### `dbo.PullRequestCommitAuthors`

One row per commit author of a PR, same shape and keys as `dbo.PullRequestAssignees`. `PullRequests_Upsert` replaces a PR's rows when `@commitAuthors` (comma-separated logins) is not `NULL`. The trackers pass `NULL` when the incoming `CommitAuthors` list is empty: `PullRequestDetailsFactory` builds the scanner/event-path details with `CommitAuthors: []` because those paths never fetch commits, so an empty list means "unknown" and must not wipe stored authors. A PR with no rows has unknown commit authors.

### `dbo.PollingStates`

Stores ETags for GitHub notification polling endpoints to support conditional requests.
It is a generic key/value store: the event poller also keeps its feed cursors there, and `freshness.lastsync` holds the start of the last complete sync (ISO-8601 round-trip format) that `/priorities` reports as `asOf`.

## Indexes

- `IX_PullRequests_Active`: filtered nonclustered index on `dbo.PullRequests` (`Repository`, `Id`) covering `PullRequests_GetActive`'s select list (including `IsAdopted`), `WHERE [Status] IN (N'Open', N'Draft')`. Keeps `PullRequests_GetActive` and `PullRequests_CloseStale` seeking/scanning only active rows instead of the whole (ever-growing) table.
- `IX_Issues_Active`: filtered nonclustered index on `dbo.Issues` (`Repository`, `Id`) covering `Issues_GetActive`'s select list, `WHERE [Status] = N'Open'`. Same rationale for `Issues_GetActive` and `Issues_CloseStale`.

## Key Stored Procedures

| Procedure | Purpose |
| --- | --- |
| `PullRequests_GetActive` | Returns open/draft PRs for active repos; a non-null `@user` keeps only unassigned PRs, PRs assigned to that login and adopted PRs |
| `Issues_GetActive` | Returns open issues for active repos; a non-null `@user` keeps only unassigned issues and issues assigned to that login. Issues below Urgent are suppressed while the repo has an open/draft PR that is not on hold and, when `@user` is given, has `@user` among its commit authors or has no stored commit authors (unknown) |
| `WorkItems_GetPrioritised` | Returns the final ordered work list for the priorities endpoint. Parameters: `@owners` and `@boostedRepos` (comma-separated, ordered), `@maxIssues` (per-owner cap on non-Urgent issues; `<= 0` means no cap) and `@user`. Applies the visibility rules of the `GetActive` procedures, picks one top issue per repo, applies the cap (Urgent and above bypass it) and orders PRs first, then Urgent and above, then boosted repos, then owner order. The in-memory store mirrors the same rules with LINQ |
| `PullRequests_GetAll` / `Issues_GetAll` | Return every stored PR/issue (any status, on hold, inactive repos) with a comma-separated, sorted `Assignees` column, ordered by `Repository`, `Id`; optional `@owner` (part before `/`), `@repo` (part after `/`) and `@user` (same visibility rule as the `GetActive` procedures) filters. Backs the MCP `db` tool |
| `Repos_SetActive` | MERGE to mark discovered repos active and all others inactive |
| `Repos_GetStored` | Returns every stored repository name with its `RepositoryId` (`NULL` when not yet known) |
| `Repos_RecordIds` | Sets `RepositoryId` for the repos named in `@repositories` (comma-separated `id:owner/name` entries) |
| `Repos_Rename` | Moves every row stored under `@oldName` (PRs, issues, their assignee and commit author rows, dependency branches, the event poller's polling states and the `Repos` row) to `@newName` and records `@repositoryId`, in one transaction. Where both names hold the same item, the row with the newer `LastUpdated` is kept (the new name's on a tie). A case-only rename just renames the rows |
| `PullRequests_Upsert` / `Issues_Upsert` | Insert or update a single item, plus its assignee rows (and `IsAdopted` and commit author rows for PRs) |
| `PullRequests_CloseStale` / `Issues_CloseStale` | Close items no longer present in a scan |
| `PullRequests_RemoveForRepositories` / `Issues_RemoveForRepositories` | Hard-delete all items, and their assignee (and PR commit author) rows, for given repos |
| `PollingStates_GetByKey` / `_Upsert` | ETag persistence |
