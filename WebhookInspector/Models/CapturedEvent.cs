namespace WebhookInspector.Models;

public class CapturedEvent
{
  public string Id { get; set; } = default!;
  public string EndpointId { get; set; } = default!;
  public WebhookEndpoint Endpoint { get; set; } = default!;
  public DateTime ReceivedAtUtc { get; set; }

  public string Method { get; set; } = default!;
  public string Path { get; set; } = default!;
  public string QueryString { get; set; } = default!;

  public string HeadersJson { get; set; } = default!;
  public string Body { get; set; } = default!;

  public bool IsPinned { get; set; }
}