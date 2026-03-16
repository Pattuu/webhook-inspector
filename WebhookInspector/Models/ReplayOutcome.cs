namespace WebhookInspector.Models;

public record ReplayOutcome
{
  public int StatusCode { get; init; }
  public string ResponseBody { get; init; } = "";
}