using System;
using System.Collections.Generic;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

public sealed class TrackedHashTests : TestBase
{
    private readonly TrackedHash<string, long> _hash = new(
        name: "numbers",
        encodeKey: ValkeyCodecs.Identity,
        decodeKey: ValkeyCodecs.Identity,
        encodeValue: ValkeyCodecs.EncodeLong,
        decodeValue: ValkeyCodecs.DecodeLong,
        comparer: StringComparer.Ordinal
    );

    [Fact]
    public void AnUnchangedHashHasNoChange()
    {
        Assert.Null(this._hash.TakeChange());
    }

    [Fact]
    public void ASetValueIsWrittenAsAnEncodedField()
    {
        this._hash["one"] = 1;

        ValkeyHashChange change = Assert.IsType<ValkeyHashChange>(this._hash.TakeChange());

        Assert.Equal(expected: "numbers", actual: change.Hash);
        Assert.Equal(expected: [new KeyValuePair<string, string>("one", "1")], actual: change.Set);
        Assert.Empty(change.Delete);
    }

    [Fact]
    public void SettingTheSameValueAgainIsNotAChange()
    {
        this._hash.Load(Stored(field: "one", value: "1"));

        this._hash["one"] = 1;

        Assert.Null(this._hash.TakeChange());
    }

    [Fact]
    public void ARemovedValueIsWrittenAsADeletedField()
    {
        this._hash.Load(Stored(field: "one", value: "1"));

        Assert.True(this._hash.Remove("one"), userMessage: "A loaded key should be removable");

        ValkeyHashChange change = Assert.IsType<ValkeyHashChange>(this._hash.TakeChange());

        Assert.Empty(change.Set);
        Assert.Equal(expected: ["one"], actual: change.Delete);
    }

    [Fact]
    public void TakingAChangeClearsIt()
    {
        this._hash["one"] = 1;

        Assert.NotNull(this._hash.TakeChange());
        Assert.Null(this._hash.TakeChange());
    }

    [Fact]
    public void LoadingReplacesTheContentsAndDiscardsPendingChanges()
    {
        this._hash["pending"] = 5;

        this._hash.Load(Stored(field: "two", value: "2"));

        Assert.False(this._hash.ContainsKey("pending"), userMessage: "Load should drop unsaved values");
        Assert.Equal(expected: 2, actual: this._hash["two"]);
        Assert.Null(this._hash.TakeChange());
    }

    [Fact]
    public void TryAddOnlyRecordsANewKey()
    {
        this._hash.Load(Stored(field: "one", value: "1"));

        Assert.False(this._hash.TryAdd(key: "one", value: 9), userMessage: "An existing key should not be added");
        Assert.Null(this._hash.TakeChange());

        Assert.True(this._hash.TryAdd(key: "two", value: 2), userMessage: "A new key should be added");
        ValkeyHashChange change = Assert.IsType<ValkeyHashChange>(this._hash.TakeChange());
        Assert.Equal(expected: [new KeyValuePair<string, string>("two", "2")], actual: change.Set);
        Assert.Equal(expected: 1, actual: this._hash["one"]);
    }

    private static IReadOnlyDictionary<string, string> Stored(string field, string value)
    {
        Dictionary<string, string> fields = [with(StringComparer.Ordinal)];
        fields.Add(key: field, value: value);

        return fields;
    }
}
