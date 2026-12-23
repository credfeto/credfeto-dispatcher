using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Dispatcher.Storage.Valkey;
using StackExchange.Redis;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

// An in-process stand-in for Valkey that keeps each hash as a dictionary, so the stores can be
// exercised end to end, including a second store over the same data to model a restart.
internal sealed class FakeValkeyDatabase : IValkeyDatabase
{
    private readonly Dictionary<string, Dictionary<string, string>> _hashes = [with(StringComparer.Ordinal)];

    public int WriteCount { get; private set; }

    public bool FailNextWrite { get; set; }

    public ValueTask<IReadOnlyDictionary<string, string>> HashGetAllAsync(
        string hash,
        CancellationToken cancellationToken
    )
    {
        Dictionary<string, string> fields = [with(StringComparer.Ordinal)];

        if (this._hashes.TryGetValue(hash, out Dictionary<string, string>? existing))
        {
            foreach (KeyValuePair<string, string> entry in existing)
            {
                fields.Add(key: entry.Key, value: entry.Value);
            }
        }

        return ValueTask.FromResult<IReadOnlyDictionary<string, string>>(fields);
    }

    public ValueTask WriteAsync(IReadOnlyList<ValkeyHashChange> changes, CancellationToken cancellationToken)
    {
        if (this.FailNextWrite)
        {
            this.FailNextWrite = false;

            return ValueTask.FromException(new RedisException("Simulated write failure"));
        }

        ++this.WriteCount;

        foreach (ValkeyHashChange change in changes)
        {
            Dictionary<string, string> fields = this.GetOrCreate(change.Hash);

            foreach (string field in change.Delete)
            {
                fields.Remove(field);
            }

            foreach (KeyValuePair<string, string> entry in change.Set)
            {
                fields[entry.Key] = entry.Value;
            }
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(true);
    }

    public IReadOnlyDictionary<string, string> Fields(string hash)
    {
        if (this._hashes.TryGetValue(hash, out Dictionary<string, string>? existing))
        {
            return existing;
        }

        Dictionary<string, string> empty = [with(StringComparer.Ordinal)];

        return empty;
    }

    public void SetField(string hash, string field, string value)
    {
        this.GetOrCreate(hash)[field] = value;
    }

    public IReadOnlyList<TRow> Rows<TRow>(string hash, JsonTypeInfo<TRow> typeInfo)
    {
        return
        [
            .. this.Fields(hash)
                .Values.Select(value =>
                    JsonSerializer.Deserialize(json: value, jsonTypeInfo: typeInfo)
                    ?? throw new JsonException("Stored row deserialised to null")
                ),
        ];
    }

    public void SetRow<TRow>(string hash, string field, TRow row, JsonTypeInfo<TRow> typeInfo)
    {
        this.SetField(hash: hash, field: field, value: JsonSerializer.Serialize(value: row, jsonTypeInfo: typeInfo));
    }

    private Dictionary<string, string> GetOrCreate(string hash)
    {
        if (!this._hashes.TryGetValue(hash, out Dictionary<string, string>? fields))
        {
            fields = [with(StringComparer.Ordinal)];
            this._hashes.Add(key: hash, value: fields);
        }

        return fields;
    }
}
