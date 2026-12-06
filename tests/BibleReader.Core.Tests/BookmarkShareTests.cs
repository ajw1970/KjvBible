namespace BibleReader.Core.Tests;

public class BookmarkShareTests
{
    private readonly ReadingPlanService _plans = new(BookCatalog.Load());
    private readonly BookmarkShare _share;

    public BookmarkShareTests()
    {
        _share = new BookmarkShare(BookCatalog.Load(), _plans);
    }

    [Fact]
    public void RoundTripKeepsNamesAndRangesAndDropsTheCurrentReading()
    {
        var plan = _plans.ImportLegacySample();
        var payload = _share.Encode(plan);
        var url = _share.ToUrl("https://example.test/app/?from=home", plan);

        Assert.StartsWith("v1;", payload);
        Assert.Contains("Genesis-Leviticus|Genesis|Leviticus", payload);
        Assert.Contains("Psalm|Psalms|Psalms", payload);
        Assert.Contains("Revelation|Revelation|Revelation", payload);
        Assert.DoesNotContain("15", payload);
        Assert.DoesNotContain("22", payload);
        Assert.DoesNotContain(plan.CurrentBookmarkId, payload);
        Assert.Equal("https://example.test/app/?from=home#share=" + Uri.EscapeDataString(payload), url);

        var fromPayload = _share.Decode(payload);
        var fromUrl = _share.Decode(url);
        var fromHash = _share.Decode("#share=" + Uri.EscapeDataString(payload));

        Assert.True(fromPayload.IsValid);
        Assert.Equal(Describe(fromPayload), Describe(fromUrl));
        Assert.Equal(Describe(fromPayload), Describe(fromHash));

        var adopted = _share.CreatePlan(fromPayload.Bookmarks);
        Assert.Equal(plan.Bookmarks.Select(bookmark => bookmark.Name), adopted.Bookmarks.Select(bookmark => bookmark.Name));
        Assert.All(adopted.Bookmarks, bookmark => Assert.Equal(1, bookmark.CurrentChapter));
        Assert.Equal(adopted.Bookmarks[0].StartBook, adopted.Bookmarks[0].CurrentBook);
        Assert.Equal(adopted.Bookmarks[0].Id, adopted.CurrentBookmarkId);
        Assert.Equal("Leviticus", plan.Bookmarks[0].CurrentBook);
    }

    [Fact]
    public void NamesWithSeparatorsRoundTrip()
    {
        var plan = _plans.CreateDefault();
        plan = _plans.Update(plan, plan.Bookmarks[0] with { Name = @"Law; Prophets\ and | the rest" });
        plan = _plans.Add(plan, "Psalter", "Psalm", "Psalm");

        var encoded = _share.Encode(plan);
        var decoded = _share.Decode(_share.ToUrl("http://localhost:5269/", plan));
        Assert.True(decoded.IsValid, encoded + " || " + decoded.Error);
        Assert.Equal(new[] { @"Law; Prophets\ and | the rest", "Psalter" }, decoded.Bookmarks.Select(bookmark => bookmark.Name));
        Assert.Equal("Psalms", decoded.Bookmarks[1].StartBook);
        Assert.Equal("Psalms", decoded.Bookmarks[1].EndBook);
    }

    [Fact]
    public void AppendingKeepsTheCurrentReading()
    {
        var existing = _plans.ImportLegacySample();
        var currentId = existing.CurrentBookmarkId;
        var shared = _share.Decode(_share.Encode(_plans.CreateDefault()));
        var appended = _share.Append(existing, shared.Bookmarks);

        Assert.Equal(currentId, appended.CurrentBookmarkId);
        Assert.Equal(existing.Bookmarks.Count + 1, appended.Bookmarks.Count);
        var added = appended.Bookmarks[^1];
        Assert.Equal("Full Bible", added.Name);
        Assert.Equal("Genesis", added.CurrentBook);
        Assert.Equal(1, added.CurrentChapter);
        Assert.Equal("Leviticus", existing.Bookmarks[0].CurrentBook);
        Assert.Equal("Leviticus", appended.Bookmarks[0].CurrentBook);
    }

    [Theory]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("https://example.test/")]
    [InlineData("#share=")]
    [InlineData("#share=v1")]
    [InlineData("#share=v2;Name|Genesis|Exodus")]
    [InlineData("#share=v1;OnlyName")]
    [InlineData("#share=v1;|Genesis|Exodus")]
    [InlineData("#share=v1;%ZZ")]
    [InlineData("#share=v1;Nope|NotABook|Genesis")]
    [InlineData("#share=v1;Backwards|Revelation|Genesis")]
    public void InvalidLinksDoNotCrash(string input)
    {
        var link = _share.Decode(input);
        Assert.False(link.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(link.Error));
        Assert.Empty(link.Bookmarks);
    }

    [Fact]
    public void GarbageIsNotDescribedAsANewerFormat()
    {
        var link = _share.Decode("#share=not-a-real-link");
        Assert.False(link.IsValid);
        Assert.Contains("damaged", link.Error);
        Assert.DoesNotContain("newer", link.Error);
    }

    [Fact]
    public void UnknownBookExplainsTheProblem()
    {
        var link = _share.Decode("#share=v1;Morning|NotABook|Psalms");
        Assert.False(link.IsValid);
        Assert.Contains("NotABook", link.Error);
    }

    private static IEnumerable<string> Describe(ShareLink link) =>
        link.Bookmarks.Select(bookmark => $"{bookmark.Name}|{bookmark.StartBook}|{bookmark.EndBook}");
}
