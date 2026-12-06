using BibleReader.Core;
using Microsoft.JSInterop;

namespace BibleReader.Web.Services;

public sealed class ReadingSession
{
    private readonly LocalReadingPlanStore _store;
    private readonly ReadingPlanService _plans;
    private bool _loadStarted;

    public ReadingSession(LocalReadingPlanStore store, ReadingPlanService plans)
    {
        _store = store;
        _plans = plans;
    }

    public ReadingPlan? Plan { get; private set; }

    public bool IsReady { get; private set; }

    public string? LoadError { get; private set; }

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
            var stored = await _store.ReadAsync();
            if (stored is null)
            {
                Plan = _plans.CreateDefault();
                await _store.WriteAsync(Plan);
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
    }

    public async Task MutateAsync(Func<ReadingPlan, ReadingPlan> change)
    {
        if (Plan is null)
        {
            throw new InvalidOperationException("No reading plan is loaded.");
        }

        var updated = change(Plan);
        await _store.WriteAsync(updated);
        Plan = updated;
        LoadError = null;
        Changed?.Invoke();
    }

    public async Task ReplaceAsync(ReadingPlan plan)
    {
        await _store.WriteAsync(plan);
        Plan = plan;
        LoadError = null;
        IsReady = true;
        Changed?.Invoke();
    }
}
