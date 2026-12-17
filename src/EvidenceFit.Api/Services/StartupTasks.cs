using EvidenceFit.Infrastructure.Mongo;
using EvidenceFit.Infrastructure.PubMed;
using EvidenceFit.Infrastructure.Seed;

namespace EvidenceFit.Api.Services;

/// <summary>
/// Startup work. Indexes and seed data are awaited (the app is useless without them, so it fails fast with a
/// clear message if MongoDB is down). Source verification against PubMed is a separate background job
/// (<see cref="SourceVerificationWorker"/>) so a slow or offline PubMed never blocks startup.
/// </summary>
public sealed class StartupTasks(IServiceProvider services, ILogger<StartupTasks> log) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var db = services.GetRequiredService<MongoContext>();
        try
        {
            await db.EnsureIndexesAsync(ct);
            await Identity.MongoUserStore.EnsureIndexesAsync(db, ct);
            await services.GetRequiredService<DatabaseSeeder>().SeedAsync(ct);
        }
        catch (TimeoutException ex)
        {
            // The driver's timeout message is a page of cluster state. Log it at Debug for whoever needs it and
            // stop with one sentence that says what to do.
            log.LogDebug(ex, "MongoDB server selection timed out.");
            const string message =
                "MongoDB is not reachable at Mongo:ConnectionString. Start it with 'docker compose up -d' from the " +
                "solution folder, or install the free MongoDB Community Server, then run the app again.";
            log.LogCritical(message);
            throw new InvalidOperationException(message);
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
