using System.Text.Json.Serialization;
using EvidenceFit.Api.Identity;
using EvidenceFit.Api.Infrastructure;
using EvidenceFit.Api.Local;
using EvidenceFit.Api.Services;
using EvidenceFit.Infrastructure;

namespace EvidenceFit.Api;

/// <summary>
/// Composition root, shared by the website (Program.cs) and the installed app (EvidenceFit.Desktop).
/// Read this file first: it shows every moving part, and every difference between the two hosts.
/// </summary>
public static class EvidenceFitApp
{
    public static WebApplication Build(WebApplicationBuilder builder, AppMode mode)
    {
        var services = builder.Services;

        if (mode == AppMode.Server)
        {
            // MongoDB, stores, PubMed client, seeder (EvidenceFit.Infrastructure/DependencyInjection.cs).
            services.AddEvidenceFitInfrastructure(builder.Configuration);
            // Before the server accepts requests: create indexes and seed data.
            services.AddHostedService<StartupTasks>();
            // Accounts, the sign-in cookie, default-deny authorization and sign-in rate limits (Identity/AuthSetup.cs).
            services.AddEvidenceFitAuth(builder.Environment);
        }
        else
        {
            // Personal data in a file on the device, evidence shipped with the app (Stores/Local).
            services.AddEvidenceFitLocalStorage(builder.Configuration);
            services.Configure<LaunchOptions>(builder.Configuration.GetSection("Launch"));
            // No accounts: the per-launch secret identifies the app's own window (Local/LocalMode.cs).
            services.AddEvidenceFitLocalAuth();
        }

        // Application services: orchestrate stores (I/O) and Core engines (pure logic) for each feature.
        services.AddScoped<PlanService>();
        services.AddScoped<WorkoutService>();
        services.AddScoped<GuidanceService>();

        // Re-checks sources against PubMed, so retractions are caught automatically. Runs on the device too.
        services.AddHostedService<SourceVerificationWorker>();

        services
            // Every action with a {userId} route value checks that the profile belongs to the signed-in account.
            .AddControllers(o => o.Filters.Add<ProfileOwnershipFilter>())
            // Named explicitly: MVC looks for controllers in the program that started, which in the installed
            // app (and the tests' local host) is not this assembly.
            .AddApplicationPart(typeof(EvidenceFitApp).Assembly)
            // Website-only controllers (accounts, developer page) do not exist in the installed app, and back.
            .ConfigureApplicationPartManager(m => m.FeatureProviders.Add(new ModeControllerFilter(mode)))
            // Enums travel as strings ("BuildMuscle", not 0) so the TypeScript types and the JSON read the same.
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddProblemDetails();
        services.AddExceptionHandler<ApiExceptionHandler>();
        if (mode == AppMode.Server) services.AddOpenApi();

        var app = builder.Build();

        if (mode == AppMode.Local) app.UseLaunchToken();
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.UseAuthentication();
        app.UseAuthorization();
        if (mode == AppMode.Server) app.UseRateLimiter();

        // The built React app. The website serves it from wwwroot (in development the SPA proxy serves it from
        // Vite); the installed app from the wwwroot folder next to its program.
        app.UseDefaultFiles();
        if (mode == AppMode.Server) app.MapStaticAssets().AllowAnonymous();
        else app.UseStaticFiles();

        if (mode == AppMode.Server && app.Environment.IsDevelopment())
            app.MapOpenApi().AllowAnonymous(); // JSON description of every endpoint at /openapi/v1.json

        app.MapControllers();
        // Unknown /api routes must be a real 404, not the React page served by the fallback below.
        app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
        app.MapFallbackToFile("/index.html").AllowAnonymous();
        return app;
    }
}
