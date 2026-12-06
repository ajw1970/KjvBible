namespace BibleReader.Core;

public sealed class ReadingPlanService
{
    public const string DefaultBookmarkName = "Full Bible";

    /// <summary>
    /// The name the first version of the site assigned to a new visitor's only bookmark.
    /// </summary>
    public const string PreviousDefaultBookmarkName = "Genesis–Revelation";

    private readonly BookCatalog _catalog;
    private readonly Func<string> _newId;

    public ReadingPlanService(BookCatalog catalog, Func<string>? newId = null)
    {
        _catalog = catalog;
        _newId = newId ?? (() => Guid.NewGuid().ToString("n"));
        LegacySampleJson = ReadResource("BibleReader.Core.legacy-bookmarks.sample.json");
    }

    public string LegacySampleJson { get; }

    public ReadingPlan CreateDefault()
    {
        return Add(
            new ReadingPlan { CurrentBookmarkId = "", Bookmarks = Array.Empty<Bookmark>() },
            DefaultBookmarkName,
            "Genesis",
            "Revelation");
    }

    public ReadingPlan ImportLegacySample() => Import(LegacySampleJson);

    public bool IsFreshDefault(ReadingPlan plan)
    {
        if (plan.Bookmarks.Count != 1)
        {
            return false;
        }

        var bookmark = plan.Bookmarks[0];
        return bookmark.Id == plan.CurrentBookmarkId
            && bookmark.Name == DefaultBookmarkName
            && bookmark.StartBook == "Genesis"
            && bookmark.EndBook == "Revelation"
            && bookmark.CurrentBook == "Genesis"
            && bookmark.CurrentChapter == 1
            && bookmark.ExcludedBooks.Count == 0;
    }

    public ReadingPlan CreateStarter(StarterPlan plan)
    {
        var empty = new ReadingPlan { CurrentBookmarkId = "", Bookmarks = Array.Empty<Bookmark>() };
        var matthew = _catalog.Require("Matthew");
        var oldTestamentEnd = _catalog.Books.Last(book => book.Id < matthew.Id).Name;
        var newTestamentEnd = _catalog.Books[^1].Name;
        return plan switch
        {
            StarterPlan.FullBible => CreateDefault(),
            StarterPlan.OldAndNewTestaments => Add(
                Add(empty, "Old Testament", "Genesis", oldTestamentEnd),
                "New Testament",
                matthew.Name,
                newTestamentEnd),
            StarterPlan.OldNewAndWisdom => Add(
                Add(
                    Add(empty, "Old Testament", "Genesis", oldTestamentEnd, excludedBooks: new[] { "Psalm", "Proverbs" }),
                    "New Testament",
                    matthew.Name,
                    newTestamentEnd),
                "Psalms and Proverbs",
                "Psalm",
                "Proverbs"),
            _ => throw new ReadingPlanException("That starting plan is not available.")
        };
    }

    public Bookmark Current(ReadingPlan plan) => plan.Bookmarks[CurrentIndex(plan)];

    public int CurrentIndex(ReadingPlan plan)
    {
        for (var index = 0; index < plan.Bookmarks.Count; index++)
        {
            if (plan.Bookmarks[index].Id == plan.CurrentBookmarkId)
            {
                return index;
            }
        }

        throw new ReadingPlanException("The current reading is not in the list.");
    }

    public string BibleGatewayUrl(string passage)
    {
        if (string.IsNullOrWhiteSpace(passage))
        {
            throw new ReadingPlanException("A passage is required.");
        }

        var search = passage.Trim().Replace(" ", "+", StringComparison.Ordinal);
        return $"https://www.biblegateway.com/passage/?search={search}&version=KJV&interface=print";
    }

    public string FormatPassage(Bookmark bookmark) => Describe(bookmark, 0).Passage;

    public string RangeLabel(Bookmark bookmark)
    {
        var label = RangeLabel(bookmark.StartBook, bookmark.EndBook);
        if (bookmark.ExcludedBooks.Count == 0)
        {
            return label;
        }

        return $"{label}, except {JoinNames(bookmark.ExcludedBooks)}";
    }

