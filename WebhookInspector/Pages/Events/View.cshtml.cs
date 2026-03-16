using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Text.Json;
using WebhookInspector.Models;
using WebhookInspector.Services;

namespace WebhookInspector.Pages.Events;

public class ViewModel : PageModel
{
  private readonly EventService _eventService;

  public ViewModel(EventService eventService)
  {
    _eventService = eventService;
  }

  [FromRoute]
  public string EventId { get; set; } = default!;

  public CapturedEvent? Event { get; private set; }

  public string HeadersPretty { get; private set; } = "";
  public string BodyPretty { get; private set; } = "";

  public string DefaultTargetUrl => $"{Request.Scheme}://{Request.Host}/health";

  public ReplayOutcome? ReplayResult { get; private set; }

  [BindProperty]
  public string TargetUrl { get; set; } = "";

  public async Task OnGet()
  {
    await LoadEvent();
    if (string.IsNullOrWhiteSpace(TargetUrl))
    {
      TargetUrl = DefaultTargetUrl;
    }
  }

  public async Task<IActionResult> OnPost()
  {
    TargetUrl = (TargetUrl ?? "").Trim();
    await LoadEvent();
    if (Event is null) return Page();

    try
    {
      var outcome = await _eventService.ReplayToUrlAsync(
        eventId: EventId,
        targetUrl: TargetUrl,
        ct: HttpContext.RequestAborted
      );

      ReplayResult = new ReplayOutcome
      {
        StatusCode = outcome.StatusCode,
        ResponseBody = outcome.ResponseBody
      };
    }
    catch (ArgumentException ex)
    {
      ReplayResult = new ReplayOutcome
      {
        StatusCode = 0,
        ResponseBody = ex.Message
      };
    }
    catch (OperationCanceledException)
    {
      ReplayResult = new ReplayOutcome
      {
        StatusCode = 0,
        ResponseBody = "Replay cancelled or timed out."
      };
    }
    catch (Exception ex)
    {
      ReplayResult = new ReplayOutcome
      {
        StatusCode = 0,
        ResponseBody = ex.Message
      };
    }

    return Page();
  }

  public async Task<IActionResult> OnPostDelete()
  {
    var ev = await _eventService.GetByIdAsync(EventId);
    if (ev is null) return NotFound();

    var endpointId = ev.EndpointId;
    await _eventService.DeleteAsync(EventId);

    return Redirect($"/endpoints/{endpointId}");
  }

  public async Task<IActionResult> OnPostTogglePin(bool pinned, bool force)
  {
    var ok = await _eventService.ToggleEventPinAsync(
      eventId: EventId,
      pinned: pinned,
      force: force,
      ct: HttpContext.RequestAborted
    );

    if (!ok)
    {
      return NotFound();
    }

    return RedirectToPage(new { eventId = EventId });
  }

  private async Task LoadEvent()
  {
    Event = await _eventService.GetByIdAsync(EventId);

    if (Event is null) return;

    HeadersPretty = PrettyJson(Event.HeadersJson);
    BodyPretty = PrettyJson(Event.Body);
  }

  private static string PrettyJson(string json)
  {
    try
    {
      var obj = JsonSerializer.Deserialize<object>(json);
      return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
    }
    catch
    {
      return json;
    }
  }
}