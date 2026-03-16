using Microsoft.AspNetCore.SignalR;

namespace WebhookInspector.Hubs;
public class WebhookHub : Hub
{
  public Task JoinEndpoint(string endpointId)
    => Groups.AddToGroupAsync(Context.ConnectionId, GroupName(endpointId));

  public Task LeaveEndpoint(string endpointId)
    => Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(endpointId));

  public static string GroupName(string endpointId) => $"endpoint:{endpointId}";
}