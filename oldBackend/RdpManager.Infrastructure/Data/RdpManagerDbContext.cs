using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using RdpManager.Core.Entities;

namespace RdpManager.Infrastructure.Data;

public sealed class RdpManagerDbContext(DbContextOptions<RdpManagerDbContext> options) : DbContext(options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public DbSet<ConnectionGroup> ConnectionGroups => Set<ConnectionGroup>();
    public DbSet<Connection> Connections => Set<Connection>();
    public DbSet<ConnectionDisplaySetting> ConnectionDisplaySettings => Set<ConnectionDisplaySetting>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<ConnectionHistory> ConnectionHistory => Set<ConnectionHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppSetting>(entity =>
        {
            entity.HasKey(setting => setting.Key);
            entity.Property(setting => setting.Key).HasMaxLength(128);
            entity.Property(setting => setting.Value).HasMaxLength(2048);
        });

        modelBuilder.Entity<ConnectionGroup>(entity =>
        {
            entity.HasKey(group => group.Id);
            entity.Property(group => group.Name).HasMaxLength(160).IsRequired();
            entity.HasOne(group => group.ParentGroup)
                .WithMany(group => group.ChildGroups)
                .HasForeignKey(group => group.ParentGroupId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Connection>(entity =>
        {
            entity.HasKey(connection => connection.Id);
            entity.Property(connection => connection.Type).HasConversion<string>().HasMaxLength(24);
            entity.Property(connection => connection.Name).HasMaxLength(180).IsRequired();
            entity.Property(connection => connection.Host).HasMaxLength(253).IsRequired();
            entity.Property(connection => connection.Domain).HasMaxLength(256);
            entity.Property(connection => connection.Username).HasMaxLength(256).IsRequired();
            entity.Property(connection => connection.CredentialKey).HasMaxLength(128);
            entity.Property(connection => connection.SshAuthenticationType).HasConversion<string>().HasMaxLength(32);
            entity.Property(connection => connection.SshPrivateKeyPath).HasMaxLength(2048);
            entity.Property(connection => connection.SshCertificatePath).HasMaxLength(2048);
            entity.Property(connection => connection.Notes).HasMaxLength(4096);
            entity.Property(connection => connection.Tags)
                .HasConversion(
                    tags => JsonSerializer.Serialize(tags, JsonOptions),
                    tags => JsonSerializer.Deserialize<List<string>>(tags, JsonOptions) ?? new List<string>())
                .Metadata.SetValueComparer(new ValueComparer<List<string>>(
                    (left, right) => left != null && right != null && left.SequenceEqual(right),
                    tags => tags.Aggregate(0, (hash, value) => HashCode.Combine(hash, value.GetHashCode(StringComparison.Ordinal))),
                    tags => tags.ToList()));

            entity.HasOne(connection => connection.Group)
                .WithMany(group => group.Connections)
                .HasForeignKey(connection => connection.GroupId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(connection => connection.DisplaySettings)
                .WithOne(display => display.Connection)
                .HasForeignKey<ConnectionDisplaySetting>(display => display.ConnectionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ConnectionDisplaySetting>(entity =>
        {
            entity.HasKey(display => display.ConnectionId);
            entity.Property(display => display.DisplayMode).HasConversion<string>().HasMaxLength(32);
            entity.Property(display => display.ResolutionMode).HasConversion<string>().HasMaxLength(32);
            entity.Property(display => display.CustomArguments).HasMaxLength(2048);
            entity.Property(display => display.SelectedMonitorIds)
                .HasConversion(
                    ids => JsonSerializer.Serialize(ids, JsonOptions),
                    ids => JsonSerializer.Deserialize<List<int>>(ids, JsonOptions) ?? new List<int>())
                .Metadata.SetValueComparer(new ValueComparer<List<int>>(
                    (left, right) => left != null && right != null && left.SequenceEqual(right),
                    ids => ids.Aggregate(0, HashCode.Combine),
                    ids => ids.ToList()));
        });

        modelBuilder.Entity<ConnectionHistory>(entity =>
        {
            entity.HasKey(history => history.Id);
            entity.Property(history => history.Status).HasMaxLength(40).IsRequired();
            entity.Property(history => history.ErrorMessage).HasMaxLength(4096);
            entity.Property(history => history.CommandPreview).HasMaxLength(4096).IsRequired();
            entity.HasOne(history => history.Connection)
                .WithMany(connection => connection.History)
                .HasForeignKey(history => history.ConnectionId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
