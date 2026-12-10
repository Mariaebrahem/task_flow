namespace TaskFlow.Web.Models;

public static class NoteFormatting
{
    public static string DisplayTitle(string? title) =>
        string.IsNullOrWhiteSpace(title) ? "Untitled note" : title.Trim();

    public static string TimeAgo(DateTime utc)
    {
        var delta = DateTime.UtcNow - utc;

        if (delta < TimeSpan.Zero)
        {
            delta = TimeSpan.Zero;
        }

        if (delta < TimeSpan.FromMinutes(1))
        {
            return "Just now";
        }

        if (delta < TimeSpan.FromHours(1))
        {
            var minutes = Math.Max(1, (int)delta.TotalMinutes);
            return minutes == 1 ? "1 minute ago" : $"{minutes} minutes ago";
        }

        if (delta < TimeSpan.FromDays(1))
        {
            var hours = Math.Max(1, (int)delta.TotalHours);
            return hours == 1 ? "1 hour ago" : $"{hours} hours ago";
        }

        if (delta < TimeSpan.FromDays(2))
        {
            return "Yesterday";
        }

        if (delta < TimeSpan.FromDays(7))
        {
            return $"{(int)delta.TotalDays} days ago";
        }

        return utc.ToLocalTime().ToString("MMM d, yyyy");
    }
}
