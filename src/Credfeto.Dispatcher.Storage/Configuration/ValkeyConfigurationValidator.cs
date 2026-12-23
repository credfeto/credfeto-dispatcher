using Microsoft.Extensions.Options;

namespace Credfeto.Dispatcher.Storage.Configuration;

public sealed class ValkeyConfigurationValidator : IValidateOptions<ValkeyConfiguration>
{
    private const int MIN_PORT = 1;
    private const int MAX_PORT = 65535;

    public ValidateOptionsResult Validate(string? name, ValkeyConfiguration options)
    {
        if (string.IsNullOrWhiteSpace(options.Host))
        {
            return ValidateOptionsResult.Fail("Valkey Host must be configured.");
        }

        if (options.Port is < MIN_PORT or > MAX_PORT)
        {
            return ValidateOptionsResult.Fail("Valkey Port must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(options.KeyPrefix))
        {
            return ValidateOptionsResult.Fail("Valkey KeyPrefix must be configured.");
        }

        return ValidateOptionsResult.Success;
    }
}
