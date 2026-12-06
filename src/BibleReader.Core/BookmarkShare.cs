using System.Text;

namespace BibleReader.Core;

/// <summary>
/// A share link lists bookmark names and book ranges, in order.
/// It does not include the current reading or any chapter.
/// The fragment looks like #share=v1;Name|Start|End;Name|Start|End
/// with \, |, and ; escaped in the name.
/// </summary>
public sealed class BookmarkShare
{
    public const int MaxBookmarks = 40;
    public const int MaxNameLength = 80;
    public const string FragmentKey = "share=";

    private readonly BookCatalog _catalog;
    private readonly ReadingPlanService _plans;

    public BookmarkShare(BookCatalog catalog, ReadingPlanService plans)
    {
        _catalog = catalog;
        _plans = plans;
    }

    public static bool IsShareFragment(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return value.Contains(FragmentKey, StringComparison.OrdinalIgnoreCase);
    }

    public string Encode(ReadingPlan plan) => Encode(plan.Bookmarks);

    public string Encode(IReadOnlyList<Bookmark> bookmarks)
    {
        if (bookmarks.Count == 0)
        {
            throw new ReadingPlanException("There are no bookmarks to share.");
        }

        if (bookmarks.Count > MaxBookmarks)
        {
            throw new ReadingPlanException($"Share at most {MaxBookmarks} bookmarks.");
        }

        var payload = new StringBuilder("v1");
        foreach (var bookmark in bookmarks)
        {
            var name = bookmark.Name?.Trim() ?? "";
            if (name.Length == 0)
            {
                throw new ReadingPlanException("A bookmark needs a name before it can be shared.");
            }

            if (name.Length > MaxNameLength)
            {
                throw new ReadingPlanException("A bookmark name is too long to share.");
            }

            var start = _catalog.Require(bookmark.StartBook).Name;
            var end = _catalog.Require(bookmark.EndBook).Name;
            _catalog.Range(start, end);
            payload.Append(';');
            payload.Append(Escape(name));
            payload.Append('|');
            payload.Append(start);
            payload.Append('|');
            payload.Append(end);
            if (bookmark.ExcludedBooks.Count > 0)
            {
                payload.Append('|');
                payload.Append(string.Join(",", bookmark.ExcludedBooks));
            }
        }

        return payload.ToString();
    }

    public string ToUrl(string pageUrl, ReadingPlan plan)
    {
        var baseUrl = pageUrl ?? "";
        var hash = baseUrl.IndexOf('#');
        if (hash >= 0)
        {
            baseUrl = baseUrl[..hash];
        }

        return baseUrl + "#" + FragmentKey + Uri.EscapeDataString(Encode(plan));
    }

    public ShareLink Decode(string input)
    {
        if (!IsShareFragment(input) && !LooksLikePayload(input))
        {
            return ShareLink.Invalid("This link does not contain shared bookmarks.");
        }

        string payload;
        try
        {
            payload = ExtractPayload(input);
        }
        catch (UriFormatException)
        {
            return ShareLink.Invalid("This share link is damaged and could not be read.");
        }

        if (payload.Length > 20_000)
        {
            return ShareLink.Invalid("This share link is too long to read.");
        }

        try
        {
            return ShareLink.Valid(ReadPayload(payload));
        }
        catch (ReadingPlanException ex)
        {
            return ShareLink.Invalid(ex.Message);
        }
        catch (FormatException)
        {
            return ShareLink.Invalid("This share link is damaged and could not be read.");
        }
    }

    public ReadingPlan CreatePlan(IReadOnlyList<SharedBookmark> bookmarks)
    {
        var plan = new ReadingPlan { CurrentBookmarkId = "", Bookmarks = Array.Empty<Bookmark>() };
        foreach (var bookmark in bookmarks)
        {
            plan = _plans.Add(plan, bookmark.Name, bookmark.StartBook, bookmark.EndBook, excludedBooks: bookmark.ExcludedBooks);
        }

        return plan;
    }

