using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Text;
using WebhookInspector.Data;
using WebhookInspector.Models;
using WebhookInspector.Hubs;

namespace WebhookInspector.Services;

public class EventService
{
  private readonly AppDbContext _db;
  private readonly IHubContext<WebhookHub> _hub;
  private readonly IHttpClientFactory _httpClientFactory;

  public EventService(AppDbContext db, IHubContext<WebhookHub> hub, IHttpClientFactory httpClientFactory)
  {
    _db = db;
    _hub = hub;
    _httpClientFactory = httpClientFactory;
  }

  public async Task<IResult> CaptureAsync(HttpContext http, string endpointId)
  {
    var endpointExists = await _db.Endpoints.AnyAsync(e => e.Id == endpointId);
    if (!endpointExists)
    {
      return Results.NotFound(new { error = "Unknown endpoint id." });
    }

    string body = "";
    if (http.Request.Body is not null)
    {
      using var reader = new StreamReader(http.Request.Body);
      body = await reader.ReadToEndAsync();
    }

    var headers = http.Request.Headers.ToDictionary(
      h => h.Key,
      h => h.Value.ToArray(),
      StringComparer.OrdinalIgnoreCase
    );
    var headersJson = JsonSerializer.Serialize(headers);

    var evt = new CapturedEvent
    {
      Id = Guid.NewGuid().ToString("N")[..10],
      EndpointId = endpointId,
      ReceivedAtUtc = DateTime.UtcNow,
      Method = http.Request.Method,
      Path = http.Request.Path.ToString(),
      QueryString = http.Request.QueryString.ToString(),
      HeadersJson = headersJson,
      Body = body
    };

    _db.Events.Add(evt);
    await _db.SaveChangesAsync();

    await _hub.Clients.Group(WebhookHub.GroupName(endpointId))
      .SendAsync("eventAdded");

    return Results.Accepted(null, new { message = "Captured", eventId = evt.Id });
  }

  public async Task<List<CapturedEvent>> GetLatestForEndpointAsync(string endpointId, int take)
  {
    return await _db.Events
      .Where(e => e.EndpointId == endpointId)
      .OrderByDescending(e => e.ReceivedAtUtc)
      .Take(take)
      .ToListAsync();
  }

  public async Task<int> CountForEndpointAsync(string endpointId)
  {
    return await _db.Events
      .CountAsync(e => e.EndpointId == endpointId);
  }

  public async Task<int> CountPinnedForEndpointAsync(string endpointId, CancellationToken ct = default)
  {
    return await _db.Events.CountAsync(e => e.EndpointId == endpointId && e.IsPinned, ct);
  }

  public async Task<CapturedEvent?> GetByIdAsync(string eventId)
  {
    return await _db.Events
      .Include(e => e.Endpoint)
      .FirstOrDefaultAsync(e => e.Id == eventId);
  }

  public async Task<List<EventSummary>?> GetEventSummariesAsync(string endpointId, int take)
  {
    var exists = await _db.Endpoints.AnyAsync(e => e.Id == endpointId);
    if (!exists)
    {
      return null;
    }

    return await _db.Events
      .AsNoTracking()
      .Where(e => e.EndpointId == endpointId)
      .OrderByDescending(e => e.ReceivedAtUtc)
      .Take(take)
      .Select(e => new EventSummary(
        e.Id,
        e.ReceivedAtUtc,
        e.Method,
        e.Path,
        e.QueryString,
        e.Body == null ? 0 : e.Body.Length
      ))
      .ToListAsync();
  }

