using System.Diagnostics;

namespace Credfeto.Dispatcher.Storage.Configuration;

[DebuggerDisplay("Host: {Host}, Port: {Port}, KeyPrefix: {KeyPrefix}")]
public sealed class ValkeyConfiguration
{
    public const string DEFAULT_KEY_PREFIX = "dispatcher:";
    public const int DEFAULT_PORT = 6379;

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = DEFAULT_PORT;

    public string? Password { get; set; }

    public string KeyPrefix { get; set; } = DEFAULT_KEY_PREFIX;
}
