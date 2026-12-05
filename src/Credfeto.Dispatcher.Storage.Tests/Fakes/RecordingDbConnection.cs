using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace Credfeto.Dispatcher.Storage.Tests.Fakes;

// Members a store's procedure call should never need throw, naming themselves, so an unexpected use is obvious.
internal sealed class RecordingDbConnection : DbConnection
{
    // Sort order: the order the commands were created in.
    private readonly List<RecordingDbCommand> _commands = [];

    public IReadOnlyList<RecordingDbCommand> Commands => this._commands;

    [AllowNull]
    public override string ConnectionString
    {
        get => string.Empty;
        set => throw new NotSupportedException(nameof(this.ConnectionString));
    }

    public override string Database => throw new NotSupportedException(nameof(this.Database));

    public override string DataSource => throw new NotSupportedException(nameof(this.DataSource));

    public override string ServerVersion => throw new NotSupportedException(nameof(this.ServerVersion));

    public override ConnectionState State => ConnectionState.Open;

    public override void ChangeDatabase(string databaseName)
    {
        throw new NotSupportedException(nameof(this.ChangeDatabase));
    }

    public override void Close()
    {
        throw new NotSupportedException(nameof(this.Close));
    }

    public override void Open()
    {
        throw new NotSupportedException(nameof(this.Open));
    }

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
    {
        throw new NotSupportedException(nameof(this.BeginDbTransaction));
    }

    protected override DbCommand CreateDbCommand()
    {
        RecordingDbCommand command = new(this);
        this._commands.Add(command);

        return command;
    }
}
