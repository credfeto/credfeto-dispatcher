using System;
using Credfeto.Dispatcher.Storage.Valkey;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Valkey;

public sealed class ValkeyCodecsTests : TestBase
{
    [Fact]
    public void AnItemKeyIsTheRepositoryAndIdSeparatedByAHash()
    {
        Assert.Equal(expected: "owner/repo#42", actual: ValkeyCodecs.EncodeItemKey(("owner/repo", 42)));
    }

    [Fact]
    public void AnItemKeyDecodesBackToItsRepositoryAndId()
    {
        (string repository, int id) = ValkeyCodecs.DecodeItemKey("owner/repo#42");

        Assert.Equal(expected: "owner/repo", actual: repository);
        Assert.Equal(expected: 42, actual: id);
    }

    [Fact]
    public void ABranchContainingAHashRoundTrips()
    {
        string field = ValkeyCodecs.EncodeBranchKey(("owner/repo", "depends/fix#12"));

        (string repository, string branch) = ValkeyCodecs.DecodeBranchKey(field);

        Assert.Equal(expected: "owner/repo#depends/fix#12", actual: field);
        Assert.Equal(expected: "owner/repo", actual: repository);
        Assert.Equal(expected: "depends/fix#12", actual: branch);
    }

    [Theory]
    [InlineData("owner/repo")]
    [InlineData("#42")]
    public static void AFieldWithoutARepositoryBeforeTheSeparatorIsRejected(string field)
    {
        Assert.Throws<FormatException>(() => ValkeyCodecs.DecodeBranchKey(field));
    }

    [Theory]
    [InlineData(true, "1")]
    [InlineData(false, "0")]
    public static void AFlagIsStoredAsADigit(bool value, string expected)
    {
        Assert.Equal(expected: expected, actual: ValkeyCodecs.EncodeFlag(value));
        Assert.Equal(expected: value, actual: ValkeyCodecs.DecodeFlag(expected));
    }

    [Fact]
    public void ALongRoundTripsInvariantly()
    {
        string encoded = ValkeyCodecs.EncodeLong(-1234567890123);

        Assert.Equal(expected: "-1234567890123", actual: encoded);
        Assert.Equal(expected: -1234567890123, actual: ValkeyCodecs.DecodeLong(encoded));
    }
}
