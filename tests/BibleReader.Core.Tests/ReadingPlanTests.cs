namespace BibleReader.Core.Tests;

public class ReadingPlanTests
{
    private readonly ReadingPlanService _plans = new(BookCatalog.Load());

    [Fact]
    public void NewPlanStartsAtGenesisOneAcrossTheWholeBible()
    {
        var plan = _plans.CreateDefault();
        var bookmark = Assert.Single(plan.Bookmarks);
        Assert.Equal(bookmark.Id, plan.CurrentBookmarkId);
        Assert.Equal("Full Bible", bookmark.Name);
        Assert.Equal("Genesis", bookmark.StartBook);
        Assert.Equal("Revelation", bookmark.EndBook);
        Assert.Equal("Genesis", bookmark.CurrentBook);
        Assert.Equal(1, bookmark.CurrentChapter);
        Assert.Equal("Genesis 1:1-31", _plans.FormatPassage(bookmark));
        Assert.True(_plans.IsFreshDefault(plan));
        Assert.Equal(
            "https://www.biblegateway.com/passage/?search=Genesis+1:1-31&version=KJV&interface=print",
            _plans.BibleGatewayUrl(_plans.FormatPassage(bookmark)));
    }

    [Fact]
    public void SingleBookmarkAdvancesAChapterAndWrapsTheRange()
    {
        var plan = _plans.CreateDefault();
        var advanced = _plans.Advance(plan);

        Assert.Equal(1, plan.Bookmarks[0].CurrentChapter);
        Assert.Equal("Genesis", _plans.Current(advanced).CurrentBook);
        Assert.Equal(2, _plans.Current(advanced).CurrentChapter);
        Assert.Equal("Genesis 2:1-25", _plans.FormatPassage(_plans.Current(advanced)));
        Assert.False(_plans.IsFreshDefault(advanced));

        var atEndOfGenesis = _plans.Update(plan, plan.Bookmarks[0] with { CurrentChapter = 50 });
        var exodus = _plans.Advance(atEndOfGenesis);
        Assert.Equal("Exodus", _plans.Current(exodus).CurrentBook);
        Assert.Equal(1, _plans.Current(exodus).CurrentChapter);
        Assert.Equal("Exodus 1:1-22", _plans.FormatPassage(_plans.Current(exodus)));

        var atEnd = _plans.Update(plan, plan.Bookmarks[0] with { CurrentBook = "Revelation", CurrentChapter = 22 });
        var wrapped = _plans.Advance(atEnd);
        Assert.Equal("Genesis", _plans.Current(wrapped).CurrentBook);
        Assert.Equal(1, _plans.Current(wrapped).CurrentChapter);
    }

    [Fact]
    public void ShortRangeWrapsToItsFirstBook()
    {
        var plan = _plans.Import("""
            {
              "CurrentName": "1 John-3 John",
              "BookMarks": [
                { "Name": "1 John-3 John", "Position": "1 John 4" }
              ]
            }
            """);

        Assert.Equal("1 John 5:1-21", PassageAfter(ref plan));
        Assert.Equal("2 John 1:1-13", PassageAfter(ref plan));
        Assert.Equal("3 John 1:1-14", PassageAfter(ref plan));
        Assert.Equal("1 John 1:1-10", PassageAfter(ref plan));
    }

