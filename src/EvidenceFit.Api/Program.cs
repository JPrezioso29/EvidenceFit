using EvidenceFit.Api;
using EvidenceFit.Api.Access;

// The developer's evidence workbench, run from Visual Studio on the developer's PC only (ADR-022). Everything is
// wired in EvidenceFitApp.cs, which the installed app (EvidenceFit.Desktop) shares.
// "--export-evidence <file>" writes the evidence bundle the installed app ships with, then exits (ADR-020).
var builder = WebApplication.CreateBuilder(args);
var app = EvidenceFitApp.Build(builder, AppMode.Developer);

if (args.Length == 2 && args[0] == "--export-evidence")
{
    // Indexes and seed data first, as at a normal start, so a new database exports the seed evidence.
    await app.Services.GetServices<IHostedService>().OfType<EvidenceFit.Api.Services.StartupTasks>().Single().StartAsync(default);
    await EvidenceFit.Infrastructure.Stores.Local.EvidenceBundle.ExportAsync(
        app.Services.GetRequiredService<EvidenceFit.Infrastructure.Stores.IEvidenceStore>(),
        app.Services.GetRequiredService<EvidenceFit.Infrastructure.Stores.IExerciseStore>(),
        args[1]);
    Console.WriteLine($"Evidence written to {Path.GetFullPath(args[1])}");
    return;
}

app.Run();

// Lets integration tests reference the entry point (WebApplicationFactory<Program>).
public partial class Program;
