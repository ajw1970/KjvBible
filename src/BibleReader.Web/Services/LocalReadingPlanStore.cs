using BibleReader.Core;
using Microsoft.JSInterop;

namespace BibleReader.Web.Services;

public sealed class LocalReadingPlanStore
{
    public const string StorageKey = "bible-reader.plan.v2";

    private readonly IJSRuntime _js;
    private readonly ReadingPlanService _plans;

    public LocalReadingPlanStore(IJSRuntime js, ReadingPlanService plans)
    {
        _js = js;
        _plans = plans;
    }

    public async Task<ReadingPlan?> ReadAsync()
    {
        var json = await _js.InvokeAsync<string?>("bibleReaderStorage.get", StorageKey);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        return _plans.Import(json);
    }

    public async Task WriteAsync(ReadingPlan plan)
    {
        await _js.InvokeVoidAsync("bibleReaderStorage.set", StorageKey, _plans.Export(plan));
    }

    public async Task DownloadAsync(ReadingPlan plan)
    {
        await _js.InvokeVoidAsync("bibleReaderStorage.download", "bible-bookmarks.json", _plans.Export(plan));
    }
}
