using System.Text;
using System.Text.Json;

namespace BibleReader.Core;

internal static class ReadingPlanJson
{
    public static string Export(ReadingPlan plan)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", 2);
            writer.WriteString("currentBookmarkId", plan.CurrentBookmarkId);
            writer.WritePropertyName("bookmarks");
            writer.WriteStartArray();
            foreach (var bookmark in plan.Bookmarks)
            {
                writer.WriteStartObject();
                writer.WriteString("id", bookmark.Id);
                writer.WriteString("name", bookmark.Name);
                writer.WriteString("startBook", bookmark.StartBook);
                writer.WriteString("endBook", bookmark.EndBook);
                writer.WriteString("currentBook", bookmark.CurrentBook);
                writer.WriteNumber("currentChapter", bookmark.CurrentChapter);
                if (bookmark.ExcludedBooks.Count > 0)
                {
                    writer.WritePropertyName("excludedBooks");
                    writer.WriteStartArray();
                    foreach (var book in bookmark.ExcludedBooks)
                    {
                        writer.WriteStringValue(book);
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static ReadingPlan Parse(string json, Func<string> newId)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ReadingPlanException("The file is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json.Trim().TrimStart('\uFEFF'));
        }
        catch (JsonException)
        {
            throw new ReadingPlanException("This file is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ReadingPlanException("A reading plan file must be a JSON object.");
            }

            var version = ReadVersion(root);
            if (version is > 2)
            {
                throw new ReadingPlanException(
                    $"This file uses reading-plan version {version}. This app reads version 2 and the original bookmarks file.");
            }

            if (LooksLegacy(root))
            {
                return ParseLegacy(root, newId);
            }

            if (version is < 2)
            {
                throw new ReadingPlanException(
                    $"This file uses reading-plan version {version}. This app reads version 2 and the original bookmarks file.");
            }

            return ParseVersion2(root, newId);
        }
    }

    private static bool LooksLegacy(JsonElement root)
    {
        if (!TryGet(root, "bookmarks", out var list))
        {
            return TryGet(root, "currentName", out _);
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            throw new ReadingPlanException("Bookmarks must be a list.");
        }

        if (list.GetArrayLength() == 0)
        {
            if (TryGet(root, "currentBookmarkId", out _) || ReadVersion(root) == 2)
            {
                return false;
            }

            return TryGet(root, "currentName", out _);
        }

        var first = list[0];
        if (first.ValueKind != JsonValueKind.Object)
        {
            throw new ReadingPlanException("Each bookmark must be an object.");
        }

        if (Has(first, "startBook") || Has(first, "currentBook"))
        {
            return false;
        }

        if (Has(first, "position"))
        {
            return true;
        }

        throw new ReadingPlanException("Each bookmark needs a position, or a start book and a current chapter.");
    }

    private static ReadingPlan ParseLegacy(JsonElement root, Func<string> newId)
    {
        if (!TryGet(root, "currentName", out var currentNameElement) || currentNameElement.ValueKind != JsonValueKind.String)
        {
            throw new ReadingPlanException("The original bookmarks file needs a CurrentName.");
        }

        var currentName = currentNameElement.GetString()?.Trim();
        if (string.IsNullOrEmpty(currentName))
        {
            throw new ReadingPlanException("The original bookmarks file needs a CurrentName.");
        }

        if (!TryGet(root, "bookmarks", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            throw new ReadingPlanException("The original bookmarks file needs a BookMarks list.");
        }

        var bookmarks = new List<Bookmark>();
        var index = 0;
        foreach (var item in list.EnumerateArray())
        {
            index++;
            if (item.ValueKind != JsonValueKind.Object)
            {
                throw new ReadingPlanException($"Bookmark {index} is not an object.");
            }

            var name = ReadString(item, "name");
            var position = ReadString(item, "position");
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ReadingPlanException($"Bookmark {index} needs a name.");
            }

            if (string.IsNullOrWhiteSpace(position))
            {
                throw new ReadingPlanException($"Bookmark {index} needs a position.");
            }

            var (first, second) = ReferenceText.ParseRange(name, index);
            var (book, chapter) = ReferenceText.ParsePosition(position, index);
            bookmarks.Add(new Bookmark
            {
                Id = newId(),
                Name = name.Trim(),
                StartBook = first,
                EndBook = second ?? first,
                CurrentBook = book,
                CurrentChapter = chapter
            });
        }

        var current = bookmarks.FirstOrDefault(bookmark =>
            string.Equals(bookmark.Name, currentName, StringComparison.OrdinalIgnoreCase));
        if (current is null)
        {
            throw new ReadingPlanException($"CurrentName \"{currentName}\" does not match a bookmark name.");
        }

        return new ReadingPlan
        {
            CurrentBookmarkId = current.Id,
            Bookmarks = bookmarks
        };
    }

    private static ReadingPlan ParseVersion2(JsonElement root, Func<string> newId)
    {
        if (!TryGet(root, "bookmarks", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            throw new ReadingPlanException("This file needs a bookmarks list.");
        }

        var bookmarks = new List<Bookmark>();
        var index = 0;
        foreach (var item in list.EnumerateArray())
        {
            index++;
            bookmarks.Add(ReadVersion2Bookmark(item, index, newId));
        }

        var currentId = "";
        if (!TryGet(root, "currentBookmarkId", out var currentElement) || currentElement.ValueKind == JsonValueKind.Null)
        {
            currentId = bookmarks.Count == 0 ? "" : bookmarks[0].Id;
        }
        else if (currentElement.ValueKind != JsonValueKind.String)
        {
            throw new ReadingPlanException("currentBookmarkId must be text.");
        }
        else
        {
            currentId = currentElement.GetString()?.Trim() ?? "";
            if (bookmarks.Count == 0)
            {
                if (currentId.Length > 0)
                {
                    throw new ReadingPlanException("An empty plan cannot name a current bookmark.");
                }
            }
            else if (bookmarks.All(bookmark => bookmark.Id != currentId))
            {
                throw new ReadingPlanException("currentBookmarkId does not match a bookmark id.");
            }
        }

        return new ReadingPlan
        {
            CurrentBookmarkId = currentId,
            Bookmarks = bookmarks
        };
    }

    private static Bookmark ReadVersion2Bookmark(JsonElement item, int index, Func<string> newId)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            throw new ReadingPlanException($"Bookmark {index} is not an object.");
        }

        var id = ReadString(item, "id");
        if (string.IsNullOrWhiteSpace(id))
        {
            id = newId();
        }

        var name = ReadString(item, "name");
        var start = ReadString(item, "startBook");
        var end = ReadString(item, "endBook");
        var current = ReadString(item, "currentBook");
        if (string.IsNullOrWhiteSpace(name) ||
            string.IsNullOrWhiteSpace(start) ||
            string.IsNullOrWhiteSpace(end) ||
            string.IsNullOrWhiteSpace(current))
        {
            throw new ReadingPlanException(
                $"Bookmark {index} needs a name, a start book, an end book, and a current book.");
        }

        if (!TryGet(item, "currentChapter", out var chapterElement) ||
            chapterElement.ValueKind != JsonValueKind.Number ||
            !chapterElement.TryGetInt32(out var chapter))
        {
            throw new ReadingPlanException($"Bookmark {index} needs a current chapter number.");
        }

        return new Bookmark
        {
            Id = id.Trim(),
            Name = name.Trim(),
            StartBook = start.Trim(),
            EndBook = end.Trim(),
            CurrentBook = current.Trim(),
            CurrentChapter = chapter,
            ExcludedBooks = ReadExcluded(item, index)
        };
    }

    private static IReadOnlyList<string> ReadExcluded(JsonElement item, int index)
    {
        if (!TryGet(item, "excludedBooks", out var list) || list.ValueKind == JsonValueKind.Null)
        {
            return Array.Empty<string>();
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            throw new ReadingPlanException($"Bookmark {index} lists skipped books in the wrong shape.");
        }

        var names = new List<string>();
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(entry.GetString()))
            {
                throw new ReadingPlanException($"Bookmark {index} has a skipped book that is not a name.");
            }

            names.Add(entry.GetString()!.Trim());
        }

        return names;
    }

    private static int? ReadVersion(JsonElement root)
    {
        if (!TryGet(root, "version", out var version))
        {
            return null;
        }

        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number))
        {
            throw new ReadingPlanException("The version in this file is not a whole number.");
        }

        return number;
    }

    private static string? ReadString(JsonElement item, string name)
    {
        if (!TryGet(item, name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static bool Has(JsonElement item, string name) => TryGet(item, name, out _);

    private static bool TryGet(JsonElement item, string name, out JsonElement value)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            value = default;
            return false;
        }

        foreach (var property in item.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
