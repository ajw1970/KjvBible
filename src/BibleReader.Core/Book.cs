namespace BibleReader.Core;

public sealed record Book(
    int Id,
    string Name,
    string AbbreviatedName,
    int ChapterCount,
    int BookVerseCount,
    IReadOnlyList<int> ChapterVerseCounts);
