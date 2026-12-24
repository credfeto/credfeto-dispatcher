using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Credfeto.Dispatcher.Storage.Valkey;

// Field and value encodings for the Valkey hashes. Item keys are "{repository}#{suffix}": GitHub
// repository names can never contain '#', so splitting at the first one is unambiguous even when
// the suffix (a branch name) contains '#' itself.
public static class ValkeyCodecs
{
    private const char KEY_SEPARATOR = '#';

    public static string EncodeItemKey((string Repository, int Id) key)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{key.Repository}{KEY_SEPARATOR}{key.Id}");
    }

    public static (string Repository, int Id) DecodeItemKey(string field)
    {
        (string repository, string suffix) = Split(field);

        return (repository, int.Parse(suffix, NumberStyles.Integer, CultureInfo.InvariantCulture));
    }

    public static string EncodeBranchKey((string Repository, string Branch) key)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{key.Repository}{KEY_SEPARATOR}{key.Branch}");
    }

    public static (string Repository, string Branch) DecodeBranchKey(string field)
    {
        return Split(field);
    }

    public static string EncodeFlag(bool value)
    {
        return value ? "1" : "0";
    }

    public static bool DecodeFlag(string value)
    {
        return StringComparer.Ordinal.Equals(value, "1");
    }

    public static string EncodeLong(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    public static long DecodeLong(string value)
    {
        return long.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }

    public static string Identity(string value)
    {
        return value;
    }

    internal static Func<TValue, string> JsonEncoder<TValue>(JsonTypeInfo<TValue> typeInfo)
    {
        return value => JsonSerializer.Serialize(value: value, jsonTypeInfo: typeInfo);
    }

    internal static Func<string, TValue> JsonDecoder<TValue>(JsonTypeInfo<TValue> typeInfo)
    {
        return value =>
            JsonSerializer.Deserialize(json: value, jsonTypeInfo: typeInfo)
            ?? throw new JsonException("Stored Valkey value deserialised to null");
    }

    private static (string Repository, string Suffix) Split(string field)
    {
        int separator = field.IndexOf(KEY_SEPARATOR, StringComparison.Ordinal);

        if (separator <= 0)
        {
            throw new FormatException("Stored Valkey field has no repository separator");
        }

        return (field[..separator], field[(separator + 1)..]);
    }
}
