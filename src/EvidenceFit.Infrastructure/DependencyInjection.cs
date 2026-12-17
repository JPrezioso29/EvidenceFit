using EvidenceFit.Infrastructure.Mongo;
using EvidenceFit.Infrastructure.PubMed;
using EvidenceFit.Infrastructure.Seed;
using EvidenceFit.Infrastructure.Stores;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EvidenceFit.Infrastructure;

/// <summary>
/// Storage registration for the two hosts (ADR-020, ADR-022). Both keep personal data in a file on the device;
/// they differ only in where the evidence comes from.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// The developer's workbench (EvidenceFit.Api): evidence in MongoDB, editable, seeded at start-up; the
    /// developer's own test profiles in a data file (Documents/EvidenceFit-Developer by default).
    /// </summary>
    public static IServiceCollection AddEvidenceFitDeveloperStorage(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<MongoOptions>(config.GetSection("Mongo"));
        services.AddSingleton<MongoContext>();
        services.AddSingleton<MongoEvidenceStore>();
        services.AddSingleton<IEvidenceStore, DeveloperEvidenceStore>();
        services.AddSingleton<IExerciseStore, MongoExerciseStore>();
        services.AddSingleton<DatabaseSeeder>();
        return services.AddPersonalDataFile(config).AddPubMed(config);
    }

    /// <summary>
    /// The installed app: evidence read from the bundle shipped with the app (read-only), personal data in the
    /// data file (Documents/EvidenceFit). No MongoDB and no seeder.
    /// </summary>
    public static IServiceCollection AddEvidenceFitLocalStorage(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<LocalEvidence>();
        services.AddSingleton<IEvidenceStore, LocalEvidenceStore>();
        services.AddSingleton<IExerciseStore, LocalExerciseStore>();
        return services.AddPersonalDataFile(config).AddPubMed(config);
    }

    /// <summary>Personal data: one JSON file with daily backups (Stores/Local/LocalDataFile.cs).</summary>
    private static IServiceCollection AddPersonalDataFile(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<LocalOptions>(config.GetSection("Local"));
        services.AddSingleton<LocalDataFile>();
        services.AddSingleton<IProfileStore, LocalProfileStore>();
        services.AddSingleton<IPersonalDataStore, LocalPersonalDataStore>();
        services.AddSingleton<IPlanStore, LocalPlanStore>();
        services.AddSingleton<IWorkoutStore, LocalWorkoutStore>();
        services.AddSingleton<IBodyweightStore, LocalBodyweightStore>();
        services.AddSingleton<IAdjustmentStore, LocalAdjustmentStore>();
        return services;
    }

    /// <summary>PubMed: importing papers (developer) and re-checking sources for retractions (everywhere).</summary>
    private static IServiceCollection AddPubMed(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<PubMedOptions>(config.GetSection("PubMed"));
        services.Configure<Core.Evidence.ReviewPolicy>(config.GetSection("Evidence:Review"));
        services.AddHttpClient<PubMedClient>((sp, http) =>
        {
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("EvidenceFit/1.0");
        });
        services.AddScoped<SourceIngestionService>();
        return services;
    }
}