    [Fact]
    public void RotationAdvancesTheCurrentBookmarkThenMovesOn()
    {
        var plan = _plans.Import("""
            {
              "CurrentName": "Gen-Deut",
              "BookMarks": [
                { "Name": "Gen-Deut", "Position": "Gen 1" },
                { "Name": "Psalm", "Position": "Psalm 1" }
              ]
            }
            """);

        plan = _plans.Advance(plan);
        Assert.Equal("Psalm", _plans.Current(plan).Name);
        Assert.Equal("Psalms", _plans.Current(plan).CurrentBook);
        Assert.Equal(1, _plans.Current(plan).CurrentChapter);
        Assert.Equal("Psalms 1:1-6", _plans.FormatPassage(_plans.Current(plan)));
        Assert.Equal(2, plan.Bookmarks[0].CurrentChapter);
        Assert.Equal("Genesis", plan.Bookmarks[0].CurrentBook);
        Assert.Equal("Genesis", plan.Bookmarks[0].StartBook);
        Assert.Equal("Deuteronomy", plan.Bookmarks[0].EndBook);

        plan = _plans.Advance(plan);
        Assert.Equal("Gen-Deut", _plans.Current(plan).Name);
        Assert.Equal("Genesis 2:1-25", _plans.FormatPassage(_plans.Current(plan)));
        Assert.Equal(2, plan.Bookmarks[1].CurrentChapter);
        Assert.Equal("Psalms 2:1-12", _plans.FormatPassage(plan.Bookmarks[1]));
    }

    [Fact]
    public void LegacySampleKeepsNamesAndReproducesTheRotation()
    {
        var original = _plans.ImportLegacySample();
        var today = _plans.DescribeCurrent(original);
        Assert.Equal("Revelation", today.Name);
        Assert.Equal("Revelation 4:1-11", today.Passage);
        Assert.Equal(
            "https://www.biblegateway.com/passage/?search=Revelation+4:1-11&version=KJV&interface=print",
            today.BibleGatewayUrl);

        var psalm = original.Bookmarks.Single(bookmark => bookmark.Name == "Psalm");
        Assert.Equal("Psalms", psalm.StartBook);
        Assert.Equal("Psalms", psalm.EndBook);
        Assert.Equal("Psalms", psalm.CurrentBook);
        Assert.Equal(22, psalm.CurrentChapter);

        Assert.Equal(
            new[]
            {
                "Genesis-Leviticus|Leviticus 15:1-33",
                "Numbers-Ruth|Deuteronomy 12:1-32",
                "Psalm|Psalms 22:1-31",
                "Matthew-John|John 2:1-25",
                "Revelation|Revelation 5:1-14",
                "Genesis-Leviticus|Leviticus 16:1-34"
            },
            NextPassages(original, 6));

        var revelation = original.Bookmarks.Single(bookmark => bookmark.Name == "Revelation");
        Assert.Equal(4, revelation.CurrentChapter);
    }

    [Fact]
    public void PreviewDoesNotMoveThePlan()
    {
        var plan = _plans.ImportLegacySample();
        var before = _plans.Export(plan);
        var preview = _plans.PreviewNext(plan, 5);

        Assert.Equal(
            new[]
            {
                "Genesis-Leviticus|Leviticus 15:1-33",
                "Numbers-Ruth|Deuteronomy 12:1-32",
                "Psalm|Psalms 22:1-31",
                "Matthew-John|John 2:1-25",
                "Revelation|Revelation 5:1-14"
            },
            preview.Select(reading => $"{reading.Name}|{reading.Passage}"));
        Assert.Equal(before, _plans.Export(plan));
        Assert.Equal(NextPassages(plan, 5), preview.Select(reading => $"{reading.Name}|{reading.Passage}"));
    }

    [Fact]
    public void AbbreviatedLegacyPositionResolvesToTheCanonicalBook()
    {
        var plan = _plans.Import("""
            {
              "CurrentName": "Psalm",
              "BookMarks": [ { "Name": "Psalm", "Position": "Ps 23" } ]
            }
            """);

        var bookmark = Assert.Single(plan.Bookmarks);
        Assert.Equal("Psalm", bookmark.Name);
        Assert.Equal("Psalms 23:1-6", _plans.FormatPassage(bookmark));
    }

