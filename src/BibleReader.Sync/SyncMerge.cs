namespace BibleReader.Sync;

public enum SyncStep
{
    None,
    UseRemote,
    UploadLocal
}

public static class SyncMerge
{
    /// <summary>
    /// Last write wins by timestamp. A missing remote copy means this device should upload.
    /// A newer remote copy replaces the local one, including unsaved local edits.
    /// </summary>
    public static SyncStep Decide(DateTimeOffset? localUpdatedAt, bool localDirty, DateTimeOffset? remoteUpdatedAt)
    {
        if (remoteUpdatedAt is null)
        {
            return SyncStep.UploadLocal;
        }

        if (localUpdatedAt is null || remoteUpdatedAt > localUpdatedAt)
        {
            return SyncStep.UseRemote;
        }

        if (localDirty)
        {
            return SyncStep.UploadLocal;
        }

        return SyncStep.None;
    }
}
