# Storage Instructions

[Back to index](index.md)

## Storage Engine

All state lives in Valkey, reached through StackExchange.Redis. Only `ValkeyDatabase` in
`src/Credfeto.Dispatcher.Storage/Valkey/` talks to Valkey. It is a thin adapter over `IValkeyDatabase` that does
nothing except add the key prefix. All other logic sits behind that interface, so the stores are tested against the
in-process fake `FakeValkeyDatabase` in `Credfeto.Dispatcher.Storage.Tests`.

- There is no SQL Server, migration, stored procedure or snapshot code, and none may be added back.
- `/ping` returns `503` when `IValkeyDatabase.IsReachableAsync` fails or takes longer than one second.

## State Model

- `DispatcherState` holds the whole dataset in memory. `ValkeyDispatcherStore` loads it from Valkey on the first
  call and runs every later call one at a time behind a single gate.
- Each mutation records its changed and deleted fields. `ValkeyDispatcherStore` then writes them in one
  `MULTI`/`EXEC` transaction before the call returns. If a load or write fails, the in-memory state is dropped and
  reloaded on the next call, so it cannot drift from Valkey.
- The server assumes it is the only writer for its key prefix. A future standby instance needs a lease, for example
  `SET <prefix>leader <id> NX PX <ms>`, taken before it writes. Nothing in the current design blocks adding one.
- Filtering, ordering and the priority rules run in C# over the in-memory state (`DispatcherState`), because Valkey
  has no query engine. Keep that logic in `DispatcherState`, not in callers.

## Key Layout

Every key starts with `Valkey:KeyPrefix` (default `dispatcher:`). Each collection is one hash. Item fields are
`<owner/repo>#<number>`. Branch fields are `<owner/repo>#<branch>`.

| Hash | Field | Value |
| --- | --- | --- |
| `repos` | `owner/repo` | `1` active, `0` inactive |
| `repository-ids` | `owner/repo` | GitHub repository id, which survives a rename or transfer |
| `pull-requests` | item | JSON `PullRequestRow` |
| `issues` | item | JSON `IssueRow` |
| `pull-request-assignees` / `issue-assignees` | item | JSON array of logins |
| `pull-request-commit-authors` | item | JSON array of logins. A missing field means the commit authors are unknown |
| `polling-states` | key | ETags, event-poller feed cursors, and `freshness.lastsync` (the start of the last complete sync) |
| `dependency-branches` | branch | JSON `DependencyBranchRow` |

- JSON values use the source-generated `ValkeySerializerContext`, which is AOT-safe. Never use reflection-based
  `JsonSerializer` calls.
- Changing the shape of a stored row must still read the values already in Valkey: add new members as optional, with
  defaults. Never rename or remove a stored member without a step that rewrites existing values.

## Persistence

Valkey must run with AOF on (`--appendonly yes`) and a persistent volume for its data directory. Otherwise a restart
of Valkey empties the store. `docker-compose.yml` shows the expected setup.
