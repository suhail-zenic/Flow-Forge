using FlowForge.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowForge.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, Func<IServiceProvider, string?> connectionString)
    {
        services.AddDbContext<FlowForgeDbContext>((sp, options) =>
            options.UseSqlite(connectionString(sp) ?? "Data Source=flowforge.db"));
        return services;
    }

    /// <summary>Creates the schema if needed, turns on WAL for concurrent readers and seeds example workflows.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowForgeDbContext>();

        await db.Database.EnsureCreatedAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);

        if (!await db.Workflows.AnyAsync(cancellationToken))
        {
            db.Workflows.AddRange(SeedData.Workflows());
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
