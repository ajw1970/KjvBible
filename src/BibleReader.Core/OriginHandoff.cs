using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BibleReader.Core;

public enum HandoffChoice
{
    ImportSilently,
    Ask
}

public sealed record HandoffItem(string Key, string Value);

public sealed class HandoffBundle
{
    public int Version { get; init; } = OriginHandoff.Version;

    public string Path { get; init; } = "/";

    public string Query { get; init; } = "";

    public string Hash { get; init; } = "";

    public IReadOnlyList<HandoffItem> Items { get; init; } = Array.Empty<HandoffItem>();

    public string ContinueUrl => OriginHandoff.Combine(Path, Query, Hash);
}

public static class OriginHandoff
{
    public const int Version = 1;
    public const string OldHost = "ambitious-field-0fe75c710.6.azurestaticapps.net";
    public const string WwwHost = "www.biblebookmarks.app";
    public const string CanonicalOrigin = "https://biblebookmarks.app";
    public const string StoragePrefix = "bible-reader.";
    public const string MigratedFlagKey = "bible-reader.migrated.v1";
    public const string PlanKey = "bible-reader.plan.v2";
    public const string SyncKey = "bible-reader.sync.v1";
    public const string PendingKey = "bible-reader.handoff.v1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static bool ShouldLeaveHost(string? host)
    {
        var name = NormalizeHost(host);
        return name == OldHost || name == WwwHost;
    }

    public static bool IsCarryKey(string? key) =>
        !string.IsNullOrEmpty(key)
        && key.StartsWith(StoragePrefix, StringComparison.Ordinal)
        && !string.Equals(key, MigratedFlagKey, StringComparison.Ordinal)
        && !string.Equals(key, PendingKey, StringComparison.Ordinal);

    public static IReadOnlyList<HandoffItem> Collect(IEnumerable<KeyValuePair<string, string?>> entries)
    {
        var items = new List<HandoffItem>();
        foreach (var entry in entries)
        {
            if (!IsCarryKey(entry.Key) || string.IsNullOrEmpty(entry.Value))
            {
                continue;
            }

            items.Add(new HandoffItem(entry.Key, entry.Value));
        }

        return items;
    }

    public static string Encode(HandoffBundle bundle)
    {
        var payload = new WireBundle
        {
            V = Version,
            Path = SafePath(bundle.Path),
            Query = SafeQuery(bundle.Query),
            Hash = SafeHash(bundle.Hash),
            Items = bundle.Items
                .Where(item => IsCarryKey(item.Key) && !string.IsNullOrEmpty(item.Value))
                .Select(item => new WireItem { K = item.Key, V = item.Value })
                .ToList()
        };
        var json = JsonSerializer.Serialize(payload, Json);
        return ToBase64Url(Encoding.UTF8.GetBytes(json));
    }

