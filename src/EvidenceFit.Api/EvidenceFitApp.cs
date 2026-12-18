using EvidenceFit.App.Services;
using System.Text.Json.Serialization;
using EvidenceFit.Api.Access;
using EvidenceFit.Api.Infrastructure;
using EvidenceFit.Api.Services;
using EvidenceFit.Infrastructure;

namespace EvidenceFit.Api;

/// <summary>
/// Composition root, shared by the developer's workbench (Program.cs) and the installed app (EvidenceFit.Desktop).
/// Read this file first: it shows every moving part, and every difference between the two hosts (ADR-022).
/// </summary>
public static class EvidenceFitApp
{
    public static WebApplication Build(WebApplicationBuilder builder, AppMode mode)
    {
        var services = builder.Services;
        services.AddSingleton(new HostMode(mode));

        if (mode == AppMode.Developer)
        {
            // Evidence in MongoDB (editable, seeded), the developer's test profiles in a data file
            // (EvidenceFit.Infrastructure/DependencyInjection.cs).
            services.AddEvidenceFitDeveloperStorage(builder.Configuration);
            // Before the server accepts requests: create indexes and seed the evidence.
            services.AddHostedService<StartupTasks>();
            services.AddOpenApi();
        }
        else
        {
            // Evidence shipped with the app (read-only), personal data in a file on the device.
            services.AddEvidenceFitLocalStorage(builder.Configuration);
            services.Configure<LaunchOptions>(builder.Configuration.GetSection("Launch"));
        }

        // No accounts: who may call the API, per host (Access/AccessSetup.cs).
        services.AddEvidenceFitAccess(mode);

        // Application services: orchestrate stores (I/O) and Core engines (pure logic) for each feature.
        services.AddScoped<PlanService>();
        services.AddScoped<WorkoutService>();
        services.AddScoped<GuidanceService>();

        // Re-checks sources against PubMed, so retractions are caught automatically. Runs on the device too.
        services.AddHostedService<SourceVerificationWorker>();

        services
            // Every action with a {userId} route value checks that the profile exists and belongs to the owner.
            .AddControllers(o => o.Filters.Add<ProfileOwnershipFilter>())
            // Named explicitly: MVC looks for controllers in the program that started, which in the installed
            // app (and the tests' desktop host) is not this assembly.
            .AddApplicationPart(typeof(EvidenceFitApp).Assembly)
            // The Developer page exists only in the workbench, the link opener only in the installed app.
            .ConfigureApplicationPartManager(m => m.FeatureProviders.Add(new ModeControllerFilter(mode)))
            // Enums travel as strings ("BuildMuscle", not 0) so the TypeScript types and the JSON read the same.
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddProblemDetails();
        services.AddExceptionHandler<ApiExceptionHandler>();

        var app = builder.Build();

        app.UseThisComputerOnly();
        if (mode == AppMode.Desktop) app.UseLaunchToken();
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.UseAuthentication();
        app.UseAuthorization();

        // The built React app. The workbench serves it from wwwroot (in development the SPA proxy serves it from
        // Vite); the installed app from the wwwroot folder next to its program.
        app.UseDefaultFiles();
        if (mode == AppMode.Developer) app.MapStaticAssets().AllowAnonymous();
        else app.UseStaticFiles();

        if (mode == AppMode.Developer && app.Environment.IsDevelopment())
            app.MapOpenApi().AllowAnonymous(); // JSON description of every endpoint at /openapi/v1.json

        app.MapControllers();
        // Unknown /api routes must be a real 404, not the React page served by the fallback below.
        app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
        app.MapFallbackToFile("/index.html").AllowAnonymous();
        return app;
    }
}
