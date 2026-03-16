using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using WebhookInspector.Data;
using WebhookInspector.Models;
using WebhookInspector.Services;
using WebhookInspector.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
  .AddCookie(options =>
  {
    options.LoginPath = "/Login";
    options.ExpireTimeSpan = TimeSpan.FromDays(7);
    options.SlidingExpiration = true;
  });

builder.Services.AddAuthorization();

builder.Services.AddRazorPages()
  .AddRazorPagesOptions(options =>
  {
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/Login");
  });

var connectionString = builder.Configuration.GetConnectionString("Default");

builder.Services.AddDbContext<AppDbContext>(options =>
  options.UseSqlite(connectionString));

builder.Services.AddHttpClient();
builder.Services.AddSignalR();

builder.Services.AddScoped<EndpointService>();
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<NgrokService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
  app.UseSwagger();
  app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.MapHub<WebhookHub>("/hubs/webhooks");


app.MapGet("/health", () => Results.Ok(new { status = "ok" }))
  .WithName("Health")
  .WithOpenApi();

app.MapPost("/api/endpoints", async (HttpContext http, CreateEndpointRequest request, EndpointService endpointService) =>
{
  var endpoint = await endpointService.CreateAsync(request?.Name);
  var id = endpoint.Id;

  var baseUrl = $"{http.Request.Scheme}://{http.Request.Host}";
  var url = $"{baseUrl}/hook/{id}";

  return Results.Ok(new { id, url });
})
.WithName("CreateEndpoint")
.WithOpenApi()
.RequireAuthorization();

app.MapMethods("/hook/{id}", new[] { "GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS", "HEAD" },
  async (HttpContext http, string id, EndpointService endpointService, EventService eventService) =>
{
  return await eventService.CaptureAsync(http, id);
})
.WithName("CaptureWebhook");

app.MapGet("/api/endpoints/{id}/events", async (string id, int? limit, EventService eventService) =>
{
  var take = Math.Clamp(limit ?? 20, 1, 200);
  var summaries = await eventService.GetEventSummariesAsync(id, take);

  return Results.Ok(new { endpointId = id, count = summaries?.Count ?? 0, events = summaries });
})
.WithName("ListEndpointEvents")
.WithOpenApi()
.RequireAuthorization();

app.MapGet("/api/events/{eventId}", async (string eventId, EventService eventService) =>
{
  var evt = await eventService.GetByIdAsync(eventId);
  if (evt is null)
  {
    return Results.NotFound(new { error = "Unknown event id." });
  }

  return Results.Ok(evt);
})
.WithName("GetEvent")
.WithOpenApi()
.RequireAuthorization();

app.MapPost("/api/events/{eventId}/replay",
  async (string eventId, ReplayRequest req, EventService eventService) =>
{
  return await eventService.ReplayAsync(eventId, req);
})
.WithName("ReplayEvent")
.WithOpenApi()
.RequireAuthorization();

app.Run();
