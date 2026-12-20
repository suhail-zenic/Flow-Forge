using System.Text.Json;
using FlowForge.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FlowForge.Infrastructure.Persistence;

public sealed class FlowForgeDbContext(DbContextOptions<FlowForgeDbContext> options) : DbContext(options)
{
    public DbSet<Workflow> Workflows => Set<Workflow>();
    public DbSet<Execution> Executions => Set<Execution>();
    public DbSet<ExecutionStep> ExecutionSteps => Set<ExecutionStep>();

    /// <summary>SQLite has no time zones. Mark every DateTime read back as UTC so the API serializes it with a "Z".</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Workflow>(b =>
        {
            b.HasKey(w => w.Id);
            b.Property(w => w.Name).HasMaxLength(200).IsRequired();
            b.Property(w => w.Description).HasMaxLength(2000);
            // The graph is always read and written whole, so it is stored as a JSON document.
            b.Property(w => w.Definition).HasConversion(
                v => JsonColumn.Serialize(v),
                v => JsonColumn.Deserialize<WorkflowDefinition>(v),
                JsonColumn.Comparer<WorkflowDefinition>());
            b.Ignore(w => w.TriggerNode);
            b.HasIndex(w => w.UpdatedAt);
        });

        modelBuilder.Entity<Execution>(b =>
        {
            b.HasKey(e => e.Id);
            b.Property(e => e.Trigger).HasMaxLength(32);
            b.Property(e => e.Status).HasConversion<string>().HasMaxLength(16);
            b.HasOne<Workflow>().WithMany().HasForeignKey(e => e.WorkflowId).OnDelete(DeleteBehavior.Cascade);
            b.HasMany(e => e.Steps).WithOne().HasForeignKey(s => s.ExecutionId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(e => new { e.WorkflowId, e.CreatedAt });
            b.HasIndex(e => e.CreatedAt);
        });

        modelBuilder.Entity<ExecutionStep>(b =>
        {
            b.HasKey(s => s.Id);
            b.Property(s => s.Status).HasConversion<string>().HasMaxLength(16);
            b.Property(s => s.Logs).HasConversion(
                v => JsonColumn.Serialize(v),
                v => JsonColumn.Deserialize<List<string>>(v),
                JsonColumn.Comparer<List<string>>());
            b.HasIndex(s => new { s.ExecutionId, s.Order });
        });
    }
}

internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

internal sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
    v => v.HasValue && v.Value.Kind != DateTimeKind.Utc ? v.Value.ToUniversalTime() : v,
    v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

internal static class JsonColumn
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string json) where T : new() =>
        JsonSerializer.Deserialize<T>(json, Options) ?? new T();

    public static ValueComparer<T> Comparer<T>() where T : new() => new(
        (a, b) => Serialize(a) == Serialize(b),
        v => Serialize(v).GetHashCode(StringComparison.Ordinal),
        v => Deserialize<T>(Serialize(v)));
}
