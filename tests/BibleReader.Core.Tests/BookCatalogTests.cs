namespace BibleReader.Core.Tests;

public class BookCatalogTests
{
    private readonly BookCatalog _catalog = BookCatalog.Load();

    [Fact]
    public void LoadsTheProtestantCanonInOrder()
    {
        Assert.Equal(66, _catalog.Books.Count);
        Assert.Equal("Genesis", _catalog.Books[0].Name);
        Assert.Equal("Revelation", _catalog.Books[^1].Name);
        Assert.Equal(50, _catalog.Books[0].ChapterCount);
        Assert.Equal(22, _catalog.Books[^1].ChapterCount);
    }

    [Fact]
    public void VerseCountsMatchTheChapterArrays()
    {
        foreach (var book in _catalog.Books)
        {
            Assert.Equal(book.ChapterCount, book.ChapterVerseCounts.Count);
            Assert.Equal(book.BookVerseCount, book.ChapterVerseCounts.Sum());
        }
    }

    [Theory]
    [InlineData("Psalm", "Psalms")]
    [InlineData("Psalms", "Psalms")]
    [InlineData("Ps", "Psalms")]
    [InlineData("psalm", "Psalms")]
    [InlineData("Gen", "Genesis")]
    [InlineData("Ex", "Exodus")]
    [InlineData("1 John", "1 John")]
    [InlineData("John", "John")]
    [InlineData("Song", "Song of Solomon")]
    [InlineData("Rev", "Revelation")]
    [InlineData("Matt", "Matthew")]
    public void ResolvesNamesTheConsoleAppAccepted(string query, string expected)
    {
        Assert.Equal(expected, _catalog.Find(query)?.Name);
    }

    [Fact]
    public void UnknownBookDoesNotMatch()
    {
        Assert.Null(_catalog.Find("Jacob"));
        Assert.Null(_catalog.Find(" "));
    }

    [Fact]
    public void GenesisThroughDeuteronomyHasTheConsoleChapterCount()
    {
        var range = _catalog.Range("Gen", "Deut");
        Assert.Equal(5, range.Count);
        Assert.Equal(50 + 40 + 27 + 36 + 34, range.Sum(book => book.ChapterCount));
    }

    [Fact]
    public void InvertedRangeIsRejected()
    {
        var error = Assert.Throws<ReadingPlanException>(() => _catalog.Range("Revelation", "Genesis"));
        Assert.Contains("comes after", error.Message);
    }
}
