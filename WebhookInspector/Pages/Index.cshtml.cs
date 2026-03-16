using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WebhookInspector.Models;
using WebhookInspector.Services;

namespace WebhookInspector.Pages;

public class IndexModel : PageModel
{
  private readonly EndpointService _endpointService;
  private readonly NgrokService _ngrokService;
  private readonly IConfiguration _configuration;

  public IndexModel(EndpointService endpointService, NgrokService ngrokService, IConfiguration configuration)
  {
    _endpointService = endpointService;
    _ngrokService = ngrokService;
    _configuration = configuration;
  }

  public List<WebhookEndpoint> Endpoints { get; private set; } = new();

  public string? CreatedEndpointId { get; private set; }
  public string? CreatedEndpointUrl { get; private set; }
  public string? CreatedEndpointName { get; private set; }

  public string? NgrokPublicUrl { get; private set; }

  public bool AuthEnabled { get; private set; }

  [BindProperty]
  public string? Name { get; set; }

  public async Task OnGet()
  {
    Endpoints = await _endpointService.GetLatestAsync(30);
    NgrokPublicUrl = await _ngrokService.GetPublicUrlAsync();
    AuthEnabled = !string.IsNullOrEmpty(_configuration["Auth:Password"]);
  }

  public async Task<IActionResult> OnPostLogout()
  {
    await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return RedirectToPage("/Login");
  }

  public async Task<IActionResult> OnPostDeleteAll()
  {
    await _endpointService.DeleteAllAsync();
    return RedirectToPage();
  }

  public async Task<IActionResult> OnPost()
  {
    var endpoint = await _endpointService.CreateAsync(Name);

    var id = endpoint.Id;

    var baseUrl = $"{Request.Scheme}://{Request.Host}";
    CreatedEndpointId = id;
    CreatedEndpointUrl = $"{baseUrl}/hook/{id}";
    CreatedEndpointName = Name;
    NgrokPublicUrl = await _ngrokService.GetPublicUrlAsync();
    AuthEnabled = !string.IsNullOrEmpty(_configuration["Auth:Password"]);

    Endpoints = await _endpointService.GetLatestAsync(30);

    return Page();
  }
}