    private static string JoinNames(IReadOnlyList<string> names)
    {
        if (names.Count == 1)
        {
            return names[0];
        }

        if (names.Count == 2)
        {
            return $"{names[0]} and {names[1]}";
        }

        return string.Join(", ", names.Take(names.Count - 1)) + ", and " + names[^1];
    }

    public string RangeLabel(string startBook, string endBook)
    {
        var start = _catalog.Require(startBook).Name;
        var end = _catalog.Require(endBook).Name;
        return start == end ? start : $"{start} – {end}";
    }

    public ScheduledReading DescribeCurrent(ReadingPlan plan) => Describe(Current(plan), 0);

    public ScheduledReading Describe(Bookmark bookmark, int stepsFromToday)
    {
        var normalized = Normalize(bookmark);
        var book = _catalog.Require(normalized.CurrentBook);
        var verses = book.ChapterVerseCounts[normalized.CurrentChapter - 1];
        var title = $"{book.Name} {normalized.CurrentChapter}";
        var passage = $"{title}:1-{verses}";
        var verseLabel = verses == 1 ? "Verse 1" : $"Verses 1–{verses}";
        return new ScheduledReading(
            stepsFromToday,
            normalized.Id,
            normalized.Name,
            RangeLabel(normalized),
            title,
            verseLabel,
            passage,
            BibleGatewayUrl(passage));
    }

    public ReadingPlan Advance(ReadingPlan plan)
    {
        if (plan.Bookmarks.Count == 0)
        {
            throw new ReadingPlanException("There is no bookmark to advance.");
        }

        var bookmarks = plan.Bookmarks.ToList();
        var index = CurrentIndex(plan);
        bookmarks[index] = AdvanceChapter(bookmarks[index]);
        var next = index + 1 >= bookmarks.Count ? 0 : index + 1;
        return new ReadingPlan
        {
            CurrentBookmarkId = bookmarks[next].Id,
            Bookmarks = bookmarks
        };
    }

    public IReadOnlyList<ScheduledReading> PreviewNext(ReadingPlan plan, int count)
    {
        if (count < 0)
        {
            throw new ReadingPlanException("The number of readings cannot be negative.");
        }

        if (count > 500)
        {
            throw new ReadingPlanException("Preview at most 500 readings.");
        }

        if (plan.Bookmarks.Count == 0 || count == 0)
        {
            return Array.Empty<ScheduledReading>();
        }

        var cursor = plan;
        var readings = new List<ScheduledReading>(count);
        for (var step = 1; step <= count; step++)
        {
            cursor = Advance(cursor);
            readings.Add(Describe(Current(cursor), step));
        }

        return readings;
    }

    public ReadingPlan Add(
        ReadingPlan plan,
        string? name,
        string startBook,
        string endBook,
        string? currentBook = null,
        int currentChapter = 1,
        IReadOnlyList<string>? excludedBooks = null)
    {
        var start = _catalog.Require(startBook);
        var end = _catalog.Require(endBook);
        var current = _catalog.Require(string.IsNullOrWhiteSpace(currentBook) ? start.Name : currentBook);
        var bookmark = Normalize(new Bookmark
        {
            Id = _newId(),
            Name = string.IsNullOrWhiteSpace(name) ? DefaultName(start, end) : name,
            StartBook = start.Name,
            EndBook = end.Name,
            CurrentBook = current.Name,
            CurrentChapter = currentChapter,
            ExcludedBooks = excludedBooks ?? Array.Empty<string>()
        });

        var bookmarks = plan.Bookmarks.ToList();
        bookmarks.Add(bookmark);
        var currentId = string.IsNullOrEmpty(plan.CurrentBookmarkId) ? bookmark.Id : plan.CurrentBookmarkId;
        return new ReadingPlan
        {
            CurrentBookmarkId = currentId,
            Bookmarks = bookmarks
        };
    }

