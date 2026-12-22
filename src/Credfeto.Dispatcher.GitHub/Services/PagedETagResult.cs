using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;

namespace Credfeto.Dispatcher.GitHub.Services;

[DebuggerDisplay(value: "Items={Items?.Count}, NotModified={NotModified}, FailureStatus={FailureStatus}")]
public readonly record struct PagedETagResult<T>(
    IReadOnlyList<T>? Items,
    Uri? NextUrl,
    HttpStatusCode? FailureStatus,
    string? ETag,
    bool NotModified,
    int? PollIntervalSeconds
)
    where T : class;
