using BibleReader.Core;

namespace BibleReader.Core.Tests;

public class ReadingUndoTests
{
    private readonly ReadingPlanService _plans = new(BookCatalog.Load());

    [Fact]
    public void UndoRestoresThePositionNextReadingLeft()
    {
        var before = _plans.CreateDefault();
        var offeredAt = DateTimeOffset.Parse("2026-12-06T12:00:00Z");
        var after = _plans.Advance(before);
        var offer = new UndoOffer(before, _plans.DescribeCurrent(after).ReferenceTitle, offeredAt);

        Assert.Equal("Genesis 2", offer.MovedTo);
        var restored = offer.Restore(offeredAt.AddSeconds(8));
        Assert.NotNull(restored);
        Assert.Equal("Genesis", _plans.Current(restored).CurrentBook);
        Assert.Equal(1, _plans.Current(restored).CurrentChapter);
        Assert.Equal(before.CurrentBookmarkId, restored.CurrentBookmarkId);
        Assert.Null(offer.Restore(offeredAt.AddSeconds(8).AddTicks(1)));
    }

    [Fact]
    public void UndoIsClosedBeforeItIsOffered()
    {
        var before = _plans.CreateDefault();
        var offeredAt = DateTimeOffset.Parse("2026-12-06T12:00:00Z");
        var offer = new UndoOffer(before, "Genesis 2", offeredAt);
        Assert.Null(offer.Restore(offeredAt.AddSeconds(-1)));
    }
}
