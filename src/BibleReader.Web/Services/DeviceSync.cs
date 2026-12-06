using System.Text;
using System.Text.Json;
using BibleReader.Core;
using BibleReader.Sync;
using Microsoft.JSInterop;

namespace BibleReader.Web.Services;

public sealed class DeviceSync
{
    public const string StorageKey = "bible-reader.sync.v1";

    private readonly IJSRuntime _js;
    private readonly SyncClient _client;
    private readonly ReadingPlanService _plans;
    private readonly LocalReadingPlanStore _store;
    private readonly DotNetObjectReference<DeviceSync> _self;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Func<ReadingPlan?>? _current;
    private Action<ReadingPlan>? _apply;
    private SyncRecord? _record;
    private int _generation;
    private CancellationTokenSource? _delay;

    public DeviceSync(IJSRuntime js, SyncClient client, ReadingPlanService plans, LocalReadingPlanStore store)
    {
        _js = js;
        _client = client;
        _plans = plans;
        _store = store;
        _self = DotNetObjectReference.Create(this);
    }

    public string? Code => _record?.Code;

    public string? Status { get; private set; }

    public bool IsOn => _record is not null;

    public event Action? Changed;

    public async Task StartAsync(Func<ReadingPlan?> current, Action<ReadingPlan> apply, bool skipInitialPull)
    {
        _current = current;
        _apply = apply;
        _record = await ReadRecordAsync();
        try
        {
            await _js.InvokeVoidAsync("bibleReaderStorage.watchVisibility", _self);
        }
        catch (JSException)
        {
            // Pull still runs on load. Later focus events are a bonus.
        }

        if (_record is null)
        {
            return;
        }

        if (skipInitialPull)
        {
            Status = "Synced";
            Changed?.Invoke();
            return;
        }

        await PullAsync();
    }

    public async Task TurnOnAsync()
    {
        var plan = _current?.Invoke() ?? throw new InvalidOperationException("There is no reading plan to sync.");
        var code = SyncCode.Generate();
        Status = "Syncing…";
        Changed?.Invoke();
        DateTimeOffset updatedAt;
        try
        {
            updatedAt = await _client.PutAsync(code, _plans.Export(plan));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            Status = ex is HttpRequestException or TaskCanceledException
                ? "Offline — saved on this device"
                : "Sync problem — saved on this device";
            Changed?.Invoke();
            throw;
        }

        _record = new SyncRecord { Code = code, UpdatedAt = updatedAt, Dirty = false };
        await SaveRecordAsync();
        Status = "Synced";
        Changed?.Invoke();
    }

    public async Task JoinAsync(string code)
    {
        var trimmed = code.Trim();
        if (!SyncCode.IsValid(trimmed))
        {
            throw new InvalidOperationException("That code doesn't look right. It should be a long string of letters and numbers.");
        }

        Status = "Syncing…";
        Changed?.Invoke();
        RemoteSync? remote;
        try
        {
            remote = await _client.GetAsync(trimmed);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            Status = ex is HttpRequestException or TaskCanceledException
                ? "Offline — saved on this device"
                : "Sync problem — saved on this device";
            Changed?.Invoke();
            throw;
        }

        if (remote is null)
        {
            Status = _record is null ? null : "Synced";
            Changed?.Invoke();
            throw new InvalidOperationException("Nothing is saved for that code yet.");
        }

        var plan = _plans.Import(remote.StateJson);
        await _store.WriteAsync(plan);
        _record = new SyncRecord { Code = trimmed, UpdatedAt = remote.UpdatedAt, Dirty = false };
        await SaveRecordAsync();
        _apply?.Invoke(plan);
        Status = "Synced";
        Changed?.Invoke();
    }

    public async Task TurnOffAsync()
    {
        _delay?.Cancel();
        _record = null;
        Status = null;
        try
        {
            await _js.InvokeVoidAsync("bibleReaderStorage.remove", StorageKey);
        }
        catch (JSException)
        {
            await _js.InvokeVoidAsync("bibleReaderStorage.set", StorageKey, "");
        }

        Changed?.Invoke();
    }

