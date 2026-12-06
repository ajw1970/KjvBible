namespace BibleReader.Core;

public sealed record Bookmark
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string StartBook { get; init; }

    public required string EndBook { get; init; }

    public required string CurrentBook { get; init; }

    public required int CurrentChapter { get; init; }

    /// <summary>
    /// Books inside the start–end range that this bookmark does not read.
    /// Empty for an ordinary range. Names are catalog names, such as Psalms.
    /// </summary>
    public IReadOnlyList<string> ExcludedBooks { get; init; } = Array.Empty<string>();
}
