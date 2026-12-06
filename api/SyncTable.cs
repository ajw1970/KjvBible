using Azure;
using Azure.Data.Tables;
using BibleReader.Sync;

namespace BibleReader.Api;

public sealed class SyncTable
{
    public const string TableName = "SyncBookmarks";
    public const string Partition = "sync";

    private readonly string? _connectionString;

    public SyncTable()
    {
        _connectionString = Environment.GetEnvironmentVariable("SYNC_STORAGE_CONNECTION_STRING");
    }

    public async Task<(string Payload, DateTimeOffset UpdatedAt)?> GetAsync(string code)
    {
        var client = Client();
        await client.CreateIfNotExistsAsync();
        try
        {
            var response = await client.GetEntityAsync<TableEntity>(Partition, SyncCode.Hash(code));
            var payload = response.Value.GetString("Payload");
            var updatedAt = response.Value.GetDateTimeOffset("UpdatedAt");
            if (string.IsNullOrWhiteSpace(payload) || updatedAt is null)
            {
                return null;
            }

            return (payload, updatedAt.Value);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    public async Task<DateTimeOffset> PutAsync(string code, string payload)
    {
        var client = Client();
        await client.CreateIfNotExistsAsync();
        var updatedAt = DateTimeOffset.UtcNow;
        var entity = new TableEntity(Partition, SyncCode.Hash(code))
        {
            ["Payload"] = payload,
            ["UpdatedAt"] = updatedAt
        };
        await client.UpsertEntityAsync(entity, TableUpdateMode.Replace);
        return updatedAt;
    }

    private TableClient Client()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            throw new InvalidOperationException("Sync storage is not configured.");
        }

        return new TableClient(_connectionString, TableName);
    }
}
