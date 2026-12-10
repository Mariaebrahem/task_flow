namespace TaskFlow.Services.Notes;

// The small fixed palette offered by the note editor. Tokens are stored,
// not raw colours, so the CSS owns the actual shades and dark/print styles
// stay consistent.
public static class NoteColors
{
    public const string Sand = "sand";
    public const string Sun = "sun";
    public const string Coral = "coral";
    public const string Rose = "rose";
    public const string Mint = "mint";
    public const string Sky = "sky";
    public const string Lilac = "lilac";

    public static readonly IReadOnlyList<string> All = new[]
    {
        Sand,
        Sun,
        Coral,
        Rose,
        Mint,
        Sky,
        Lilac
    };

    public static bool IsValid(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return true;
        }

        return All.Contains(color.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    public static string? Normalize(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return null;
        }

        var trimmed = color.Trim();

        return All.FirstOrDefault(item =>
            string.Equals(item, trimmed, StringComparison.OrdinalIgnoreCase));
    }
}