    public ReadingPlan Append(ReadingPlan plan, IReadOnlyList<SharedBookmark> bookmarks)
    {
        foreach (var bookmark in bookmarks)
        {
            plan = _plans.Add(plan, bookmark.Name, bookmark.StartBook, bookmark.EndBook, excludedBooks: bookmark.ExcludedBooks);
        }

        return plan;
    }

    private IReadOnlyList<SharedBookmark> ReadPayload(string payload)
    {
        var records = SplitEscaped(payload, ';');
        if (records.Count == 0 || string.IsNullOrWhiteSpace(records[0]))
        {
            throw new ReadingPlanException("This share link is damaged and could not be read.");
        }

        if (!string.Equals(records[0], "v1", StringComparison.Ordinal))
        {
            var version = records[0];
            var newer = version.Length > 1
                && version[0] == 'v'
                && version[1..].All(char.IsAsciiDigit);
            throw new ReadingPlanException(newer
                ? "This share link uses a newer format than this app can read."
                : "This share link is damaged and could not be read.");
        }

        var bookmarks = new List<SharedBookmark>();
        for (var index = 1; index < records.Count; index++)
        {
            if (records[index].Length == 0)
            {
                continue;
            }

            if (bookmarks.Count >= MaxBookmarks)
            {
                throw new ReadingPlanException($"This share link has more than {MaxBookmarks} bookmarks.");
            }

            var fields = SplitEscaped(records[index], '|').Select(Unescape).ToList();
            if (fields.Count is not (3 or 4))
            {
                throw new ReadingPlanException("A bookmark in this share link is missing a name, a start book, or an end book.");
            }

            var name = fields[0].Trim();
            if (name.Length == 0)
            {
                throw new ReadingPlanException("A bookmark in this share link is missing its name.");
            }

            if (name.Length > MaxNameLength)
            {
                throw new ReadingPlanException("A bookmark name in this share link is too long.");
            }

            try
            {
                var start = _catalog.Require(fields[1].Trim());
                var end = _catalog.Require(fields[2].Trim());
                _catalog.Range(start.Name, end.Name);
                IReadOnlyList<string>? excluded = null;
                if (fields.Count == 4 && !string.IsNullOrWhiteSpace(fields[3]))
                {
                    excluded = fields[3].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                }

                bookmarks.Add(new SharedBookmark(name, start.Name, end.Name, excluded));
            }
            catch (ReadingPlanException ex)
            {
                throw new ReadingPlanException("This share link could not be used. " + ex.Message);
            }
        }

        if (bookmarks.Count == 0)
        {
            throw new ReadingPlanException("This share link does not list any bookmarks.");
        }

        return bookmarks;
    }

    private static bool LooksLikePayload(string input) =>
        input.Trim().StartsWith("v1", StringComparison.Ordinal);

    private static string ExtractPayload(string input)
    {
        var value = input.Trim();
        var marker = value.LastIndexOf(FragmentKey, StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            value = value[(marker + FragmentKey.Length)..];
        }
        else if (value.StartsWith('#'))
        {
            value = value[1..];
        }

        value = value.Trim();
        if (value.Contains('%', StringComparison.Ordinal))
        {
            value = Uri.UnescapeDataString(value);
        }

        return value.Trim();
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal);

    private static string Unescape(string value)
    {
        var current = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character != '\\')
            {
                current.Append(character);
                continue;
            }

            if (index + 1 >= value.Length)
            {
                throw new FormatException("Trailing escape.");
            }

            var next = value[++index];
            if (next is not ('\\' or '|' or ';'))
            {
                throw new FormatException("Unknown escape.");
            }

            current.Append(next);
        }

        return current.ToString();
    }

    private static List<string> SplitEscaped(string text, char separator)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '\\')
            {
                if (index + 1 >= text.Length)
                {
                    throw new FormatException("Trailing escape.");
                }

                current.Append('\\');
                current.Append(text[++index]);
                continue;
            }

            if (character == separator)
            {
                parts.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        parts.Add(current.ToString());
        return parts;
    }
}