  public async Task<ReplayOutcome> ReplayToUrlAsync(
    string eventId,
    string targetUrl,
    CancellationToken ct
  )
  {
    var evt = await _db.Events
      .AsNoTracking()
      .FirstOrDefaultAsync(e => e.Id == eventId, ct);

    if (evt is null)
    {
      throw new KeyNotFoundException("Unknown event id.");
    }

    if (string.IsNullOrWhiteSpace(targetUrl) ||
      !Uri.TryCreate(targetUrl, UriKind.Absolute, out var targetUri))
    {
      throw new ArgumentException("Invalid targetUrl.");
    }

    var client = _httpClientFactory.CreateClient();
    var outbound = new HttpRequestMessage(new HttpMethod(evt.Method), targetUri);

    var headers = JsonSerializer.Deserialize<Dictionary<string, string[]>>(evt.HeadersJson)
      ?? new Dictionary<string, string[]>();

    if (!string.IsNullOrEmpty(evt.Body) && evt.Method is "POST" or "PUT" or "PATCH")
    {
      var mediaType = "application/json";
      if (headers.TryGetValue("Content-Type", out var ctValues) && ctValues.Length > 0)
      {
        var raw = ctValues[0] ?? "";
        var semicolon = raw.IndexOf(';');
        var parsed = semicolon >= 0 ? raw[..semicolon].Trim() : raw.Trim();
        if (!string.IsNullOrEmpty(parsed)) mediaType = parsed;
      }
      outbound.Content = new StringContent(evt.Body, Encoding.UTF8, mediaType);
    }

    foreach (var kvp in headers)
    {
      var key = kvp.Key;
      var values = kvp.Value ?? Array.Empty<string>();

      if (key.Equals("Host", StringComparison.OrdinalIgnoreCase)) continue;
      if (key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) continue;
      if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) continue;

      var filtered = values.Where(v => v is not null).ToArray();

      if (!outbound.Headers.TryAddWithoutValidation(key, filtered))
      {
        outbound.Content?.Headers.TryAddWithoutValidation(key, filtered);
      }
    }

    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    cts.CancelAfter(TimeSpan.FromSeconds(10));

    var response = await client.SendAsync(outbound, cts.Token);
    var responseBody = await response.Content.ReadAsStringAsync(cts.Token);

    const int maxLen = 4000;
    if (responseBody.Length > maxLen)
    {
      responseBody = responseBody[..maxLen] + "...(truncated)";
    }

    return new ReplayOutcome { StatusCode = (int)response.StatusCode, ResponseBody = responseBody };
  }

  public async Task<IResult> ReplayAsync(string eventId, ReplayRequest req)
  {
    try
    {
      var outcome = await ReplayToUrlAsync(
        eventId,
        req.TargetUrl,
        CancellationToken.None
      );

      return Results.Ok(new
      {
        replayedEventId = eventId,
        targetUrl = req.TargetUrl,
        statusCode = outcome.StatusCode,
        responseBody = outcome.ResponseBody
      });
    }
    catch (KeyNotFoundException)
    {
      return Results.NotFound(new { error = "Unknown event id." });
    }
    catch (ArgumentException ex)
    {
      return Results.BadRequest(new { error = ex.Message });
    }
    catch (OperationCanceledException)
    {
      return Results.Problem(
        title: "Replay timed out",
        detail: "The target did not respond within 10 seconds.",
        statusCode: 504);
    }
    catch (Exception ex)
    {
      return Results.Problem(
        title: "Replay failed",
        detail: ex.Message,
        statusCode: 502);
    }
  }

  public async Task<bool> ToggleEventPinAsync(string eventId, bool pinned, bool force, CancellationToken ct)
  {
    var ev = await _db.Events
      .Include(e => e.Endpoint)
      .FirstOrDefaultAsync(e => e.Id == eventId, ct);

    if (ev is null)
    {
      return false;
    }

    if (ev.IsPinned == pinned)
    {
      return true;
    }

    if (ev.IsPinned)
    {
      ev.IsPinned = false;
    }
    else
    {
      if (!ev.Endpoint.IsPinned && force)
      {
        ev.IsPinned = true;
        ev.Endpoint.IsPinned = true;
      }
      if (ev.Endpoint.IsPinned)
      {
        ev.IsPinned = true;
      }
      if (!ev.Endpoint.IsPinned && !force)
      {
        return false;
      }
    }

    await _db.SaveChangesAsync(ct);
    return true;
  }

  public async Task DeleteAsync(string eventId)
  {
    var ev = await _db.Events.FindAsync(eventId);
    if (ev == null) return;

    _db.Events.Remove(ev);
    await _db.SaveChangesAsync();
  }
}