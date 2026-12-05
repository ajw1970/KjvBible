namespace BibleReader.Core;

public sealed record ReadingPlan
{
    public required string CurrentBookmarkId { get; init; }

    public required IReadOnlyList<Bookmark> Bookmarks { get; init; }
}
