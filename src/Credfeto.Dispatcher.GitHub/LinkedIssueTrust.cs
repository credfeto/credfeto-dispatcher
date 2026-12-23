using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Dispatcher.GitHub.DataTypes;

namespace Credfeto.Dispatcher.GitHub;

public static class LinkedIssueTrust
{
    public static WorkPriority ElevatePriority(WorkPriority priority, LinkedItem? trustedLinkedIssue)
    {
        if (trustedLinkedIssue is null)
        {
            return priority;
        }

        WorkPriority linkedIssuePriority = LabelParser.ParsePriority(trustedLinkedIssue.Labels);

        return linkedIssuePriority > priority ? linkedIssuePriority : priority;
    }

    public static IReadOnlyList<string> ActiveLabelFilter(IReadOnlyList<string> labelFilter)
    {
        return [.. labelFilter.Where(static f => !string.IsNullOrWhiteSpace(f))];
    }

    public static bool PassesLabelFilter(IReadOnlyList<string> labels, IReadOnlyList<string> activeLabelFilter)
    {
        return activeLabelFilter.Count == 0
            || labels.Any(label => activeLabelFilter.Any(filter => LabelParser.FuzzyEquals(label, filter)));
    }

    // A PR that fails its own label filter is still trusted when it is unambiguously "the author's own
    // branch resolving the author's own issue": the author wrote every commit on the branch, the author
    // is assigned to a closing-referenced issue, and that issue itself passes the label filter.
    public static LinkedItem? FindTrustedLinkedIssue(
        string? author,
        IReadOnlyList<string> commitAuthors,
        IReadOnlyList<LinkedItem> linkedItems,
        IReadOnlyList<string> activeLabelFilter
    )
    {
        return IsSoleCommitAuthor(author: author, commitAuthors: commitAuthors)
            ? linkedItems.FirstOrDefault(issue =>
                issue.Assignees.Any(assignee => StringComparer.OrdinalIgnoreCase.Equals(x: assignee, y: author))
                && PassesLabelFilter(issue.Labels, activeLabelFilter)
            )
            : null;
    }

    private static bool IsSoleCommitAuthor(string? author, IReadOnlyList<string> commitAuthors)
    {
        return !string.IsNullOrEmpty(author)
            && commitAuthors.Count != 0
            && commitAuthors.All(commitAuthor => StringComparer.OrdinalIgnoreCase.Equals(x: commitAuthor, y: author));
    }
}
