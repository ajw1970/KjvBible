namespace BibleReader.Core;

public static class ReadingUndo
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(8);

    public static bool CanRestore(DateTimeOffset offeredAt, DateTimeOffset now) =>
        now >= offeredAt && now - offeredAt <= Window;
}

public readonly record struct UndoOffer(ReadingPlan Previous, string MovedTo, DateTimeOffset OfferedAt)
{
    public bool IsAvailable(DateTimeOffset now) => ReadingUndo.CanRestore(OfferedAt, now);

    public ReadingPlan? Restore(DateTimeOffset now) => IsAvailable(now) ? Previous : null;
}