    public ReadingPlan Update(ReadingPlan plan, Bookmark bookmark)
    {
        var normalized = Normalize(bookmark);
        var bookmarks = plan.Bookmarks.ToList();
        var index = bookmarks.FindIndex(item => item.Id == normalized.Id);
        if (index < 0)
        {
            throw new ReadingPlanException("That bookmark is no longer in the list.");
        }

        bookmarks[index] = normalized;
        return new ReadingPlan
        {
            CurrentBookmarkId = plan.CurrentBookmarkId,
            Bookmarks = bookmarks
        };
    }

    public ReadingPlan Move(ReadingPlan plan, string id, int direction)
    {
        if (direction != -1 && direction != 1)
        {
            throw new ReadingPlanException("Move a bookmark by one place at a time.");
        }

        var bookmarks = plan.Bookmarks.ToList();
        var index = bookmarks.FindIndex(item => item.Id == id);
        if (index < 0)
        {
            throw new ReadingPlanException("That bookmark is no longer in the list.");
        }

        var target = index + direction;
        if (target < 0 || target >= bookmarks.Count)
        {
            return plan;
        }

        (bookmarks[index], bookmarks[target]) = (bookmarks[target], bookmarks[index]);
        return new ReadingPlan
        {
            CurrentBookmarkId = plan.CurrentBookmarkId,
            Bookmarks = bookmarks
        };
    }

    public ReadingPlan Delete(ReadingPlan plan, string id)
    {
        var bookmarks = plan.Bookmarks.ToList();
        var index = bookmarks.FindIndex(item => item.Id == id);
        if (index < 0)
        {
            throw new ReadingPlanException("That bookmark is no longer in the list.");
        }

        var removingCurrent = bookmarks[index].Id == plan.CurrentBookmarkId;
        bookmarks.RemoveAt(index);
        var currentId = plan.CurrentBookmarkId;
        if (removingCurrent)
        {
            currentId = bookmarks.Count == 0 ? "" : bookmarks[Math.Min(index, bookmarks.Count - 1)].Id;
        }

        return new ReadingPlan
        {
            CurrentBookmarkId = currentId,
            Bookmarks = bookmarks
        };
    }

    public ReadingPlan SetCurrent(ReadingPlan plan, string id)
    {
        if (plan.Bookmarks.All(bookmark => bookmark.Id != id))
        {
            throw new ReadingPlanException("That bookmark is no longer in the list.");
        }

        return plan with { CurrentBookmarkId = id };
    }

    /// <summary>
    /// Renames a bookmark that still has the original generated full-Bible name.
    /// A name someone typed, or the same words on a shorter range, is left alone.
    /// Returns the same instance when nothing changes.
    /// </summary>
    public ReadingPlan RenameUntouchedDefaults(ReadingPlan plan)
    {
        var changed = false;
        var bookmarks = new List<Bookmark>(plan.Bookmarks.Count);
        foreach (var bookmark in plan.Bookmarks)
        {
            if (IsUntouchedDefaultName(bookmark))
            {
                bookmarks.Add(bookmark with { Name = DefaultBookmarkName });
                changed = true;
            }
            else
            {
                bookmarks.Add(bookmark);
            }
        }

        return changed ? plan with { Bookmarks = bookmarks } : plan;
    }

    public static bool IsUntouchedDefaultName(Bookmark bookmark) =>
        bookmark.Name == PreviousDefaultBookmarkName
        && bookmark.StartBook == "Genesis"
        && bookmark.EndBook == "Revelation";

    public string Export(ReadingPlan plan) => ReadingPlanJson.Export(plan);

    public ReadingPlan Import(string json) => Accept(ReadingPlanJson.Parse(json, _newId));

    private Bookmark AdvanceChapter(Bookmark bookmark)
    {
        var normalized = Normalize(bookmark);
        var current = _catalog.Require(normalized.CurrentBook);
        var range = IncludedBooks(normalized);
        if (normalized.CurrentChapter < current.ChapterCount && !IsExcluded(normalized, current.Name))
        {
            return normalized with { CurrentChapter = normalized.CurrentChapter + 1 };
        }

        var nextBook = range.FirstOrDefault(book => book.Id > current.Id) ?? range[0];
        return normalized with { CurrentBook = nextBook.Name, CurrentChapter = 1 };
    }

