using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace WebhookInspector.Services;

public class NgrokService
{
  private readonly IHttpClientFactory _httpClientFactory;

  public NgrokService(IHttpClientFactory httpClientFactory)
  {
    _httpClientFactory = httpClientFactory;
  }

  public async Task<string?> GetPublicUrlAsync()
  {
    try
    {
      var client = _httpClientFactory.CreateClient();
      client.Timeout = TimeSpan.FromSeconds(1);

      var response = await client.GetFromJsonAsync<NgrokTunnelsResponse>(
        "http://localhost:4040/api/tunnels");

      return response?.Tunnels
        .FirstOrDefault(t => t.PublicUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        ?.PublicUrl;
    }
    catch
    {
      return null;
    }
  }
}

file record NgrokTunnelsResponse(
  [property: JsonPropertyName("tunnels")] List<NgrokTunnel> Tunnels
);

file record NgrokTunnel(
  [property: JsonPropertyName("public_url")] string PublicUrl
);
