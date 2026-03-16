using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;

namespace WebhookInspector.Pages;

public class LoginModel : PageModel
{
  private readonly IConfiguration _configuration;

  public LoginModel(IConfiguration configuration)
  {
    _configuration = configuration;
  }

  [BindProperty]
  public string? Password { get; set; }

  public string? Error { get; private set; }

  public async Task<IActionResult> OnGet()
  {
    if (string.IsNullOrEmpty(_configuration["Auth:Password"]))
    {
      await SignInAsync();
      return RedirectToPage("/Index");
    }

    return Page();
  }

  public async Task<IActionResult> OnPost()
  {
    var configPassword = _configuration["Auth:Password"];

    if (string.IsNullOrEmpty(configPassword) || Password == configPassword)
    {
      await SignInAsync();
      return RedirectToPage("/Index");
    }

    Error = "Incorrect password.";
    return Page();
  }

  private async Task SignInAsync()
  {
    var claims = new List<Claim> { new(ClaimTypes.Name, "user") };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);
    await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
  }
}
