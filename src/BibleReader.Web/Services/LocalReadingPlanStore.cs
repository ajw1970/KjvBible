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

    public Task<string> GetFragmentAsync() =>
        _js.InvokeAsync<string>("bibleReaderStorage.fragment").AsTask();

    public Task WatchFragmentAsync(DotNetObjectReference<ReadingSession> session) =>
        _js.InvokeVoidAsync("bibleReaderStorage.watchFragment", session).AsTask();

    public Task<string> GetPageUrlAsync() =>
        _js.InvokeAsync<string>("bibleReaderStorage.pageUrl").AsTask();

    public Task ClearFragmentAsync() =>
        _js.InvokeVoidAsync("bibleReaderStorage.clearFragment").AsTask();

    public Task<bool> CanShareAsync() =>
        _js.InvokeAsync<bool>("bibleReaderStorage.canShare").AsTask();

    public Task CopyAsync(string text) =>
        _js.InvokeVoidAsync("bibleReaderStorage.copyText", text).AsTask();

    public Task NativeShareAsync(string url) =>
        _js.InvokeVoidAsync("bibleReaderStorage.nativeShare", url).AsTask();
}
