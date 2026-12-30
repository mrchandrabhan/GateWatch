using GateWatch.Core;
using Microsoft.EntityFrameworkCore;

namespace GateWatch.Infrastructure;

public sealed class GateWatchDbContext(DbContextOptions<GateWatchDbContext> options) : DbContext(options)
{
    public DbSet<Door> Doors => Set<Door>();
    public DbSet<Badge> Badges => Set<Badge>();
    public DbSet<AccessEvent> AccessEvents => Set<AccessEvent>();
    public DbSet<Alert> Alerts => Set<Alert>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Door>(door =>
        {
            door.ToTable("Doors");
            door.Property(d => d.Id).HasMaxLength(32).IsUnicode(false);
        });

        modelBuilder.Entity<Badge>(badge =>
        {
            badge.ToTable("Badges");
            badge.Property(b => b.Id).HasMaxLength(32).IsUnicode(false);
        });

        modelBuilder.Entity<AccessEvent>(accessEvent =>
        {
            accessEvent.ToTable("AccessEvents");
            accessEvent.Property(e => e.Id).ValueGeneratedNever();
            accessEvent.Property(e => e.BadgeId).HasMaxLength(32).IsUnicode(false);
            accessEvent.Property(e => e.DoorId).HasMaxLength(32).IsUnicode(false);
            accessEvent.Property(e => e.OccurredAt).HasPrecision(3);
        });

        modelBuilder.Entity<Alert>(alert =>
        {
            alert.ToTable("Alerts");
            alert.Property(a => a.Id).ValueGeneratedNever();
            alert.Property(a => a.Rule).HasMaxLength(50).IsUnicode(false);
            alert.Property(a => a.BadgeId).HasMaxLength(32).IsUnicode(false);
            alert.Property(a => a.DoorId).HasMaxLength(32).IsUnicode(false);
            alert.Property(a => a.Message).HasMaxLength(400);
            alert.Property(a => a.RaisedAt).HasPrecision(3);
            alert.Property(a => a.AcknowledgedAt).HasPrecision(3);
            alert.Property(a => a.AcknowledgedBy).HasMaxLength(100);

            // Tells EF to insert the event before the alerts that point to it.
            alert.HasOne<AccessEvent>().WithMany().HasForeignKey(a => a.EventId);
        });
    }
}
