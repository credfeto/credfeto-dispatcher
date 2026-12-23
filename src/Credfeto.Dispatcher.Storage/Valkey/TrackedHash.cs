using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Credfeto.Dispatcher.Storage.Valkey;

// One Valkey hash held in memory: reads come from the dictionary, and every key whose value is
// set or removed is remembered so the next TakeChange writes only those fields back.
public sealed class TrackedHash<TKey, TValue> : ITrackedHash
    where TKey : notnull
{
    private readonly HashSet<TKey> _changed;
    private readonly Func<string, TKey> _decodeKey;
    private readonly Func<string, TValue> _decodeValue;
    private readonly Func<TKey, string> _encodeKey;
    private readonly Func<TValue, string> _encodeValue;
    private readonly Dictionary<TKey, TValue> _items;

    public TrackedHash(
        string name,
        Func<TKey, string> encodeKey,
        Func<string, TKey> decodeKey,
        Func<TValue, string> encodeValue,
        Func<string, TValue> decodeValue,
        IEqualityComparer<TKey>? comparer = null
    )
    {
        this.Name = name;
        this._encodeKey = encodeKey;
        this._decodeKey = decodeKey;
        this._encodeValue = encodeValue;
        this._decodeValue = decodeValue;
        this._items = [with(comparer)];
        this._changed = [with(comparer)];
    }

    public IEnumerable<KeyValuePair<TKey, TValue>> Entries => this._items;

    public IEnumerable<TKey> Keys => this._items.Keys;

    public IEnumerable<TValue> Values => this._items.Values;

    public TValue this[TKey key]
    {
        get => this._items[key];
        set
        {
            if (
                this._items.TryGetValue(key, out TValue? existing)
                && EqualityComparer<TValue>.Default.Equals(existing, value)
            )
            {
                return;
            }

            this._items[key] = value;
            this._changed.Add(key);
        }
    }

    public string Name { get; }

    public void Load(IReadOnlyDictionary<string, string> fields)
    {
        this._items.Clear();
        this._changed.Clear();

        foreach (KeyValuePair<string, string> field in fields)
        {
            this._items[this._decodeKey(field.Key)] = this._decodeValue(field.Value);
        }
    }

    public ValkeyHashChange? TakeChange()
    {
        if (this._changed.Count == 0)
        {
            return null;
        }

        List<KeyValuePair<string, string>> set = [];
        List<string> delete = [];

        foreach (TKey key in this._changed)
        {
            string field = this._encodeKey(key);

            if (this._items.TryGetValue(key, out TValue? value))
            {
                set.Add(new(key: field, value: this._encodeValue(value)));
            }
            else
            {
                delete.Add(field);
            }
        }

        this._changed.Clear();

        return new(Hash: this.Name, Set: set, Delete: delete);
    }

    public bool ContainsKey(TKey key)
    {
        return this._items.ContainsKey(key);
    }

    public TValue? GetValueOrDefault(TKey key)
    {
        return this._items.GetValueOrDefault(key);
    }

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        return this._items.TryGetValue(key, out value);
    }

    public bool TryAdd(TKey key, TValue value)
    {
        if (!this._items.TryAdd(key: key, value: value))
        {
            return false;
        }

        this._changed.Add(key);

        return true;
    }

    public bool Remove(TKey key)
    {
        return this.Remove(key: key, out _);
    }

    public bool Remove(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        if (!this._items.Remove(key: key, out value))
        {
            return false;
        }

        this._changed.Add(key);

        return true;
    }

    public TKey[] KeysWhere(Func<TKey, bool> predicate)
    {
        return [.. this._items.Keys.Where(predicate)];
    }
}