    public static HandoffBundle Decode(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded))
        {
            throw new ReadingPlanException("This move link is empty.");
        }

        var text = encoded.Trim();
        if (text.StartsWith('#'))
        {
            text = text[1..];
        }

        byte[] bytes;
        try
        {
            bytes = FromBase64Url(text);
        }
        catch (FormatException)
        {
            throw new ReadingPlanException("This move link is damaged and could not be read.");
        }

        WireBundle? payload;
        try
        {
            payload = JsonSerializer.Deserialize<WireBundle>(Encoding.UTF8.GetString(bytes), Json);
        }
        catch (JsonException)
        {
            throw new ReadingPlanException("This move link is damaged and could not be read.");
        }

        if (payload is null || payload.V != Version)
        {
            throw new ReadingPlanException("This move link uses a format this app cannot read.");
        }

        var items = new List<HandoffItem>();
        foreach (var item in payload.Items ?? new List<WireItem>())
        {
            if (item.K is null || item.V is null || !IsCarryKey(item.K) || item.V.Length == 0)
            {
                continue;
            }

            items.Add(new HandoffItem(item.K, item.V));
        }

        return new HandoffBundle
        {
            Version = Version,
            Path = SafePath(payload.Path),
            Query = SafeQuery(payload.Query),
            Hash = SafeHash(payload.Hash),
            Items = items
        };
    }

    public static string RedirectUrl(bool hasItems, string encoded, string path, string query, string hash)
    {
        if (!hasItems)
        {
            return CanonicalOrigin + Combine(path, query, hash);
        }

        return CanonicalOrigin + "/migrate#" + encoded;
    }

    public static HandoffChoice Decide(string? existingPlanJson, string? existingSyncJson, ReadingPlanService plans)
    {
        if (HasSyncCode(existingSyncJson))
        {
            return HandoffChoice.Ask;
        }

        if (string.IsNullOrWhiteSpace(existingPlanJson))
        {
            return HandoffChoice.ImportSilently;
        }

        try
        {
            var plan = plans.Import(existingPlanJson);
            return IsQuietExistingPlan(plan) ? HandoffChoice.ImportSilently : HandoffChoice.Ask;
        }
        catch (ReadingPlanException)
        {
            return HandoffChoice.Ask;
        }
    }

    public static bool HasSyncCode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!property.Name.Equals("code", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return property.Value.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(property.Value.GetString());
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    public static bool IsQuietExistingPlan(ReadingPlan plan)
    {
        if (plan.Bookmarks.Count != 1)
        {
            return false;
        }

        var bookmark = plan.Bookmarks[0];
        return bookmark.Id == plan.CurrentBookmarkId
            && bookmark.StartBook == "Genesis"
            && bookmark.EndBook == "Revelation"
            && bookmark.CurrentBook == "Genesis"
            && bookmark.CurrentChapter == 1
            && bookmark.ExcludedBooks.Count == 0
            && (bookmark.Name == ReadingPlanService.DefaultBookmarkName
                || bookmark.Name == ReadingPlanService.PreviousDefaultBookmarkName);
    }

    public static string Combine(string? path, string? query, string? hash) =>
        SafePath(path) + SafeQuery(query) + SafeHash(hash);

    public static string SafePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        var value = path.Trim();
        if (!value.StartsWith('/') || value.StartsWith("//", StringComparison.Ordinal) || value.Contains('\\', StringComparison.Ordinal)
            || value.Contains("://", StringComparison.Ordinal) || value.Contains('#', StringComparison.Ordinal)
            || value.Contains('?', StringComparison.Ordinal))
        {
            return "/";
        }

        return value;
    }

    public static string SafeQuery(string? query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return "";
        }

        var value = query.Trim();
        if (!value.StartsWith('?') || value.Contains('#', StringComparison.Ordinal) || value.Contains('\\', StringComparison.Ordinal)
            || value.Contains("://", StringComparison.Ordinal))
        {
            return "";
        }

        return value;
    }

    public static string SafeHash(string? hash)
    {
        if (string.IsNullOrEmpty(hash))
        {
            return "";
        }

        var value = hash.Trim();
        if (!value.StartsWith('#') || value.Contains('\\', StringComparison.Ordinal))
        {
            return "";
        }

        return value;
    }

    private static string NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return "";
        }

        var name = host.Trim().TrimEnd('.').ToLowerInvariant();
        var colon = name.LastIndexOf(':');
        if (colon > 0 && name.IndexOf(']') < 0)
        {
            name = name[..colon];
        }

        return name;
    }

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        var incoming = text.Replace('-', '+').Replace('_', '/');
        var pad = (4 - (incoming.Length % 4)) % 4;
        return Convert.FromBase64String(incoming + new string('=', pad));
    }

    private sealed class WireBundle
    {
        public int V { get; set; }

        public string? Path { get; set; }

        public string? Query { get; set; }

        public string? Hash { get; set; }

        public List<WireItem>? Items { get; set; }
    }

    private sealed class WireItem
    {
        public string? K { get; set; }

        public string? V { get; set; }
    }
}
