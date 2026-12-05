namespace BibleReader.Core;

public sealed record Bookmark
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string StartBook { get; init; }

    public required string EndBook { get; init; }

    public required string CurrentBook { get; init; }

    public required int CurrentChapter { get; init; }
}
