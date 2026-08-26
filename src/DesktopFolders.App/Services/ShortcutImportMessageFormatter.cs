using System.Text;

namespace DesktopFolders.App.Services;

public static class ShortcutImportMessageFormatter
{
    private const int MaxDisplayedReasons = 5;

    public static string Format(ShortcutImportSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var builder = new StringBuilder()
            .Append("Added ")
            .Append(summary.AddedCount)
            .Append(summary.AddedCount == 1 ? " shortcut. " : " shortcuts. ")
            .Append("Skipped ")
            .Append(summary.Rejections.Count)
            .Append(summary.Rejections.Count == 1 ? " item." : " items.");

        var reasons = summary.Rejections
            .Select(rejection => rejection.Reason)
            .Where(reason => !string.IsNullOrWhiteSpace(reason))
            .Take(MaxDisplayedReasons)
            .ToArray();
        foreach (var reason in reasons)
        {
            builder.AppendLine().Append("• ").Append(reason);
        }

        var omittedCount = summary.Rejections.Count - reasons.Length;
        if (omittedCount > 0)
        {
            builder.AppendLine()
                .Append("• ")
                .Append(omittedCount)
                .Append(omittedCount == 1 ? " more item was skipped." : " more items were skipped.");
        }

        return builder.ToString();
    }
}
