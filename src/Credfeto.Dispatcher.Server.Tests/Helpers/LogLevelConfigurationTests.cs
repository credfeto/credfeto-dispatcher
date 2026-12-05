using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Credfeto.Dispatcher.Server.Helpers;
using FunFair.Test.Common;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace Credfeto.Dispatcher.Server.Tests.Helpers;

public sealed class LogLevelConfigurationTests : TestBase
{
    private const string ASP_NET_CORE_CATEGORY = "Microsoft.AspNetCore.Routing.EndpointMiddleware";
    private const string APP_CATEGORY = "Credfeto.Dispatcher.Server.Helpers.ServerStartup";

    [Fact]
    public static async Task ShippedSettingsDropAspNetCoreInformationAndKeepAppInformationAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteSamplesAsync(level: LogEventLevel.Information, overrides: []);

        Assert.DoesNotContain(collection: written, filter: e => IsFrom(logEvent: e, category: ASP_NET_CORE_CATEGORY));
        Assert.Contains(collection: written, filter: e => IsFrom(logEvent: e, category: APP_CATEGORY));
    }

    [Fact]
    public static async Task ShippedSettingsDropAppDebugAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteSamplesAsync(level: LogEventLevel.Debug, overrides: []);

        Assert.Empty(written);
    }

    [Fact]
    public static async Task CategoryOverrideBringsAspNetCoreInformationBackAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteSamplesAsync(
            level: LogEventLevel.Information,
            overrides: [new(key: "Logging:LogLevel:Microsoft.AspNetCore", value: "Information")]
        );

        Assert.Contains(collection: written, filter: e => IsFrom(logEvent: e, category: ASP_NET_CORE_CATEGORY));
    }

    [Fact]
    public static async Task DefaultOverrideBringsAppDebugBackAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteSamplesAsync(
            level: LogEventLevel.Debug,
            overrides: [new(key: "Logging:LogLevel:Default", value: "Debug")]
        );

        Assert.Contains(collection: written, filter: e => IsFrom(logEvent: e, category: APP_CATEGORY));
        Assert.DoesNotContain(collection: written, filter: e => IsFrom(logEvent: e, category: ASP_NET_CORE_CATEGORY));
    }

    [Fact]
    public static async Task UnknownLevelIsIgnoredAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteSamplesAsync(
            level: LogEventLevel.Information,
            overrides: [new(key: "Logging:LogLevel:Default", value: "Loud")]
        );

        Assert.Contains(collection: written, filter: e => IsFrom(logEvent: e, category: APP_CATEGORY));
    }

    [Theory]
    [InlineData("Trace", LogEventLevel.Verbose)]
    [InlineData("debug", LogEventLevel.Debug)]
    [InlineData("Information", LogEventLevel.Information)]
    [InlineData("Warning", LogEventLevel.Warning)]
    [InlineData("Error", LogEventLevel.Error)]
    [InlineData("Critical", LogEventLevel.Fatal)]
    public static void KnownLevelsConvert(string value, LogEventLevel expected)
    {
        Assert.True(
            LogLevelConfiguration.TryConvert(value: value, out LogEventLevel actual),
            userMessage: "Should convert"
        );
        Assert.Equal(expected: expected, actual: actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Loud")]
    public static void UnknownLevelsDoNotConvert(string? value)
    {
        Assert.False(
            LogLevelConfiguration.TryConvert(value: value, out LogEventLevel _),
            userMessage: "Should not convert"
        );
    }

    private static async ValueTask<IReadOnlyList<LogEvent>> WriteSamplesAsync(
        LogEventLevel level,
        IReadOnlyList<KeyValuePair<string, string?>> overrides
    )
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddJsonFile(
                path: Path.Combine(path1: ApplicationConfigLocator.ConfigurationFilesPath, path2: "appsettings.json"),
                optional: false,
                reloadOnChange: false
            )
            .AddInMemoryCollection(overrides)
            .Build();

        CollectingSink sink = new();

        await using (
            Logger logger = new LoggerConfiguration().ApplyLogLevels(configuration).WriteTo.Sink(sink).CreateLogger()
        )
        {
            logger
                .ForContext(propertyName: Constants.SourceContextPropertyName, value: ASP_NET_CORE_CATEGORY)
                .Write(level: level, messageTemplate: "framework");
            logger
                .ForContext(propertyName: Constants.SourceContextPropertyName, value: APP_CATEGORY)
                .Write(level: level, messageTemplate: "app");
        }

        return sink.Events;
    }

    private static bool IsFrom(LogEvent logEvent, string category)
    {
        return logEvent.Properties.TryGetValue(
                key: Constants.SourceContextPropertyName,
                value: out LogEventPropertyValue? value
            )
            && value is ScalarValue { Value: string source }
            && string.Equals(a: source, b: category, comparisonType: System.StringComparison.Ordinal);
    }

    [DebuggerDisplay("{Events.Count} events")]
    private sealed class CollectingSink : ILogEventSink
    {
        private readonly List<LogEvent> _events = [];

        public IReadOnlyList<LogEvent> Events => this._events;

        public void Emit(LogEvent logEvent)
        {
            this._events.Add(logEvent);
        }
    }
}
