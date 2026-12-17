using EvidenceFit.Infrastructure.Mongo;
using EvidenceFit.Infrastructure.PubMed;
using EvidenceFit.Infrastructure.Seed;
using EvidenceFit.Infrastructure.Stores;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers MongoDB, the stores, the PubMed client and the seeder. Called once from Program.cs.</summary>
    public static IServiceCollection AddEvidenceFitInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<MongoOptions>(config.GetSection("Mongo"));
        services.Configure<PubMedOptions>(config.GetSection("PubMed"));
        services.Configure<Core.Evidence.ReviewPolicy>(config.GetSection("Evidence:Review"));

        services.AddSingleton<MongoContext>();
        services.AddSingleton<IEvidenceStore, MongoEvidenceStore>();
        services.AddSingleton<IProfileStore, MongoProfileStore>();
        services.AddSingleton<IPersonalDataStore, MongoPersonalDataStore>();
        services.AddSingleton<IExerciseStore, MongoExerciseStore>();
        services.AddSingleton<IPlanStore, MongoPlanStore>();
        services.AddSingleton<IWorkoutStore, MongoWorkoutStore>();
        services.AddSingleton<IBodyweightStore, MongoBodyweightStore>();
        services.AddSingleton<IAdjustmentStore, MongoAdjustmentStore>();
        services.AddSingleton<DatabaseSeeder>();

        services.AddHttpClient<PubMedClient>((sp, http) =>
        {
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("EvidenceFit/1.0");
        });
        services.AddScoped<SourceIngestionService>();
        return services;
    }

    /// <summary>
    /// The installed app's storage (ADR-020): personal data in a file on the device, evidence shipped with the app.
    /// No MongoDB and no seeder. The PubMed client is the same, so retraction checks still run on the device.
    /// </summary>
    public static IServiceCollection AddEvidenceFitLocalStorage(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<Stores.Local.LocalOptions>(config.GetSection("Local"));
        services.Configure<PubMedOptions>(config.GetSection("PubMed"));
        services.Configure<Core.Evidence.ReviewPolicy>(config.GetSection("Evidence:Review"));

        services.AddSingleton<Stores.Local.LocalDataFile>();
        services.AddSingleton<Stores.Local.LocalEvidence>();
        services.AddSingleton<IEvidenceStore, Stores.Local.LocalEvidenceStore>();
        services.AddSingleton<IProfileStore, Stores.Local.LocalProfileStore>();
        services.AddSingleton<IPersonalDataStore, Stores.Local.LocalPersonalDataStore>();
        services.AddSingleton<IExerciseStore, Stores.Local.LocalExerciseStore>();
        services.AddSingleton<IPlanStore, Stores.Local.LocalPlanStore>();
        services.AddSingleton<IWorkoutStore, Stores.Local.LocalWorkoutStore>();
        services.AddSingleton<IBodyweightStore, Stores.Local.LocalBodyweightStore>();
        services.AddSingleton<IAdjustmentStore, Stores.Local.LocalAdjustmentStore>();

        services.AddHttpClient<PubMedClient>((sp, http) =>
        {
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("EvidenceFit/1.0");
        });
        services.AddScoped<SourceIngestionService>();
        return services;
    }
}
