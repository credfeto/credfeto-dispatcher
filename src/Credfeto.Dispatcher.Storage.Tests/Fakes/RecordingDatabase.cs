using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Database;

namespace Credfeto.Dispatcher.Storage.Tests.Fakes;

// Unlike TestDatabaseStub, this runs the action against a fake connection, so a test can see which procedure a
// store calls and with which parameters.
internal sealed class RecordingDatabase : IDatabase
{
    private readonly RecordingDbConnection _connection = new();

    public IReadOnlyList<RecordingDbCommand> Commands => this._connection.Commands;

    public ValueTask ExecuteAsync(
        Func<DbConnection, CancellationToken, ValueTask> action,
        CancellationToken cancellationToken
    )
    {
        return action(arg1: this._connection, arg2: cancellationToken);
    }

    public ValueTask<T> ExecuteAsync<T>(
        Func<DbConnection, CancellationToken, ValueTask<T>> action,
        CancellationToken cancellationToken
    )
    {
        return action(arg1: this._connection, arg2: cancellationToken);
    }
}
