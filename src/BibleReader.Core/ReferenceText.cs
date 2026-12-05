namespace BibleReader.Core;

internal static class ReferenceText
{
    public static (string First, string? Second) ParseRange(string name, int index)
    {
        var trimmed = name.Trim().Replace('–', '-').Replace('—', '-');
        var parts = trimmed.Split('-');
        if (parts.Length > 2)
        {
            throw new ReadingPlanException(
                $"Bookmark {index} (\"{trimmed}\") has more than one hyphen. Use one book, or a first-last range such as Genesis-Leviticus.");
        }

        var first = parts[0].Trim();
        if (first.Length == 0)
        {
            throw new ReadingPlanException($"Bookmark {index} needs a book name.");
        }

        if (parts.Length == 1)
        {
            return (first, null);
        }

        var second = parts[1].Trim();
        return second.Length == 0 ? (first, null) : (first, second);
    }

    public static (string Book, int Chapter) ParsePosition(string position, int index)
    {
        var trimmed = position.Trim();
        if (trimmed.Length == 0)
        {
            throw new ReadingPlanException($"Bookmark {index} needs a position such as \"John 2\" or \"John 2:1-25\".");
        }

        var beforeColon = trimmed.Split(':')[0].Trim();
        var parts = beforeColon.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !int.TryParse(parts[^1], out var chapter))
        {
            throw new ReadingPlanException(
                $"Bookmark {index} position \"{trimmed}\" should look like \"John 2\" or \"John 2:1-25\".");
        }

        var book = string.Join(' ', parts.Take(parts.Length - 1));
        return (book, chapter);
    }
}
