# credfeto-dispatcher

GitHub notification dispatcher — polls the GitHub Notifications API and keeps the local work-item state up to date.

[![Build Status](https://github.com/credfeto/credfeto-dispatcher/actions/workflows/build-and-publish-pre-release.yml/badge.svg)](https://github.com/credfeto/credfeto-dispatcher/actions/workflows/build-and-publish-pre-release.yml)
[![Last Release](https://github.com/credfeto/credfeto-dispatcher/actions/workflows/build-and-publish-release.yml/badge.svg)](https://github.com/credfeto/credfeto-dispatcher/actions/workflows/build-and-publish-release.yml)

## Vision

`credfeto-dispatcher` monitors GitHub notifications without requiring webhook access or write permissions on any watched repository. It works by:

1. **Polling** the GitHub Notifications API every 60 seconds using ETag caching (304 Not Modified when nothing changes — effectively zero cost when idle)
2. **Filtering** notifications for repositories and owners that should be tracked
3. **Updating** the work-item state held in Valkey for pull requests and issues so the prioritised work-item API stays current

Because it uses only the GitHub REST Notifications API with a personal access token, it works on **any repo** — repos you own, repos you contribute to, and repos you only watch — without needing to configure webhooks or GitHub Actions on those repos.

## Architecture

```text
Credfeto.Dispatcher.Server            - .NET Generic Host entry point
Credfeto.Dispatcher.GitHub            - GitHub Notifications API polling + work-item state updates
Credfeto.Dispatcher.GitHub.Interfaces - GitHub service interfaces
Credfeto.Dispatcher.GitHub.DataTypes  - Notification, NotificationSubject, Repository
Credfeto.Dispatcher.Storage           - Valkey storage and state tracking
Credfeto.Dispatcher.Shared            - Shared base types and utilities
```

## Configuration

Set the following in `appsettings.json` or environment variables:

```json
{
  "GitHub": {
    "Token": "[GitHub personal access token with notifications scope]",
    "ApiBaseUrl": "https://api.github.com/",
    "PollIntervalSeconds": 60,
    "Filter": {
      "LabelFilter": ["AI-Work"],
      "NoWorkFilter": ["on-hold"],
      "AllowedOwners": [],
      "AllowedRepos": [],
      "ExcludedRepos": [],
      "BoostedRepos": [],
      "MaxIssues": 10,
      "MaxEventRefreshesPerPoll": 20,
      "MaxCheckRefreshesPerPoll": 5,
      "IgnoredCommenters": []
    }
  }
}
```

| Setting | Type | Description |
| --- | --- | --- |
| `GitHub:Token` | string | GitHub personal access token used to poll notifications. |
| `GitHub:ApiBaseUrl` | string | Base URL for the GitHub API. Defaults to `https://api.github.com/`. Set to a proxy URL to route API calls through an intermediary. Must be a valid absolute URI. |
| `GitHub:PollIntervalSeconds` | integer | Poll interval for the notifications API. |
| `GitHub:Filter:LabelFilter` | string[] | Labels used by prioritisation logic. |
| `GitHub:Filter:NoWorkFilter` | string[] | Labels that mark a work item as on hold. |
| `GitHub:Filter:AllowedOwners` | string[] | Optional owner allow-list for notifications to process. |
| `GitHub:Filter:AllowedRepos` | string[] | Optional repository allow-list for notifications to process. |
| `GitHub:Filter:ExcludedRepos` | string[] | Repository deny-list that is always ignored. |
| `GitHub:Filter:BoostedRepos` | string[] | Ordered `owner/repo` list. Matching items sort to the front of their band (Security/Urgent PRs, other PRs, Security/Urgent issues, other issues) in `/priorities`, in list order. Ordering only; does not bypass `AllowedOwners`/`AllowedRepos`/`ExcludedRepos`. |
| `GitHub:Filter:MaxIssues` | integer | Maximum number of regular (below Urgent) issues each owner gets in `/priorities`, at most one per repository. The cap applies per owner, so one owner cannot take every slot from the others. Urgent and Security issues are never capped. `0` or less means no cap. Defaults to `10`. |
| `GitHub:Filter:MaxEventRefreshesPerPoll` | integer | Most GitHub calls one event-poll cycle spends re-reading the items its events touched: every PR event (opened, labeled, unlabeled, assigned, closed, merged, reopened and so on; the Events API trims its PR payload to the number, so the PR is re-read by number), reviews, review comments, comments on a PR, pushes to a branch with an open PR, issue events whose payload lacks a field, newly created branches, and comments on a plain issue in a tracked repository (one open-PR lookup per pushed branch plus one full re-read per PR or issue, de-duplicated across the cycle). Complete issue events are upserted from the payload and cost nothing. Comments written by a bot (login ending `[bot]` or user type `Bot`) or by a login in `IgnoredCommenters` re-read nothing. A new `depends/*` or `dependabot/*` branch costs one open-PR lookup for that branch and re-reads the PR if there is one. Any other new branch whose name carries an issue number (`fix/292-…`, `feat/6-…`, `292-…`, `issue-292-…`: the first path segment that starts with a number) re-reads that issue; this only refreshes its stored row and does not mark it started. Pushed or created tags, and new branches without a number, are ignored. PRs past the limit are handed to the CI refresh; issues past it wait for the next scan. `0` or less hands them all over. Defaults to `20`. |
| `GitHub:Filter:MaxCheckRefreshesPerPoll` | integer | How many open, non-on-hold PRs whose checks are unknown, pending or failed each poll cycle re-checks, least recently checked first. Each costs one conditional workflow-runs request (a `304` when nothing changed), plus a full re-read only when the runs changed; a `403`/`429` stops the batch until the next cycle. `0` or less turns the CI refresh off. Defaults to `5`. |
| `GitHub:Filter:IgnoredCommenters` | string[] | Logins (matched case-insensitively) whose comments on a plain issue never trigger a re-read of it, in addition to bots (login ending `[bot]` or user type `Bot`). Use it for automation that posts as a normal user account, such as an orchestrator posting status comments. Everyone else's comments, including the owner's, always trigger a re-read. Defaults to empty. |

### Storage (Valkey)

All state (pull requests, issues, assignees, dependency branches, repositories, polling ETags and poller positions)
is held in [Valkey](https://valkey.io/), so `/priorities` is still populated and the poller resumes from its stored
position after a restart. Each collection is one Valkey hash under the key prefix. The server reads it all at the
first storage call and writes each change straight through to Valkey. It assumes it is the only writer for its key
prefix, so do not point two running servers at the same Valkey and prefix.

```json
{
  "Valkey": {
    "Host": "valkey",
    "Port": 6379,
    "Password": "",
    "KeyPrefix": "dispatcher:"
  }
}
```

| Setting | Type | Description |
| --- | --- | --- |
| `Valkey:Host` | string | Host name or address of the Valkey server. Required; startup fails when it is blank. |
| `Valkey:Port` | integer | Valkey port, 1 to 65535. Defaults to `6379`. |
| `Valkey:Password` | string | Password for Valkey `AUTH`. Leave it unset when the server has no password. Supply it through the environment (`Valkey__Password`) or `appsettings-local.json`, never a committed file. |
| `Valkey:KeyPrefix` | string | Prefix put before every key the dispatcher writes. Must not be blank. Defaults to `dispatcher:`. |

The same settings can be given as environment variables, for example `Valkey__Host=valkey`, `Valkey__Port=6379`
and `Valkey__Password=...`.

#### Persistence

Turn on Valkey's append-only file (AOF) so the state survives a Valkey restart: run the server with
`--appendonly yes` (with the default `--appendfsync everysec`, at most about a second of writes can be lost) and
mount a persistent volume at its data directory (`/data` in the official image). Without AOF or a snapshot
(`save`) policy, a Valkey restart empties the store and the dispatcher starts again from zero. The
`docker-compose.yml` in this repository runs Valkey this way and needs `VALKEY_PASSWORD` set and the external
`dispatcher-valkey-data` volume created first (`docker volume create dispatcher-valkey-data`).

## API

### `GET /priorities`

Returns the current prioritised work item list with freshness metadata.

Optional query parameter:

| Parameter | Description |
| --- | --- |
| `user` | GitHub login to filter for. Keeps items with no assignees, items assigned to that login (matched case-insensitively) and bot PRs adopted through `GitHub:Filter:PullRequests:AdoptionRules`, whatever their assignees. Only each item's own assignees count; a linked PR's assignees are ignored. Omit it to get every item. A value that is not a valid GitHub login returns `400 Bad Request`. |

For example, `GET /priorities?user=octocat`.

```json
{
  "as_of": "2026-05-13T14:32:18Z",
  "lag_seconds": 47,
  "priorities": [
    {
      "repository": "owner/repo",
      "id": 123,
      "itemType": "PullRequest",
      "priority": "Urgent",
      "firstSeen": "2026-05-10T09:00:00Z",
      "lastUpdated": "2026-05-13T14:31:31Z",
      "status": "Open",
      "whenClosed": null,
      "isOnHold": false,
      "linkedPrNumbers": [],
      "commentCount": 4,
      "reviewDecision": "Approved",
      "failedCheckCount": 0,
      "failedCheckNames": [],
      "failedCheckSha": null,
      "author": "dependabot[bot]"
    }
  ]
}
```

| Field | Type | Description |
| --- | --- | --- |
| `as_of` | ISO-8601 UTC | Start of the last complete sync: an event-poll cycle in which every feed answered and every item its events touched was re-read, or a full scan of every repository. Every change made on GitHub before it is in the snapshot. Falls back to the newest `lastUpdated` of the returned items when no sync has been recorded yet. CI results are re-checked in bounded batches, so a PR's checks can trail it by a few poll cycles |
| `lag_seconds` | integer | `now − as_of` in whole seconds. About one poll interval while the event poller is healthy; it climbs towards the scan interval when the event poller stalls |
| `priorities` | array | Ordered work items, banded Security/Urgent PRs, other PRs, Security/Urgent issues, other issues, then within each band by boosted repo, owner, repo, priority, age |

### `POST /mcp`

A [Model Context Protocol](https://modelcontextprotocol.io/) server using the Streamable HTTP transport, so AI agents can
query the dispatcher's state as tools. It runs in stateless mode: every request stands alone, no session is kept and
`tools/list` or `tools/call` can be sent without a prior `initialize`. Like `/priorities`, it needs no authentication
and is read-only.

Requests are JSON-RPC 2.0 `POST`s with `Content-Type: application/json` and must send
`Accept: application/json, text/event-stream`; a request without both media types is rejected. The response is a
Server-Sent Events stream carrying the JSON-RPC result. Each tool returns its result as a single JSON text content
block.

| Tool | Parameters | Description |
| --- | --- | --- |
| `priorities` | `user` (optional) | The same prioritised work item list as `GET /priorities`, with the same `user` filtering. |
| `db` | `owner`, `repo`, `user` (all optional) | Every pull request and issue stored, including closed and on-hold items and items in repositories no longer being watched, ordered by repository then number. There is no paging: the whole result is returned in one response. |

`db` parameters:

| Parameter | Description |
| --- | --- |
| `owner` | Repository owner (the part of `owner/repo` before the `/`). Exact, case-insensitive match. |
| `repo` | Repository name (the part of `owner/repo` after the `/`). Exact, case-insensitive match. |
| `user` | GitHub login. Keeps items with no assignees, items assigned to that login (matched case-insensitively) and adopted bot PRs, as `GET /priorities?user=` does. |

An invalid `owner`, `repo` or `user` value returns a tool error rather than a result.

Example `db` result:

```json
{
  "pullRequests": [
    {
      "owner": "owner",
      "repo": "repo",
      "repository": "owner/repo",
      "number": 123,
      "status": "Open",
      "priority": 4,
      "isOnHold": false,
      "firstSeen": "2026-05-10T09:00:00Z",
      "lastUpdated": "2026-05-13T14:31:31Z",
      "whenClosed": null,
      "assignees": ["octocat"],
      "commentCount": 4,
      "reviewDecision": 2,
      "failedCheckCount": 0,
      "failedCheckNames": [],
      "failedCheckSha": null,
      "author": "dependabot[bot]",
      "isAdopted": false
    }
  ],
  "issues": [
    {
      "owner": "owner",
      "repo": "repo",
      "repository": "owner/repo",
      "number": 120,
      "status": "Closed",
      "priority": 2,
      "isOnHold": true,
      "firstSeen": "2026-05-01T09:00:00Z",
      "lastUpdated": "2026-05-12T10:00:00Z",
      "whenClosed": "2026-05-12T10:00:00Z",
      "assignees": [],
      "linkedPrNumber": 123
    }
  ],
  "asOf": "2026-05-13T14:31:31Z"
}
```

`asOf` is the latest `lastUpdated` of any item returned, or the current time when nothing matches. `priority` and
`reviewDecision` are the numeric values of the `WorkPriority` and `ReviewDecisionState` enums.

### `GET /ping`

Health check. Returns `200` with `{"value":"Pong!"}` when Valkey answers a `PING`, and `503 Service Unavailable`
when Valkey is unreachable or does not answer within one second, so the Docker `HEALTHCHECK` marks the container
unhealthy while its storage is down.

## Running locally

1. Create a GitHub personal access token with `notifications` scope at [github.com/settings/tokens](https://github.com/settings/tokens)
2. Start a Valkey server with AOF on, for example `docker run -d -p 6379:6379 docker.io/valkey/valkey:8.1-alpine valkey-server --appendonly yes`
3. Configure `appsettings-local.json` (gitignored) with your token and the `Valkey` settings
4. Run `dotnet run --project src/Credfeto.Dispatcher.Server`

### Development HTTPS certificate

The server always listens for HTTP on port 8080. It also listens for HTTPS on port 8081, but only when a passwordless
`server.pfx` sits in the same directory as the `appsettings.json` it loads (the build or publish output directory).
No certificate is committed to the repository; generate a local, self-signed one with:

```sh
scripts/generate-dev-cert.sh
```

This needs OpenSSL 1.1.1 or later. It writes `src/Credfeto.Dispatcher.Server/server.pfx` with `CN=defi.local` and
subject alternative names `localhost` and `127.0.0.1`, valid for 365 days. It refuses to overwrite an existing
`server.pfx`; pass `--force` (or `-f`) to regenerate it. `*.pfx` files are git-ignored, so the generated certificate
is never committed. Copy it next to `appsettings.json` in the output directory to enable HTTPS.

### Post-merge step: purge the old certificate from history (humans only)

A `server.pfx` with its private key used to be committed at `src/Credfeto.Dispatcher.Server/server.pfx`. Deleting it
does not remove it from git history, so after this change merges a repository administrator must purge it:

1. Make a fresh mirror clone: `git clone --mirror git@github.com:credfeto/credfeto-dispatcher.git`
2. In the mirror, run `git filter-repo --path src/Credfeto.Dispatcher.Server/server.pfx --invert-paths`. This rewrites
   every branch, including `main` and `release/0.0.1`.
3. Force-push the rewritten history with `--force-with-lease`. This needs admin rights to bypass branch protection.
4. Rebase every open pull request branch onto the rewritten `main`, and re-clone any existing clones rather than
   pulling into them.

The old private key is public. Anything that trusted that `CN=defi.local` certificate must stop trusting it.

## Changelog

See [CHANGELOG](CHANGELOG.md) for history

## Contributors

<!-- ALL-CONTRIBUTORS-LIST:START - Do not remove or modify this section -->
<!-- prettier-ignore-start -->
<!-- markdownlint-disable -->

<!-- markdownlint-restore -->
<!-- prettier-ignore-end -->

<!-- ALL-CONTRIBUTORS-LIST:END -->
