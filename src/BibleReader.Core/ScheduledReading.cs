namespace BibleReader.Core;

public sealed record ScheduledReading(
    int StepsFromToday,
    string BookmarkId,
    string Name,
    string RangeLabel,
    string ReferenceTitle,
    string VerseLabel,
    string Passage,
    string BibleGatewayUrl);
