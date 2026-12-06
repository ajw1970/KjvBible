using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace BibleReader.Web.Services;

public sealed class SyncClient
{
    private readonly HttpClient _http;
    private readonly string _root;

    public SyncClient(HttpClient http, IConfiguration configuration)
    {
        _http = http;
        var configured = configuration["SyncApiBase"];
        _root = string.IsNullOrWhiteSpace(configured) ? "" : configured.TrimEnd('/');
    }

    public async Task<RemoteSync?> GetAsync(string code)
    {
        using var response = await SendAsync(HttpMethod.Get, code, null);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(ReadError(body) ?? "Sync could not be read.");
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var updatedAt = root.GetProperty("updatedAt").GetDateTimeOffset();
        var state = root.GetProperty("state").GetRawText();
        return new RemoteSync(state, updatedAt);
    }

    public async Task<DateTimeOffset> PutAsync(string code, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await SendAsync(HttpMethod.Put, code, content);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(ReadError(body) ?? "Sync could not be saved.");
        }

        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("updatedAt").GetDateTimeOffset();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string code, HttpContent? content)
    {
        var path = "api/sync/" + Uri.EscapeDataString(code);
        var uri = string.IsNullOrEmpty(_root) ? new Uri(path, UriKind.Relative) : new Uri(_root + "/" + path);
        using var request = new HttpRequestMessage(method, uri) { Content = content };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        return await _http.SendAsync(request, timeout.Token);
    }

    private static string? ReadError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
            {
                var message = error.GetString();
                return string.IsNullOrWhiteSpace(message) ? null : message;
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }
}

public sealed record RemoteSync(string StateJson, DateTimeOffset UpdatedAt);
