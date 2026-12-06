using BibleReader.Core;

namespace BibleReader.Core.Tests;

public class StarterPlanTests
{
    private readonly BookCatalog _catalog = BookCatalog.Load();
    private readonly ReadingPlanService _plans;

    public StarterPlanTests()
    {
        var next = 0;
        _plans = new ReadingPlanService(_catalog, () => $"id-{++next}");
    }

    [Fact]
    public void FullBibleIsTheUntouchedDefault()
    {
        var plan = _plans.CreateStarter(StarterPlan.FullBible);
        Assert.True(_plans.IsFreshDefault(plan));
        Assert.Equal("Full Bible", _plans.Current(plan).Name);
        Assert.Empty(_plans.Current(plan).ExcludedBooks);
    }

    [Fact]
    public void OldAndNewTestamentsAreTwoBookmarks()
    {
        var plan = _plans.CreateStarter(StarterPlan.OldAndNewTestaments);
        Assert.Equal(2, plan.Bookmarks.Count);
        Assert.Equal("Old Testament", plan.Bookmarks[0].Name);
        Assert.Equal("Genesis", plan.Bookmarks[0].StartBook);
        Assert.Equal("Malachi", plan.Bookmarks[0].EndBook);
        Assert.Equal("Genesis", plan.Bookmarks[0].CurrentBook);
        Assert.Equal(1, plan.Bookmarks[0].CurrentChapter);
        Assert.Equal("New Testament", plan.Bookmarks[1].Name);
        Assert.Equal("Matthew", plan.Bookmarks[1].StartBook);
        Assert.Equal("Revelation", plan.Bookmarks[1].EndBook);
        Assert.Equal(plan.Bookmarks[0].Id, plan.CurrentBookmarkId);
        Assert.False(_plans.IsFreshDefault(plan));
    }

    [Fact]
    public void WisdomPlanSkipsPsalmsAndProverbsInsideTheOldTestament()
    {
        var psalms = _catalog.Require("Psalm");
        Assert.Equal("Psalms", psalms.Name);

        var plan = _plans.CreateStarter(StarterPlan.OldNewAndWisdom);
        Assert.Equal(3, plan.Bookmarks.Count);
        Assert.Equal(new[] { "Psalms", "Proverbs" }, plan.Bookmarks[0].ExcludedBooks);
        Assert.Equal("Psalms and Proverbs", plan.Bookmarks[2].Name);
        Assert.Equal("Psalms", plan.Bookmarks[2].StartBook);
        Assert.Equal("Proverbs", plan.Bookmarks[2].EndBook);
        Assert.Equal("Genesis – Malachi, except Psalms and Proverbs", _plans.RangeLabel(plan.Bookmarks[0]));

        var job = _catalog.Require("Job");
        var nextAfterJob = _catalog.Books.Single(book => book.Id == job.Id + 1);
        Assert.Equal("Psalms", nextAfterJob.Name);

        var atEndOfJob = _plans.Update(plan, plan.Bookmarks[0] with
        {
            CurrentBook = "Job",
            CurrentChapter = job.ChapterCount
        });
        var advanced = _plans.Advance(atEndOfJob);
        Assert.Equal("Ecclesiastes", advanced.Bookmarks[0].CurrentBook);
        Assert.Equal(1, advanced.Bookmarks[0].CurrentChapter);
        Assert.Equal(plan.Bookmarks[1].Id, advanced.CurrentBookmarkId);
    }

    [Fact]
    public void WisdomBookmarkWrapsFromProverbsBackToPsalms()
    {
        var plan = _plans.CreateStarter(StarterPlan.OldNewAndWisdom);
        var wisdom = plan.Bookmarks[2];
        var proverbs = _catalog.Require("Proverbs");
        var atEnd = _plans.SetCurrent(
            _plans.Update(plan, wisdom with { CurrentBook = "Proverbs", CurrentChapter = proverbs.ChapterCount }),
            wisdom.Id);
        var advanced = _plans.Advance(atEnd);
        var moved = advanced.Bookmarks.Single(bookmark => bookmark.Id == wisdom.Id);
        Assert.Equal("Psalms", moved.CurrentBook);
        Assert.Equal(1, moved.CurrentChapter);
    }

    [Fact]
    public void StarterPlanRoundTripsThroughJsonAndAShareLink()
    {
        var share = new BookmarkShare(_catalog, _plans);
        var plan = _plans.CreateStarter(StarterPlan.OldNewAndWisdom);
        var imported = _plans.Import(_plans.Export(plan));
        Assert.Equal(new[] { "Psalms", "Proverbs" }, imported.Bookmarks[0].ExcludedBooks);

        var shared = share.Decode(share.Encode(plan));
        Assert.True(shared.IsValid);
        var adopted = share.CreatePlan(shared.Bookmarks);
        Assert.Equal(new[] { "Psalms", "Proverbs" }, adopted.Bookmarks[0].ExcludedBooks);
        Assert.Equal("Psalms", adopted.Bookmarks[2].StartBook);
    }
}
