using Microsoft.EntityFrameworkCore;
using SafetyService.Models;

namespace SafetyService.Data;

public class SafetyDbContext : DbContext
{
    public SafetyDbContext(DbContextOptions<SafetyDbContext> options) : base(options) { }

    public DbSet<BlockedUser> BlockedUsers => Set<BlockedUser>();
    public DbSet<UserReport> Reports => Set<UserReport>();
    public DbSet<ForumPost> ForumPosts => Set<ForumPost>();
    public DbSet<ForumVote> ForumVotes => Set<ForumVote>();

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

        // Forum indexes
        modelBuilder.Entity<ForumPost>()
            .HasIndex(p => p.AuthorId);

        modelBuilder.Entity<ForumPost>()
            .HasIndex(p => p.Category);

        modelBuilder.Entity<ForumPost>()
            .HasIndex(p => p.CreatedAt);

        modelBuilder.Entity<ForumVote>()
            .HasIndex(v => new { v.PostId, v.VoterId })
            .IsUnique();

        modelBuilder.Entity<ForumVote>()
            .HasOne(v => v.Post)
            .WithMany(p => p.Votes)
            .HasForeignKey(v => v.PostId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
