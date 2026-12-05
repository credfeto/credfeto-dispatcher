using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;

namespace Credfeto.Dispatcher.Storage.Tests.Fakes;

// Members a procedure call should never need throw, naming themselves.
internal sealed class RecordingDbParameterCollection : DbParameterCollection
{
    // Sort order: the order the parameters were added in.
    private readonly List<DbParameter> _parameters = [];

    public override int Count => this._parameters.Count;

    public override object SyncRoot => this._parameters;

    public IReadOnlyDictionary<string, object?> ValuesByName()
    {
        return this._parameters.ToDictionary(
            keySelector: static p => p.ParameterName,
            elementSelector: static p => p.Value,
            comparer: StringComparer.Ordinal
        );
    }

    public override int Add(object value)
    {
        this._parameters.Add((DbParameter)value);

        return this._parameters.Count - 1;
    }

    public override void AddRange(Array values)
    {
        foreach (object value in values)
        {
            this.Add(value);
        }
    }

    public override void Clear()
    {
        this._parameters.Clear();
    }

    public override bool Contains(object value)
    {
        return this._parameters.Contains((DbParameter)value);
    }

    public override bool Contains(string value)
    {
        return this.IndexOf(value) >= 0;
    }

    public override void CopyTo(Array array, int index)
    {
        throw new NotSupportedException(nameof(this.CopyTo));
    }

    public override IEnumerator GetEnumerator()
    {
        return this._parameters.GetEnumerator();
    }

    public override int IndexOf(object value)
    {
        return this._parameters.IndexOf((DbParameter)value);
    }

    public override int IndexOf(string parameterName)
    {
        return this._parameters.FindIndex(p =>
            string.Equals(a: p.ParameterName, b: parameterName, comparisonType: StringComparison.Ordinal)
        );
    }

    public override void Insert(int index, object value)
    {
        throw new NotSupportedException(nameof(this.Insert));
    }

    public override void Remove(object value)
    {
        throw new NotSupportedException(nameof(this.Remove));
    }

    public override void RemoveAt(int index)
    {
        throw new NotSupportedException(nameof(this.RemoveAt));
    }

    public override void RemoveAt(string parameterName)
    {
        throw new NotSupportedException(nameof(this.RemoveAt));
    }

    protected override DbParameter GetParameter(int index)
    {
        return this._parameters[index];
    }

    protected override DbParameter GetParameter(string parameterName)
    {
        return this._parameters[this.IndexOf(parameterName)];
    }

    protected override void SetParameter(int index, DbParameter value)
    {
        throw new NotSupportedException(nameof(this.SetParameter));
    }

    protected override void SetParameter(string parameterName, DbParameter value)
    {
        throw new NotSupportedException(nameof(this.SetParameter));
    }
}
