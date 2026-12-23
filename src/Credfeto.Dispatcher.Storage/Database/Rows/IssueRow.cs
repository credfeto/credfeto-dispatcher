using System;
using System.Diagnostics;

namespace Credfeto.Dispatcher.Storage.Database.Rows;

[DebuggerDisplay("{Repository}#{Id}: {Status}")]
public sealed record IssueRow(
    string Repository,
    int Id,
    string Status,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastUpdated,
    DateTimeOffset? WhenClosed,
    int Priority,
    bool IsOnHold,
    int? LinkedPrNumber
);
