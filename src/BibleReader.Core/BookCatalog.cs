using System.Text.Json;

namespace BibleReader.Core;

public sealed class BookCatalog
{
    private static readonly Lazy<BookCatalog> Cached = new(LoadCore);

    private BookCatalog(IReadOnlyList<Book> books)
    {
        Books = books;
    }

    public IReadOnlyList<Book> Books { get; }

    public static BookCatalog Load() => Cached.Value;

    /// <summary>
    /// Resolves a canonical name, an abbreviation, or a prefix of either.
    /// "Psalm" matches Psalms because the catalog name starts with that text.
    /// The first book in canonical order wins, which is the rule the console app used.
    /// </summary>
    public Book? Find(string? nameOrAbbreviation)
    {
        if (string.IsNullOrWhiteSpace(nameOrAbbreviation))
        {
            return null;
        }

        var query = nameOrAbbreviation.Trim();
        return Books.FirstOrDefault(book =>
            book.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ||
            book.AbbreviatedName.StartsWith(query, StringComparison.OrdinalIgnoreCase));
    }

    public Book Require(string? nameOrAbbreviation)
    {
        if (string.IsNullOrWhiteSpace(nameOrAbbreviation))
        {
            throw new ReadingPlanException("A book name is required.");
        }

        return Find(nameOrAbbreviation)
            ?? throw new ReadingPlanException($"No Bible book matches \"{nameOrAbbreviation.Trim()}\".");
    }

    public IReadOnlyList<Book> Range(string startName, string endName)
    {
        var start = Require(startName);
        var end = Require(endName);
        if (start.Id > end.Id)
        {
            throw new ReadingPlanException(
                $"{start.Name} comes after {end.Name}. The start book has to be the same as the end book, or earlier.");
        }

        return Books.Where(book => book.Id >= start.Id && book.Id <= end.Id).ToArray();
    }

    private static BookCatalog LoadCore()
    {
        var json = ReadResource("BibleReader.Core.BookDataList.json");
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Book catalog must be a JSON array.");
        }

        var books = new List<Book>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var name = item.GetProperty("Name").GetString() ?? "";
            var counts = item.GetProperty("ChapterVerseCounts").EnumerateArray().Select(value => value.GetInt32()).ToArray();
            var chapterCount = item.GetProperty("ChapterCount").GetInt32();
            if (counts.Length != chapterCount)
            {
                throw new InvalidOperationException(
                    $"{name} lists {chapterCount} chapters but {counts.Length} verse counts.");
            }

            books.Add(new Book(
                item.GetProperty("Id").GetInt32(),
                name,
                item.GetProperty("AbbreviatedName").GetString() ?? "",
                chapterCount,
                item.GetProperty("BookVerseCount").GetInt32(),
                counts));
        }

        books.Sort((left, right) => left.Id.CompareTo(right.Id));
        if (books.Count != 66)
        {
            throw new InvalidOperationException($"Expected 66 books and found {books.Count}.");
        }

        if (books.Select(book => book.Id).Distinct().Count() != books.Count)
        {
            throw new InvalidOperationException("Book ids are not unique.");
        }

        return new BookCatalog(books);
    }

    private static string ReadResource(string name)
    {
        var assembly = typeof(BookCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException(
                $"Missing resource {name}. Found: {string.Join(", ", assembly.GetManifestResourceNames())}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
