using System;
using System.Diagnostics.CodeAnalysis;
using Credfeto.Dispatcher.GitHub.DataTypes;

namespace Credfeto.Dispatcher.GitHub.Services;

internal static class RepositoryNames
{
    // An item's html_url always carries its repository's current owner/name, even when it was requested under a
    // name the repository has since been renamed or transferred away from.
    public static ItemRepository ToItemRepository(string? htmlUrl, NotificationRepository notificationRepository)
    {
        if (TryGetFromHtmlUrl(htmlUrl: htmlUrl, out Uri? htmlUri, out string? owner, out string? name))
        {
            string fullName = owner + "/" + name;

            Uri url = string.Equals(
                a: fullName,
                b: notificationRepository.FullName,
                comparisonType: StringComparison.Ordinal
            )
                ? notificationRepository.Url
                : new Uri(baseUri: htmlUri, relativeUri: "/" + fullName);

            return new(Owner: owner, Name: name, Url: url);
        }

        string[] repoParts = notificationRepository.FullName.Split('/');

        return new(Owner: repoParts[0], Name: repoParts[1], Url: notificationRepository.Url);
    }

    private static bool TryGetFromHtmlUrl(
        string? htmlUrl,
        [NotNullWhen(true)] out Uri? htmlUri,
        [NotNullWhen(true)] out string? owner,
        [NotNullWhen(true)] out string? name
    )
    {
        if (Uri.TryCreate(uriString: htmlUrl, uriKind: UriKind.Absolute, out htmlUri))
        {
            string[] segments = htmlUri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (segments.Length >= 2)
            {
                owner = segments[0];
                name = segments[1];

                return true;
            }
        }

        htmlUri = null;
        owner = null;
        name = null;

        return false;
    }
}
