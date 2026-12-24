using System;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.GitHub.DataTypes;
using Credfeto.Dispatcher.Storage.Valkey;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Credfeto.Dispatcher.Server;

public static partial class Endpoints
{
    private static readonly PongDto PongModel = new("Pong!");

    // Below the Dockerfile HEALTHCHECK --timeout=2s, so an unreachable Valkey answers 503 rather than timing out.
    private static readonly TimeSpan PingStorageTimeout = TimeSpan.FromSeconds(1);

    public static void MapPingEndpoints(this WebApplication app)
    {
        app.MapGet(pattern: "/ping", handler: PingAsync);
    }

    private static async Task<IResult> PingAsync(IValkeyDatabase database, CancellationToken cancellationToken)
    {
        bool reachable = await IsStorageReachableAsync(database: database, cancellationToken: cancellationToken);

        return reachable ? Results.Ok(PongModel) : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    private static async ValueTask<bool> IsStorageReachableAsync(
        IValkeyDatabase database,
        CancellationToken cancellationToken
    )
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PingStorageTimeout);

        try
        {
            return await database.IsReachableAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
