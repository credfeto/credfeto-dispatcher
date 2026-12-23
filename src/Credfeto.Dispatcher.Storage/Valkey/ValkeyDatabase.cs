using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.Storage.Configuration;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Credfeto.Dispatcher.Storage.Valkey;

// Thin adapter over StackExchange.Redis with no logic beyond key prefixing, so the stores can be tested
// against an in-process fake of IValkeyDatabase. It connects lazily and without aborting on a failed
// connect, so the server (and --self-test) starts while Valkey is down and recovers when it comes back.
public sealed class ValkeyDatabase : IValkeyDatabase, IAsyncDisposable, IDisposable
{
    private readonly ValkeyConfiguration _configuration;
    private readonly Lock _connectLock = new();
    private ConnectionMultiplexer? _connection;
    private Task<ConnectionMultiplexer>? _connecting;
    private int _disposed;

    public ValkeyDatabase(IOptions<ValkeyConfiguration> configuration)
    {
        this._configuration = configuration.Value;
    }

    public async ValueTask<IReadOnlyDictionary<string, string>> HashGetAllAsync(
        string hash,
        CancellationToken cancellationToken
    )
    {
        IDatabase database = await this.GetDatabaseAsync(cancellationToken);

        HashEntry[] entries = await database.HashGetAllAsync(this.Key(hash)).WaitAsync(cancellationToken);

        return entries.ToDictionary(
            keySelector: static entry => entry.Name.ToString(),
            elementSelector: static entry => entry.Value.ToString(),
            comparer: StringComparer.Ordinal
        );
    }

    public async ValueTask WriteAsync(IReadOnlyList<ValkeyHashChange> changes, CancellationToken cancellationToken)
    {
        if (changes.Count == 0)
        {
            return;
        }

        IDatabase database = await this.GetDatabaseAsync(cancellationToken);
        ITransaction transaction = database.CreateTransaction();

        List<Task> queued = [];

        foreach (ValkeyHashChange change in changes)
        {
            RedisKey key = this.Key(change.Hash);

            if (change.Delete.Count != 0)
            {
                queued.Add(
                    transaction.HashDeleteAsync(
                        key: key,
                        hashFields: [.. change.Delete.Select(static field => (RedisValue)field)]
                    )
                );
            }

            if (change.Set.Count != 0)
            {
                queued.Add(
                    transaction.HashSetAsync(
                        key: key,
                        hashFields:
                        [
                            .. change.Set.Select(static entry => new HashEntry(name: entry.Key, value: entry.Value)),
                        ]
                    )
                );
            }
        }

        bool committed = await transaction.ExecuteAsync().WaitAsync(cancellationToken);

        if (!committed)
        {
            throw new RedisException("Valkey transaction was not committed");
        }

        await Task.WhenAll(queued).WaitAsync(cancellationToken);
    }

    public async ValueTask<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        try
        {
            IDatabase database = await this.GetDatabaseAsync(cancellationToken);
            _ = await database.PingAsync().WaitAsync(cancellationToken);

            return true;
        }
        catch (RedisException)
        {
            return false;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Volatile.Write(location: ref this._disposed, value: 1);
        ConnectionMultiplexer? connection = Interlocked.Exchange(location1: ref this._connection, value: null);

        if (connection is not null)
        {
            await connection.DisposeAsync();
        }
    }

    public void Dispose()
    {
        Volatile.Write(location: ref this._disposed, value: 1);
        Interlocked.Exchange(location1: ref this._connection, value: null)?.Dispose();
    }

    private RedisKey Key(string hash)
    {
        return new(this._configuration.KeyPrefix + hash);
    }

    // The connect is shared, and a caller that gives up only stops waiting for it: abandoning the connect
    // itself would leave a multiplexer retrying in the background for every timed-out caller.
    private async ValueTask<IDatabase> GetDatabaseAsync(CancellationToken cancellationToken)
    {
        ConnectionMultiplexer connection = await this.SharedConnectAsync().WaitAsync(cancellationToken);

        return connection.GetDatabase();
    }

    private Task<ConnectionMultiplexer> SharedConnectAsync()
    {
        lock (this._connectLock)
        {
            if (this._connecting is null || this._connecting.IsFaulted || this._connecting.IsCanceled)
            {
                this._connecting = this.ConnectAndKeepAsync();
            }

            return this._connecting;
        }
    }

    private async Task<ConnectionMultiplexer> ConnectAndKeepAsync()
    {
        ConnectionMultiplexer connection = await ConnectionMultiplexer.ConnectAsync(this.BuildOptions());
        this._connection = connection;

        // Dispose may have run while the connect was in flight: publish first, then check, so that either
        // Dispose or this path takes the connection and closes it, rather than it leaking.
        if (Volatile.Read(ref this._disposed) != 0)
        {
            ConnectionMultiplexer? abandoned = Interlocked.Exchange(location1: ref this._connection, value: null);

            if (abandoned is not null)
            {
                await abandoned.DisposeAsync();
            }

            throw new ObjectDisposedException(nameof(ValkeyDatabase));
        }

        return connection;
    }

    private ConfigurationOptions BuildOptions()
    {
        ConfigurationOptions options = new()
        {
            AbortOnConnectFail = false,
            ClientName = "credfeto-dispatcher",
            Password = string.IsNullOrEmpty(this._configuration.Password) ? null : this._configuration.Password,
        };

        options.EndPoints.Add(host: this._configuration.Host, port: this._configuration.Port);

        return options;
    }
}
