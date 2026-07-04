using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MiniRag.Core.Domain.Entities;

namespace MiniRag.Infrastructure.Persistence;

public sealed class MiniRagDbContext : IdentityDbContext<IdentityUser>
{
    public MiniRagDbContext(DbContextOptions<MiniRagDbContext> options) : base(options) { }

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<DataChunk> Chunks => Set<DataChunk>();
    public DbSet<TaskExecution> TaskExecutions => Set<TaskExecution>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Project>(e =>
        {
            e.HasKey(x => x.ProjectId);
            e.Property(x => x.ProjectId).ValueGeneratedOnAdd();
            e.Property(x => x.ProjectUuid).IsRequired();
            e.HasIndex(x => x.ProjectUuid).IsUnique();
            e.Property(x => x.OwnerUserId).HasMaxLength(450);
            e.HasIndex(x => x.OwnerUserId);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()").IsRequired();

            e.HasMany(x => x.Chunks).WithOne(c => c.Project!).HasForeignKey(c => c.ChunkProjectId);
            e.HasMany(x => x.Assets).WithOne(a => a.Project!).HasForeignKey(a => a.AssetProjectId);
        });

        modelBuilder.Entity<Asset>(e =>
        {
            e.HasKey(x => x.AssetId);
            e.Property(x => x.AssetId).ValueGeneratedOnAdd();
            e.Property(x => x.AssetUuid).IsRequired();
            e.HasIndex(x => x.AssetUuid).IsUnique();
            e.Property(x => x.AssetType).IsRequired();
            e.Property(x => x.AssetName).IsRequired();
            e.Property(x => x.AssetSize).IsRequired();
            e.Property(x => x.AssetConfig).HasColumnType("jsonb");
            e.Property(x => x.OwnerUserId).HasMaxLength(450);
            e.Property(x => x.AssetProjectId).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()").IsRequired();

            e.HasIndex(x => x.AssetProjectId);
            e.HasIndex(x => x.AssetType);
            e.HasIndex(x => x.OwnerUserId);
        });

        modelBuilder.Entity<DataChunk>(e =>
        {
            e.HasKey(x => x.ChunkId);
            e.Property(x => x.ChunkId).ValueGeneratedOnAdd();
            e.Property(x => x.ChunkUuid).IsRequired();
            e.HasIndex(x => x.ChunkUuid).IsUnique();
            e.Property(x => x.ChunkText).IsRequired();
            e.Property(x => x.ChunkMetadata).HasColumnType("jsonb");
            e.Property(x => x.ChunkOrder).IsRequired();
            e.Property(x => x.ChunkProjectId).IsRequired();
            e.Property(x => x.ChunkAssetId).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()").IsRequired();

            e.HasOne(x => x.Asset).WithMany(a => a.Chunks).HasForeignKey(x => x.ChunkAssetId);

            e.HasIndex(x => x.ChunkProjectId);
            e.HasIndex(x => x.ChunkAssetId);
        });

        modelBuilder.Entity<TaskExecution>(e =>
        {
            e.HasKey(x => x.ExecutionId);
            e.Property(x => x.ExecutionId).ValueGeneratedOnAdd();
            e.Property(x => x.TaskName).HasMaxLength(255).IsRequired();
            e.Property(x => x.TaskArgsHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.TaskArgs).HasColumnType("jsonb");
            e.Property(x => x.Result).HasColumnType("jsonb");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()").IsRequired();

            e.HasIndex(x => new { x.TaskName, x.TaskArgsHash, x.QueueTaskId }).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.QueueTaskId);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.AuditId);
            e.Property(x => x.AuditId).ValueGeneratedOnAdd();
            e.Property(x => x.ActorUserId).HasMaxLength(450);
            e.Property(x => x.ActorUserName).HasMaxLength(256);
            e.Property(x => x.Action).HasMaxLength(100).IsRequired();
            e.Property(x => x.TargetType).HasMaxLength(100);
            e.Property(x => x.TargetId).HasMaxLength(256);
            e.Property(x => x.Details).HasColumnType("jsonb");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()").IsRequired();

            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.ActorUserId);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasKey(x => x.RefreshTokenId);
            e.Property(x => x.RefreshTokenId).ValueGeneratedOnAdd();
            e.Property(x => x.Token).HasMaxLength(256).IsRequired();
            e.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            e.Property(x => x.ExpiresAt).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("now()").IsRequired();
            e.Property(x => x.CreatedByIp).HasMaxLength(45);
            e.Property(x => x.RevokedByIp).HasMaxLength(45);
            e.Property(x => x.ReplacedByToken).HasMaxLength(256);
            e.Property(x => x.RevokeReason).HasMaxLength(500);

            e.Ignore(x => x.IsExpired);
            e.Ignore(x => x.IsRevoked);
            e.Ignore(x => x.IsActive);

            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.ExpiresAt);

            e.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
