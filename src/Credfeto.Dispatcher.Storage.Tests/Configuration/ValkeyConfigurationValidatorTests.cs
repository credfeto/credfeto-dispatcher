using System;
using Credfeto.Dispatcher.Storage.Configuration;
using FunFair.Test.Common;
using Microsoft.Extensions.Options;
using Xunit;

namespace Credfeto.Dispatcher.Storage.Tests.Configuration;

public sealed class ValkeyConfigurationValidatorTests : TestBase
{
    private readonly ValkeyConfigurationValidator _validator = new();

    [Fact]
    public void DefaultConfigurationUsesTheStandardPortAndPrefixWithNoHost()
    {
        ValkeyConfiguration configuration = new();

        Assert.Equal(expected: string.Empty, actual: configuration.Host);
        Assert.Equal(expected: 6379, actual: configuration.Port);
        Assert.Equal(expected: "dispatcher:", actual: configuration.KeyPrefix);
        Assert.Null(configuration.Password);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AMissingHostFails(string host)
    {
        ValidateOptionsResult result = this._validator.Validate(
            name: null,
            options: new ValkeyConfiguration { Host = host }
        );

        AssertFailsMentioning(result: result, setting: "Host");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void APortOutsideTheValidRangeFails(int port)
    {
        ValidateOptionsResult result = this._validator.Validate(
            name: null,
            options: new ValkeyConfiguration { Host = "valkey", Port = port }
        );

        AssertFailsMentioning(result: result, setting: "Port");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(65535)]
    public void APortAtTheEdgeOfTheValidRangeSucceeds(int port)
    {
        ValidateOptionsResult result = this._validator.Validate(
            name: null,
            options: new ValkeyConfiguration { Host = "valkey", Port = port }
        );

        Assert.True(condition: result.Succeeded, userMessage: "A port inside the valid range should succeed");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AMissingKeyPrefixFails(string keyPrefix)
    {
        ValidateOptionsResult result = this._validator.Validate(
            name: null,
            options: new ValkeyConfiguration { Host = "valkey", KeyPrefix = keyPrefix }
        );

        AssertFailsMentioning(result: result, setting: "KeyPrefix");
    }

    [Fact]
    public void AHostWithTheDefaultsSucceeds()
    {
        ValidateOptionsResult result = this._validator.Validate(
            name: null,
            options: new ValkeyConfiguration { Host = "valkey" }
        );

        Assert.True(condition: result.Succeeded, userMessage: "A host with the default port and prefix should succeed");
    }

    private static void AssertFailsMentioning(ValidateOptionsResult result, string setting)
    {
        Assert.True(condition: result.Failed, userMessage: $"An invalid {setting} should fail");
        Assert.Contains(
            expectedSubstring: setting,
            actualString: result.FailureMessage,
            comparisonType: StringComparison.Ordinal
        );
    }
}
