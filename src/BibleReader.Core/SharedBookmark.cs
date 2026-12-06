namespace BibleReader.Core;

public sealed record SharedBookmark(
    string Name,
    string StartBook,
    string EndBook,
    IReadOnlyList<string>? ExcludedBooks = null);
