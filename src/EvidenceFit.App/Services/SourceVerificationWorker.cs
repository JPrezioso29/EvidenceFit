using EvidenceFit.Infrastructure.PubMed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EvidenceFit.App.Services;

/// <summary>
/// Re-checks every PubMed source, then looks for newer reviews of each claim's topic (ADR-016), in the background: once at startup (Evidence:VerifyOnStartup, default on) and
/// then every Evidence:ReverifyEveryHours (default 24; 0 turns the schedule off). This is what catches a paper
/// that is retracted, or gets an expression of concern, after it was reviewed: the source becomes untrusted and
/// every claim citing it is withheld, with no developer action needed. A developer can also run it on demand
/// from the Developer page.
///
/// PubMed outages never change a status (see <see cref="SourceIngestionService.VerifyAllAsync"/>). One run is a
/// single batched request per 100 sources, well within NCBI's free usage limits.
/// </summary>
public sealed class SourceVerificationWorker(IServiceProvider services, IConfiguration config, ILogger<SourceVerificationWorker> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(Math.Max(0, config.GetValue("Evidence:ReverifyEveryHours", 24.0)));

        if (config.GetValue("Evidence:VerifyOnStartup", true))
        {
            // The installed app starts many times a day. Check only when the last check is older than the
            // interval; otherwise wait for the rest of it. (A server restart benefits the same way.)
            var wait = interval == TimeSpan.Zero ? TimeSpan.Zero : interval - (DateTime.UtcNow - await LastCheckUtcAsync(stoppingToken));
            if (wait > TimeSpan.Zero)
            {
                try
                {
                    await Task.Delay(wait, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
            await RunOnceAsync(stoppingToken);
        }

        if (interval == TimeSpan.Zero) return;
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await RunOnceAsync(stoppingToken);
    }

    /// <summary>When the most recently checked PubMed source was checked (MinValue if never).</summary>
    private async Task<DateTime> LastCheckUtcAsync(CancellationToken ct)
    {
        try
        {
            using var scope = services.CreateScope();
            var sources = await scope.ServiceProvider.GetRequiredService<EvidenceFit.Infrastructure.Stores.IEvidenceStore>().ListSourcesAsync(ct);
            return sources.Where(s => s.Pmid is not null).Select(s => s.VerifiedAtUtc ?? DateTime.MinValue).DefaultIfEmpty(DateTime.MinValue).Max();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return DateTime.MinValue; // unknown: check now
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = services.CreateScope();
            var report = await scope.ServiceProvider.GetRequiredService<SourceIngestionService>().VerifyAllAsync(ct);
            if (report.Errors.Count > 0) log.LogWarning("Source verification: {Errors}", string.Join("; ", report.Errors));
            if (report.NewlyFlagged.Count > 0)
                log.LogWarning("Newly retracted or flagged sources (their claims are now withheld; review them on the Developer page): {Titles}",
                    string.Join(" | ", report.NewlyFlagged));

            // Then the claims: list reviews published since each claim's last review, and warn about due reviews.
            var ingestion = scope.ServiceProvider.GetRequiredService<SourceIngestionService>();
            var withNews = await ingestion.FindNewerEvidenceAsync(ct);
            var ctx = await scope.ServiceProvider.GetRequiredService<EvidenceFit.Infrastructure.Stores.IEvidenceStore>().LoadContextAsync(null, ct);
            var due = ctx.Claims.Where(c => ctx.ReviewOf(c).State is Core.Evidence.ReviewState.Due or Core.Evidence.ReviewState.Overdue).Select(c => c.Id).ToList();
            if (due.Count > 0 || withNews > 0)
                log.LogWarning("Claims due for re-review: {Due}. Claims with newer reviews to read: {WithNews}. See the Developer page.",
                    due.Count == 0 ? "none" : string.Join(", ", due), withNews);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Background source verification failed; existing verification status kept.");
        }
    }
}
