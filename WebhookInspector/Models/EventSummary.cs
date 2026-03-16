namespace WebhookInspector.Models;

public record EventSummary(
  string Id,
  DateTime ReceivedAtUtc,
  string Method,
  string Path,
  string QueryString,
  int BodyLength
);