    public void NoteLocalChange()
    {
        if (_record is null)
        {
            return;
        }

        _record.Dirty = true;
        _record.UpdatedAt = DateTimeOffset.UtcNow;
        _generation++;
        _ = SaveRecordAsync();
        _delay?.Cancel();
        var tokenSource = new CancellationTokenSource();
        _delay = tokenSource;
        _ = DelayedPushAsync(tokenSource.Token);
    }

    [JSInvokable]
    public Task OnVisible() => PullAsync();

    public async Task PullAsync()
    {
        if (_record is null)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            Status = "Syncing…";
            Changed?.Invoke();
            RemoteSync? remote;
            try
            {
                remote = await _client.GetAsync(_record.Code);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                Status = ex is HttpRequestException or TaskCanceledException
                    ? "Offline — saved on this device"
                    : "Sync problem — saved on this device";
                Changed?.Invoke();
                return;
            }

            var step = SyncMerge.Decide(_record.UpdatedAt, _record.Dirty, remote?.UpdatedAt);
            if (step == SyncStep.UseRemote && remote is not null)
            {
                ReadingPlan plan;
                try
                {
                    plan = _plans.Import(remote.StateJson);
                }
                catch (ReadingPlanException)
                {
                    Status = "Sync problem — saved on this device";
                    Changed?.Invoke();
                    return;
                }

                await _store.WriteAsync(plan);
                _record.UpdatedAt = remote.UpdatedAt;
                _record.Dirty = false;
                await SaveRecordAsync();
                _apply?.Invoke(plan);
            }
            else if (step == SyncStep.UploadLocal)
            {
                await PushCoreAsync();
            }

            if (Status == "Syncing…")
            {
                Status = "Synced";
            }

            Changed?.Invoke();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task DelayedPushAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(800, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        await PushAsync();
    }

    private async Task PushAsync()
    {
        if (_record is null)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            Status = "Syncing…";
            Changed?.Invoke();
            await PushCoreAsync();
            Changed?.Invoke();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task PushCoreAsync()
    {
        if (_record is null)
        {
            return;
        }

        var plan = _current?.Invoke();
        if (plan is null)
        {
            Status = "Sync problem — saved on this device";
            return;
        }

        var generation = _generation;
        try
        {
            var updatedAt = await _client.PutAsync(_record.Code, _plans.Export(plan));
            if (generation == _generation)
            {
                _record.Dirty = false;
                _record.UpdatedAt = updatedAt;
                await SaveRecordAsync();
                Status = "Synced";
            }
            else
            {
                Status = "Syncing…";
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            Status = ex is HttpRequestException or TaskCanceledException
                ? "Offline — saved on this device"
                : "Sync problem — saved on this device";
        }
    }

    private async Task<SyncRecord?> ReadRecordAsync()
    {
        try
        {
            var json = await _js.InvokeAsync<string>("bibleReaderStorage.get", StorageKey);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var code = root.TryGetProperty("code", out var codeElement) ? codeElement.GetString() : null;
            if (!SyncCode.IsValid(code))
            {
                return null;
            }

            DateTimeOffset? updatedAt = null;
            if (root.TryGetProperty("updatedAt", out var updatedElement) && updatedElement.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(updatedElement.GetString(), out var parsed))
            {
                updatedAt = parsed;
            }

            var dirty = root.TryGetProperty("dirty", out var dirtyElement) && dirtyElement.ValueKind == JsonValueKind.True;
            return new SyncRecord { Code = code!.Trim(), UpdatedAt = updatedAt, Dirty = dirty };
        }
        catch (Exception ex) when (ex is JSException or JsonException)
        {
            return null;
        }
    }

    private async Task SaveRecordAsync()
    {
        if (_record is null)
        {
            return;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("code", _record.Code);
            if (_record.UpdatedAt is DateTimeOffset updatedAt)
            {
                writer.WriteString("updatedAt", updatedAt.ToString("O"));
            }
            else
            {
                writer.WriteNull("updatedAt");
            }

            writer.WriteBoolean("dirty", _record.Dirty);
            writer.WriteEndObject();
        }

        var json = Encoding.UTF8.GetString(stream.ToArray());
        await _js.InvokeVoidAsync("bibleReaderStorage.set", StorageKey, json);
    }

    private sealed class SyncRecord
    {
        public required string Code { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public bool Dirty { get; set; }
    }
}
