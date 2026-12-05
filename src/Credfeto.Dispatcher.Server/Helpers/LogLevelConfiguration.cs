using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;

namespace Credfeto.Dispatcher.Server.Helpers;

// Serilog is the only logging provider (ClearProviders + AddSerilog), so the Logging:LogLevel
// levels from configuration are applied to Serilog itself: Default becomes Serilog's minimum
// level and every other key a source-context override, which Serilog matches by prefix (so
// "Microsoft" covers "Microsoft.AspNetCore.Routing"). The section is read by hand rather than
// with Serilog.Settings.Configuration so this stays Native AOT and trimming safe.
internal static class LogLevelConfiguration
{
    private const string LOG_LEVEL_SECTION = "Logging:LogLevel";
    private const string DEFAULT_CATEGORY = "Default";

    public static LoggerConfiguration ApplyLogLevels(
        this LoggerConfiguration loggerConfiguration,
        IConfiguration configuration
    )
    {
        LogEventLevel defaultLevel = LogEventLevel.Information;

        foreach (IConfigurationSection category in configuration.GetSection(LOG_LEVEL_SECTION).GetChildren())
        {
            if (!TryConvert(value: category.Value, level: out LogEventLevel level))
            {
                continue;
            }

            if (string.Equals(a: category.Key, b: DEFAULT_CATEGORY, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                defaultLevel = level;

                continue;
            }

            loggerConfiguration.MinimumLevel.Override(source: category.Key, minimumLevel: level);
        }

        return loggerConfiguration.MinimumLevel.Is(defaultLevel);
    }

    public static bool TryConvert(string? value, out LogEventLevel level)
    {
        if (Enum.TryParse(value: value, ignoreCase: true, result: out LogLevel logLevel))
        {
            return TryConvert(logLevel: logLevel, level: out level);
        }

        level = default;

        return false;
    }

    private static bool TryConvert(LogLevel logLevel, out LogEventLevel level)
    {
        LogEventLevel? converted = logLevel switch
        {
            LogLevel.Trace => LogEventLevel.Verbose,
            LogLevel.Debug => LogEventLevel.Debug,
            LogLevel.Information => LogEventLevel.Information,
            LogLevel.Warning => LogEventLevel.Warning,
            LogLevel.Error => LogEventLevel.Error,
            LogLevel.Critical => LogEventLevel.Fatal,
            LogLevel.None => LevelAlias.Off,
            _ => null,
        };

        level = converted.GetValueOrDefault();

        return converted.HasValue;
    }
}
