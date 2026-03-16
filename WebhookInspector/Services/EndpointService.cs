using Microsoft.EntityFrameworkCore;
using WebhookInspector.Data;
using WebhookInspector.Models;

namespace WebhookInspector.Services;

public class EndpointService
{
  private readonly AppDbContext _db;

  public EndpointService(AppDbContext db)
  {
    _db = db;
  }

  public async Task<WebhookEndpoint?> GetByIdAsync(string id)
  {
    return await _db.Endpoints
    .AsNoTracking()
    .FirstOrDefaultAsync(e => e.Id == id);
  }

  public async Task<List<WebhookEndpoint>> GetLatestAsync(int take)
  {
    return await _db.Endpoints
      .OrderByDescending(e => e.CreatedAt)
      .Take(take)
      .ToListAsync();
  }

  public async Task<WebhookEndpoint> CreateAsync(string? name)
  {
    var id = Guid.NewGuid().ToString("N")[..8];

    var endpoint = new WebhookEndpoint
    {
      Id = id,
      Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
      CreatedAt = DateTime.UtcNow,
      IsPinned = false
    };

    _db.Endpoints.Add(endpoint);
    await _db.SaveChangesAsync();

    return endpoint;
  }

  public async Task DeleteAllAsync()
  {
    var events = await _db.Events.ToListAsync();
    _db.Events.RemoveRange(events);

    var endpoints = await _db.Endpoints.ToListAsync();
    _db.Endpoints.RemoveRange(endpoints);

    await _db.SaveChangesAsync();
  }

  public async Task DeleteAsync(string endpointId)
  {
    var endpoint = await _db.Endpoints
      .Include(e => e.Events)
      .FirstOrDefaultAsync(e => e.Id == endpointId);
    if (endpoint is null) return;

    _db.Endpoints.Remove(endpoint);
    await _db.SaveChangesAsync();
  }

  public async Task<bool> ToggleEndpointPinAsync(string endpointId, bool pinned, bool force, CancellationToken ct)
  {
    var endpoint = await _db.Endpoints
      .FirstOrDefaultAsync(e => e.Id == endpointId, ct);

    if (endpoint is null)
    {
      return false;
    }

    if (endpoint.IsPinned == pinned)
    {
      return true;
    }

    if (!force)
    {
      var hasPinnedEvents = await _db.Events
        .AnyAsync(e => e.EndpointId == endpointId && e.IsPinned, ct);

      if (hasPinnedEvents)
      {
        return false;
      }
      else
      {
        endpoint.IsPinned = !endpoint.IsPinned;
      }
    }

    if (force)
    {
      var pinnedEvents = await _db.Events
        .Where(e => e.EndpointId == endpointId && e.IsPinned)
        .ToListAsync(ct);

      foreach (var ev in pinnedEvents)
      {
        ev.IsPinned = false;
      }
      endpoint.IsPinned = false;
    }

    await _db.SaveChangesAsync(ct);
    return true;
  }
}