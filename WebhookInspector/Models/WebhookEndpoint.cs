namespace WebhookInspector.Models;

public class WebhookEndpoint
{
  public string Id { get; set; } = default!;
  public string? Name { get; set; }
  public DateTime CreatedAt { get; set; }
  public bool IsPinned { get; set; }
  public List<CapturedEvent> Events { get; set; } = new();
}