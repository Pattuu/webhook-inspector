using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WebhookInspector.Models;
using WebhookInspector.Services;

namespace WebhookInspector.Pages.Endpoints;

public class ViewModel : PageModel
{
  private readonly EndpointService _endpointService;
  private readonly EventService _eventService;

  public ViewModel(EndpointService endpointService, EventService eventService)
  {
    _endpointService = endpointService;
    _eventService = eventService;
  }

  [FromRoute]
  public string Id { get; set; } = default!;

  public string? Name { get; private set; }
  public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Id : $"{Name} ({Id})";

  public string EndpointId => Id;

  public string HookUrl { get; private set; } = "";
  public int Limit { get; private set; } = 50;

  public bool IsPinned { get; private set; }
  public int PinnedEventCount { get; private set; }

  public int EventCount { get; private set; }
  public List<CapturedEvent> Events { get; private set; } = new();

  [TempData]
  public string? Flash { get; set; }

  public async Task<IActionResult> OnGet(int? limit, int? partial)
  {
    var endpoint = await _endpointService.GetByIdAsync(Id);

    if (endpoint is null)
    {
      return NotFound();
    }

    Name = endpoint.Name;
    IsPinned = endpoint.IsPinned;

    Limit = Math.Clamp(limit ?? 50, 1, 200);

    HookUrl = $"{Request.Scheme}://{Request.Host}/hook/{Id}";

    EventCount = await _eventService.CountForEndpointAsync(Id);
    PinnedEventCount = await _eventService.CountPinnedForEndpointAsync(Id, HttpContext.RequestAborted);

    Events = await _eventService.GetLatestForEndpointAsync(Id, Limit);

    if (partial == 1)
    {
      return Partial("_EventTable", this);
    }

    return Page();
  }

  public async Task<IActionResult> OnPostDelete()
  {
    await _endpointService.DeleteAsync(Id);
    return RedirectToPage("/Index");
  }

  public async Task<IActionResult> OnPostTogglePin(bool pinned, bool force = false)
  {
    var ok = await _endpointService.ToggleEndpointPinAsync(
      endpointId: Id,
      pinned: pinned,
      force: force,
      ct: HttpContext.RequestAborted
    );
    if (!ok)
    {
      return NotFound();
    }

    return RedirectToPage(new { id = Id });
  }
}