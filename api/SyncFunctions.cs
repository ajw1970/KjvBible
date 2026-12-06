using System.Text;
using System.Text.Json;
using Azure;
using Azure.Data.Tables;
using BibleReader.Sync;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace BibleReader.Api;

public sealed class SyncFunctions
{
    private readonly SyncTable _table;

    public SyncFunctions(SyncTable table)
    {
        _table = table;
    }

    [Function("GetSync")]
    public async Task<IActionResult> Get(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "sync/{code}")] HttpRequest request,
        string code)
    {
        var rejected = RejectCode(code);
        if (rejected is not null)
        {
            return rejected;
        }

        try
        {
            var row = await _table.GetAsync(code);
            if (row is null)
            {
                return new NotFoundResult();
            }

            return Json(new { updatedAt = row.Value.UpdatedAt, state = JsonDocument.Parse(row.Value.Payload).RootElement });
        }
        catch (InvalidOperationException ex)
        {
            return new ObjectResult(new { error = ex.Message }) { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }
        catch (RequestFailedException)
        {
            return new ObjectResult(new { error = "Sync storage could not be read." }) { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }
    }

    [Function("PutSync")]
    public async Task<IActionResult> Put(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "sync/{code}")] HttpRequest request,
        string code)
    {
        var rejected = RejectCode(code);
        if (rejected is not null)
        {
            return rejected;
        }

        string body;
        using (var reader = new StreamReader(request.Body, Encoding.UTF8))
        {
            body = await reader.ReadToEndAsync();
        }

        var error = SyncPayload.Validate(body);
        if (error is not null)
        {
            return new BadRequestObjectResult(new { error });
        }

        try
        {
            var updatedAt = await _table.PutAsync(code, body);
            return Json(new { updatedAt });
        }
        catch (InvalidOperationException ex)
        {
            return new ObjectResult(new { error = ex.Message }) { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }
        catch (RequestFailedException)
        {
            return new ObjectResult(new { error = "Sync storage could not be written." }) { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }
    }

    private static IActionResult? RejectCode(string code)
    {
        if (SyncCode.IsValid(code))
        {
            return null;
        }

        return new BadRequestObjectResult(new { error = "That sync code is not valid." });
    }

    private static ContentResult Json(object value)
    {
        return new ContentResult
        {
            Content = JsonSerializer.Serialize(value),
            ContentType = "application/json",
            StatusCode = StatusCodes.Status200OK
        };
    }
}
