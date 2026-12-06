namespace BibleReader.Core;

public sealed class ShareLink
{
    private ShareLink(bool isValid, string? error, IReadOnlyList<SharedBookmark> bookmarks)
    {
        IsValid = isValid;
        Error = error;
        Bookmarks = bookmarks;
    }

    public bool IsValid { get; }

    public string? Error { get; }

    public IReadOnlyList<SharedBookmark> Bookmarks { get; }

    public static ShareLink Valid(IReadOnlyList<SharedBookmark> bookmarks) =>
        new(true, null, bookmarks);

    public static ShareLink Invalid(string error) =>
        new(false, error, Array.Empty<SharedBookmark>());
}
