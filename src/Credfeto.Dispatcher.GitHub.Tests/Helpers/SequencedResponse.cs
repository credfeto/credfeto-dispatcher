using System;
using System.Diagnostics;
using System.Net;

namespace Credfeto.Dispatcher.GitHub.Tests.Helpers;

[DebuggerDisplay("StatusCode={StatusCode}, ETag={ETag}, LinkUrl={LinkUrl}, Location={Location}")]
internal sealed record SequencedResponse(
    HttpStatusCode StatusCode,
    string? Content,
    string? ETag,
    string? LinkUrl,
    Uri? Location = null
);
