using System.Text;
using System.Text.Json;

namespace BibleReader.Sync;

public static class SyncPayload
{
    public const int MaxBytes = 64 * 1024;

    public static string? Validate(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return "The bookmark data is empty.";
        }

        if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
        {
            return "The bookmark data is too large.";
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return "The bookmark data must be a JSON object.";
            }
        }
        catch (JsonException)
        {
            return "The bookmark data is not valid JSON.";
        }

        return null;
    }
}