    private IReadOnlyList<Book> IncludedBooks(Bookmark bookmark)
    {
        var range = _catalog.Range(bookmark.StartBook, bookmark.EndBook);
        var included = range.Where(book => !IsExcluded(bookmark, book.Name)).ToArray();
        if (included.Length == 0)
        {
            throw new ReadingPlanException("A bookmark has to include at least one book.");
        }

        return included;
    }

    private static bool IsExcluded(Bookmark bookmark, string bookName) =>
        bookmark.ExcludedBooks.Any(name => string.Equals(name, bookName, StringComparison.OrdinalIgnoreCase));

    private ReadingPlan Accept(ReadingPlan plan)
    {
        var bookmarks = new List<Bookmark>(plan.Bookmarks.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bookmark in plan.Bookmarks)
        {
            var normalized = Normalize(bookmark);
            if (!seen.Add(normalized.Id))
            {
                throw new ReadingPlanException("Two bookmarks use the same id.");
            }

            bookmarks.Add(normalized);
        }

        if (bookmarks.Count == 0)
        {
            if (!string.IsNullOrEmpty(plan.CurrentBookmarkId))
            {
                throw new ReadingPlanException("An empty plan cannot name a current bookmark.");
            }

            return new ReadingPlan { CurrentBookmarkId = "", Bookmarks = bookmarks };
        }

        if (bookmarks.All(bookmark => bookmark.Id != plan.CurrentBookmarkId))
        {
            throw new ReadingPlanException("The file does not say which bookmark is the current reading.");
        }

        return new ReadingPlan
        {
            CurrentBookmarkId = plan.CurrentBookmarkId,
            Bookmarks = bookmarks
        };
    }

    private Bookmark Normalize(Bookmark bookmark)
    {
        var name = bookmark.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            throw new ReadingPlanException("A bookmark needs a name.");
        }

        var id = bookmark.Id?.Trim() ?? "";
        if (id.Length == 0)
        {
            throw new ReadingPlanException("A bookmark needs an id.");
        }

        var start = _catalog.Require(bookmark.StartBook);
        var end = _catalog.Require(bookmark.EndBook);
        var current = _catalog.Require(bookmark.CurrentBook);
        var range = _catalog.Range(start.Name, end.Name);
        if (range.All(book => book.Id != current.Id))
        {
            throw new ReadingPlanException($"{current.Name} is outside {start.Name}–{end.Name}.");
        }

        var excluded = new List<string>();
        foreach (var raw in bookmark.ExcludedBooks)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var book = _catalog.Require(raw);
            if (range.All(item => item.Id != book.Id))
            {
                throw new ReadingPlanException($"{book.Name} is outside {start.Name}–{end.Name}, so it cannot be skipped.");
            }

            if (excluded.Contains(book.Name, StringComparer.Ordinal))
            {
                continue;
            }

            excluded.Add(book.Name);
        }

        excluded.Sort((left, right) => _catalog.Require(left).Id.CompareTo(_catalog.Require(right).Id));
        if (excluded.Count >= range.Count)
        {
            throw new ReadingPlanException("A bookmark has to include at least one book.");
        }

        if (excluded.Contains(current.Name, StringComparer.Ordinal))
        {
            throw new ReadingPlanException($"{current.Name} is skipped on this bookmark.");
        }

        if (bookmark.CurrentChapter < 1 || bookmark.CurrentChapter > current.ChapterCount)
        {
            throw new ReadingPlanException(
                $"{current.Name} has {current.ChapterCount} chapters, so chapter {bookmark.CurrentChapter} is not valid.");
        }

        return bookmark with
        {
            Id = id,
            Name = name,
            StartBook = start.Name,
            EndBook = end.Name,
            CurrentBook = current.Name,
            ExcludedBooks = excluded
        };
    }

    private static string DefaultName(Book start, Book end) =>
        start.Name == end.Name ? start.Name : $"{start.Name}–{end.Name}";

    private static string ReadResource(string name)
    {
        var assembly = typeof(ReadingPlanService).Assembly;
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException(
                $"Missing resource {name}. Found: {string.Join(", ", assembly.GetManifestResourceNames())}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
