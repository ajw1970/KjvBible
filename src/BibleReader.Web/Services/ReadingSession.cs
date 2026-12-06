using BibleReader.Core;
using Microsoft.JSInterop;

namespace BibleReader.Web.Services;

public sealed class ReadingSession
{
    private readonly LocalReadingPlanStore _store;
    private readonly ReadingPlanService _plans;
    private readonly BookmarkShare _share;
    private readonly DeviceSync _sync;
    private readonly DotNetObjectReference<ReadingSession> _self;
    private bool _loadStarted;

    public ReadingSession(LocalReadingPlanStore store, ReadingPlanService plans, BookmarkShare share, DeviceSync sync)
    {
        _store = store;
        _plans = plans;
        _share = share;
        _sync = sync;
        _self = DotNetObjectReference.Create(this);
    }

    public ReadingPlan? Plan { get; private set; }

    public bool IsReady { get; private set; }

    public string? LoadError { get; private set; }

    public ShareLink? Incoming { get; private set; }

    public event Action? Changed;

    public async Task EnsureLoadedAsync()
    {
        if (_loadStarted)
        {
            return;
        }

        _loadStarted = true;
        try
        {
            var fragment = await _store.GetFragmentAsync();
            if (BookmarkShare.IsShareFragment(fragment))
            {
                Incoming = _share.Decode(fragment);
            }

            var stored = await _store.ReadAsync();
            if (stored is null)
            {
                if (Incoming is null)
                {
                    Plan = _plans.CreateDefault();
                    await _store.WriteAsync(Plan);
                }
                else
                {
                    Plan = null;
                }
            }
            else
            {
                var migrated = _plans.RenameUntouchedDefaults(stored);
                Plan = migrated;
                if (!ReferenceEquals(migrated, stored))
                {
                    await _store.WriteAsync(migrated);
                }
            }
        }
        catch (Exception ex) when (ex is ReadingPlanException or JSException)
        {
            Plan = null;
            LoadError = ex.Message;
        }

        IsReady = true;
        Changed?.Invoke();
        try
        {
            await _store.WatchFragmentAsync(_self);
        }
        catch (JSException)
        {
            // A fresh visit still reads the fragment above. Only later hash edits need the listener.
        }

        try
        {
            await _sync.StartAsync(() => Plan, ApplyRemote, Incoming is not null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or JSException)
        {
            // Local bookmarks stay usable when sync cannot start.
        }
    }

    public void ApplyRemote(ReadingPlan plan)
    {
        Plan = plan;
        LoadError = null;
        Changed?.Invoke();
    }

    [JSInvokable]
    public void OnHashChanged(string hash)
    {
        if (!BookmarkShare.IsShareFragment(hash))
        {
            return;
        }

        Incoming = _share.Decode(hash);
        Changed?.Invoke();
    }

    public async Task MutateAsync(Func<ReadingPlan, ReadingPlan> change)
    {
        if (Plan is null)
        {
            throw new InvalidOperationException("No reading plan is loaded.");
        }

        var updated = change(Plan);
        await CommitLocalAsync(updated);
    }

    public async Task ReplaceAsync(ReadingPlan plan)
    {
        await CommitLocalAsync(plan);
        IsReady = true;
    }

    public async Task UseSharedAsync(bool append)
    {
        if (Incoming is not { IsValid: true } incoming)
        {
            return;
        }

        var updated = append && Plan is { Bookmarks.Count: > 0 }
            ? _share.Append(Plan, incoming.Bookmarks)
            : _share.CreatePlan(incoming.Bookmarks);
        await CommitLocalAsync(updated);
        Incoming = null;
        IsReady = true;
        await ClearFragmentQuietlyAsync();
        Changed?.Invoke();
    }

    public async Task DismissShareAsync()
    {
        if (Plan is null)
        {
            await CommitLocalAsync(_plans.CreateDefault());
        }

        Incoming = null;
        LoadError = null;
        await ClearFragmentQuietlyAsync();
        Changed?.Invoke();
    }

    private async Task CommitLocalAsync(ReadingPlan plan)
    {
        await _store.WriteAsync(plan);
        Plan = plan;
        LoadError = null;
        Changed?.Invoke();
        _sync.NoteLocalChange();
    }

    private async Task ClearFragmentQuietlyAsync()
    {
        try
        {
            await _store.ClearFragmentAsync();
        }
        catch (JSException)
        {
            // The choice is already saved. A leftover hash only redisplays the offer.
        }
    }
}
