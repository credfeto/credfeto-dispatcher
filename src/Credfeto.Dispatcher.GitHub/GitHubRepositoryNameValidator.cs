using System;
using System.Text.RegularExpressions;

namespace Credfeto.Dispatcher.GitHub;

public static partial class GitHubRepositoryNameValidator
{
    public static bool IsValid(string name)
    {
        return !IsDotOnly(name) && RepositoryNamePattern().IsMatch(name);
    }

    // GitHub reserves "." and ".." as repository names.
    private static bool IsDotOnly(string name)
    {
        return StringComparer.Ordinal.Equals(x: name, y: ".") || StringComparer.Ordinal.Equals(x: name, y: "..");
    }

    [GeneratedRegex(
        pattern: "^[A-Za-z0-9._-]{1,100}\\z",
        options: RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex RepositoryNamePattern();
}
