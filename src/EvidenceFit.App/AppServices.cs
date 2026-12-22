using EvidenceFit.App.Bridge;
using EvidenceFit.App.Services;
using EvidenceFit.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EvidenceFit.App;

/// <summary>The app's own services, registered the same way by every host: workbench, desktop app and Android app.</summary>
public static class AppServices
{
    /// <summary>
    /// Application services: they orchestrate the stores (I/O) and the Core engines (pure logic) for each feature.
    /// Storage is registered separately, per host (EvidenceFit.Infrastructure/DependencyInjection.cs).
    /// </summary>
    public static IServiceCollection AddEvidenceFitAppServices(this IServiceCollection services)
    {
        services.AddScoped<PlanService>();
        services.AddScoped<WorkoutService>();
        services.AddScoped<GuidanceService>();
        services.AddScoped<ProfileService>();
        services.AddScoped<DataService>();
        services.AddScoped<EvidenceService>();
        return services;
    }

    /// <summary>
    /// Everything the Android app runs, with no web server (ADR-024): evidence shipped with the app, personal data in
    /// the data file, the shared services, the request router the screens call, and the PubMed re-check. The tests
    /// build the same set (RequestRouterTests), so what they check is what the phone runs.
    /// The host supplies an <see cref="IAppShell"/> and starts <see cref="Services.SourceVerificationWorker"/> itself,
    /// because only ASP.NET Core and the generic host start background services automatically.
    /// </summary>
    public static IServiceCollection AddEvidenceFitWithoutWebServer(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(config);
        services.AddEvidenceFitLocalStorage(config);
        services.AddEvidenceFitAppServices();
        services.AddSingleton<AppRequestRouter>();
        services.AddSingleton<SourceVerificationWorker>();
        return services;
    }
}