    [Fact]
    public void VersionTwoKeepsAHyphenatedNameAsALabel()
    {
        var plan = _plans.Import("""
            {
              "version": 2,
              "currentBookmarkId": "a",
              "bookmarks": [
                {
                  "id": "a",
                  "name": "Morning-Psalm",
                  "startBook": "Psalms",
                  "endBook": "Psalms",
                  "currentBook": "Psalm",
                  "currentChapter": 23
                }
              ]
            }
            """);

        var bookmark = Assert.Single(plan.Bookmarks);
        Assert.Equal("Morning-Psalm", bookmark.Name);
        Assert.Equal("Psalms", bookmark.StartBook);
        Assert.Equal("Psalms", bookmark.CurrentBook);
        Assert.Equal(23, bookmark.CurrentChapter);
    }

    [Fact]
    public void ExportRoundTripsTheSample()
    {
        var plan = _plans.ImportLegacySample();
        var again = _plans.Import(_plans.Export(plan));

        Assert.Equal(plan.CurrentBookmarkId, again.CurrentBookmarkId);
        Assert.Equal(plan.Bookmarks.Select(Signature), again.Bookmarks.Select(Signature));
        Assert.Contains("\"version\": 2", _plans.Export(plan));
        Assert.Contains("\"startBook\":", _plans.Export(plan));
    }

