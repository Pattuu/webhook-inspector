using Microsoft.EntityFrameworkCore;
using WebhookInspector.Models;

namespace WebhookInspector.Data;

public class AppDbContext : DbContext
{
  public AppDbContext(DbContextOptions<AppDbContext> options)
    : base(options)
  {
  }

  public DbSet<WebhookEndpoint> Endpoints => Set<WebhookEndpoint>();
  public DbSet<CapturedEvent> Events => Set<CapturedEvent>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    base.OnModelCreating(modelBuilder);

    modelBuilder.Entity<WebhookEndpoint>(entity =>
    {
      entity.HasKey(e => e.Id);

      entity.HasMany(e => e.Events)
        .WithOne(e => e.Endpoint)
        .HasForeignKey(e => e.EndpointId)
        .OnDelete(DeleteBehavior.Cascade);
    });

    modelBuilder.Entity<CapturedEvent>(entity =>
    {
      entity.HasKey(e => e.Id);

      entity.HasIndex(e => new { e.EndpointId, e.ReceivedAtUtc });
    });
  }
}