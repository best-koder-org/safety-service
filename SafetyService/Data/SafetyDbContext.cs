using Microsoft.EntityFrameworkCore;
using SafetyService.Models;

namespace SafetyService.Data;

public class SafetyDbContext : DbContext
{
    public SafetyDbContext(DbContextOptions<SafetyDbContext> options) : base(options) { }

    public DbSet<BlockedUser> BlockedUsers => Set<BlockedUser>();
    public DbSet<UserReport> Reports => Set<UserReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Block indexes for quick lookups
        modelBuilder.Entity<BlockedUser>()
            .HasIndex(b => new { b.BlockerId, b.BlockedUserId })
            .IsUnique();
        
        modelBuilder.Entity<BlockedUser>()
            .HasIndex(b => b.BlockedUserId);

        // Report indexes
        modelBuilder.Entity<UserReport>()
            .HasIndex(r => r.ReportedUserId);
        
        modelBuilder.Entity<UserReport>()
            .HasIndex(r => r.Status);
    }
}