    [Fact]
    public void SampleFileMatchesTheEmbeddedLegacyExcerpt()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "legacy-bookmarks.sample.json");
        var fromDisk = File.ReadAllText(path).Replace("\r\n", "\n").Trim();
        var embedded = _plans.LegacySampleJson.Replace("\r\n", "\n").Trim();
        Assert.Equal(fromDisk, embedded);
    }

    [Theory]
    [InlineData("""{"CurrentName":"Ezra-Jacob","BookMarks":[{"Name":"Ezra-Jacob","Position":"Esther 9"}]}""", "Jacob")]
    [InlineData("""{"CurrentName":"One-Two-Three","BookMarks":[{"Name":"One-Two-Three","Position":"John 1"}]}""", "more than one hyphen")]
    [InlineData("""{"CurrentName":"John","BookMarks":[{"Name":"John","Position":"John 99"}]}""", "21")]
    [InlineData("not json", "not valid JSON")]
    [InlineData("", "empty")]
    [InlineData("""{"version": 3, "bookmarks": []}""", "version 3")]
    public void ImportRejectsPlansThatCannotBeRead(string json, string expectedMessage)
    {
        var error = Assert.Throws<ReadingPlanException>(() => _plans.Import(json));
        Assert.Contains(expectedMessage, error.Message);
    }

    [Fact]
    public void EditsRenameReorderDeleteAndKeepTheCurrentReading()
    {
        var plan = _plans.ImportLegacySample();
        var first = plan.Bookmarks[0];
        var second = plan.Bookmarks[1];
        var revelation = plan.Bookmarks[^1];

        plan = _plans.Update(plan, first with { Name = "Law" });
        Assert.Equal("Law", plan.Bookmarks[0].Name);
        Assert.Equal("Leviticus", plan.Bookmarks[0].CurrentBook);

        plan = _plans.Move(plan, second.Id, -1);
        Assert.Equal(second.Id, plan.Bookmarks[0].Id);
        Assert.Equal(first.Id, plan.Bookmarks[1].Id);
        Assert.Equal(revelation.Id, plan.CurrentBookmarkId);

        plan = _plans.Move(plan, plan.Bookmarks[0].Id, -1);
        Assert.Equal(second.Id, plan.Bookmarks[0].Id);

        plan = _plans.SetCurrent(plan, first.Id);
        Assert.Equal(first.Id, plan.CurrentBookmarkId);
        var following = plan.Bookmarks[plan.Bookmarks.ToList().FindIndex(bookmark => bookmark.Id == first.Id) + 1];

        plan = _plans.Delete(plan, first.Id);
        Assert.Equal(following.Id, plan.CurrentBookmarkId);
        Assert.DoesNotContain(plan.Bookmarks, bookmark => bookmark.Id == first.Id);

        var outside = plan.Bookmarks[0] with { CurrentBook = "Matthew", CurrentChapter = 1 };
        var error = Assert.Throws<ReadingPlanException>(() => _plans.Update(plan, outside));
        Assert.Contains("outside", error.Message);
    }

    [Fact]
    public void DeletingTheLastBookmarkLeavesAnEmptyPlan()
    {
        var plan = _plans.CreateDefault();
        var empty = _plans.Delete(plan, plan.Bookmarks[0].Id);
        Assert.Empty(empty.Bookmarks);
        Assert.Equal("", empty.CurrentBookmarkId);
        Assert.Empty(_plans.PreviewNext(empty, 3));
    }

    [Fact]
    public void UntouchedFullBibleDefaultIsRenamedAndChosenNamesStay()
    {
        var oldDefault = new Bookmark
        {
            Id = "old",
            Name = ReadingPlanService.PreviousDefaultBookmarkName,
            StartBook = "Genesis",
            EndBook = "Revelation",
            CurrentBook = "Exodus",
            CurrentChapter = 12
        };
        var chosenFullBible = new Bookmark
        {
            Id = "chosen",
            Name = "Study",
            StartBook = "Genesis",
            EndBook = "Revelation",
            CurrentBook = "Genesis",
            CurrentChapter = 1
        };
        var sameWordsShorterRange = new Bookmark
        {
            Id = "short",
            Name = ReadingPlanService.PreviousDefaultBookmarkName,
            StartBook = "Genesis",
            EndBook = "Leviticus",
            CurrentBook = "Exodus",
            CurrentChapter = 1
        };
        var legacy = _plans.ImportLegacySample().Bookmarks[2];
        var plan = new ReadingPlan
        {
            CurrentBookmarkId = "old",
            Bookmarks = new[] { oldDefault, chosenFullBible, sameWordsShorterRange, legacy }
        };

        var renamed = _plans.RenameUntouchedDefaults(plan);

        Assert.Equal("Full Bible", renamed.Bookmarks[0].Name);
        Assert.Equal("Exodus", renamed.Bookmarks[0].CurrentBook);
        Assert.Equal(12, renamed.Bookmarks[0].CurrentChapter);
        Assert.Equal("Study", renamed.Bookmarks[1].Name);
        Assert.Equal(ReadingPlanService.PreviousDefaultBookmarkName, renamed.Bookmarks[2].Name);
        Assert.Equal("Psalm", renamed.Bookmarks[3].Name);
        Assert.Equal("old", renamed.CurrentBookmarkId);
        Assert.Same(renamed, _plans.RenameUntouchedDefaults(renamed));
    }

    [Fact]
    public void AddingABookmarkDoesNotStealTodaysPlace()
    {
        var plan = _plans.CreateDefault();
        var today = plan.CurrentBookmarkId;
        plan = _plans.Add(plan, "Psalter", "Psalm", "Psalm", "Ps", 23);
        Assert.Equal(today, plan.CurrentBookmarkId);
        var added = plan.Bookmarks[1];
        Assert.Equal("Psalter", added.Name);
        Assert.Equal("Psalms", added.StartBook);
        Assert.Equal("Psalms", added.EndBook);
        Assert.Equal(23, added.CurrentChapter);
    }

    private string PassageAfter(ref ReadingPlan plan)
    {
        plan = _plans.Advance(plan);
        return _plans.FormatPassage(_plans.Current(plan));
    }

    private IEnumerable<string> NextPassages(ReadingPlan plan, int count)
    {
        for (var step = 0; step < count; step++)
        {
            plan = _plans.Advance(plan);
            var current = _plans.Current(plan);
            yield return $"{current.Name}|{_plans.FormatPassage(current)}";
        }
    }

    private static string Signature(Bookmark bookmark) =>
        $"{bookmark.Id}|{bookmark.Name}|{bookmark.StartBook}|{bookmark.EndBook}|{bookmark.CurrentBook}|{bookmark.CurrentChapter}";
}
