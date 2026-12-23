using System.Threading.Tasks;
using Credfeto.Dispatcher.Server.Helpers;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Dispatcher.Server.Tests;

[Collection(ServerEnvironment.NAME)]
public sealed class ProgramTests : TestBase
{
    private const string GIT_HUB_TOKEN_VARIABLE = "GitHub__Token";
    private const string VALKEY_PORT_VARIABLE = "Valkey__Port";

    [Fact]
    public async Task MainWithSelfTestSwitchSucceedsAsync()
    {
        int exitCode = await Program.Main([SelfTest.SWITCH]);

        Assert.Equal(expected: 0, actual: exitCode);
    }

    [Fact]
    public async Task MainWithHealthCheckAgainstAnUnreachableServerFailsAsync()
    {
        int exitCode = await Program.Main(["--health-check", "http://127.0.0.1:1/ping"]);

        Assert.NotEqual(expected: 0, actual: exitCode);
    }

    [Fact]
    public async Task MainWhenTheServerCannotStartFailsAsync()
    {
        using EnvironmentOverride token = new(name: GIT_HUB_TOKEN_VARIABLE, value: "token");
        using EnvironmentOverride port = new(name: VALKEY_PORT_VARIABLE, value: "not-a-port");

        int exitCode = await Program.Main([]);

        Assert.Equal(expected: 1, actual: exitCode);
    }

    [Fact]
    public async Task SelfTestWhenTheServicesCannotBeResolvedFailsAsync()
    {
        using EnvironmentOverride port = new(name: VALKEY_PORT_VARIABLE, value: "not-a-port");

        int exitCode = await SelfTest.RunAsync([SelfTest.SWITCH]);

        Assert.Equal(expected: 1, actual: exitCode);
    }
}
