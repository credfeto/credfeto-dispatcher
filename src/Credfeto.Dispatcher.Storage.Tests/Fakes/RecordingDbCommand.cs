using System;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace Credfeto.Dispatcher.Storage.Tests.Fakes;

// Records what was set on it and how many times it ran; members a procedure call should never need throw,
// naming themselves.
internal sealed class RecordingDbCommand : DbCommand
{
    public RecordingDbCommand(DbConnection connection)
    {
        this.DbConnection = connection;
    }

    public int ExecuteNonQueryCount { get; private set; }

    public RecordingDbParameterCollection RecordedParameters { get; } = [];

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;

    public override int CommandTimeout { get; set; }

    public override CommandType CommandType { get; set; }

    public override bool DesignTimeVisible { get; set; }

    public override UpdateRowSource UpdatedRowSource { get; set; }

    protected override DbConnection? DbConnection { get; set; }

    protected override DbParameterCollection DbParameterCollection => this.RecordedParameters;

    protected override DbTransaction? DbTransaction { get; set; }

    public override void Cancel()
    {
        throw new NotSupportedException(nameof(this.Cancel));
    }

    public override int ExecuteNonQuery()
    {
        this.ExecuteNonQueryCount++;

        return 0;
    }

    public override object ExecuteScalar()
    {
        throw new NotSupportedException(nameof(this.ExecuteScalar));
    }

    public override void Prepare()
    {
        throw new NotSupportedException(nameof(this.Prepare));
    }

    protected override DbParameter CreateDbParameter()
    {
        return new RecordingDbParameter();
    }

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        throw new NotSupportedException(nameof(this.ExecuteDbDataReader));
    }
}
