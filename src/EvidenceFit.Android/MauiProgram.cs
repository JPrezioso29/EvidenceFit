using EvidenceFit.App;
using EvidenceFit.App.Bridge;
using EvidenceFit.App.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EvidenceFit.Android;

/// <summary>
/// Start-up of the Android app (ADR-024), in order:
/// <list type="number">
///   <item>Copy the evidence bundle out of the app package, where the shared code can read it as a file.</item>
///   <item>Register the same services the desktop app uses, minus the web server (AppServices.AddEvidenceFitWithoutWebServer),
///   with the data file in the app's private storage.</item>
///   <item>Start the daily PubMed re-check (retractions withdraw advice on the phone too).</item>
/// </list>
/// The screens then reach C# through MainPage's HybridWebView (JsBridge.cs).
/// </summary>
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Private to the app: other apps cannot read it. Android's device backup may copy it (AndroidManifest.xml);
            // "Save a backup" shares a copy anywhere the person chooses.
            ["Local:DataDirectory"] = FileSystem.AppDataDirectory,
            ["Local:EvidenceFile"] = ExtractEvidenceBundle(),
            ["Local:KeepDailyBackups"] = "14",
            ["PubMed:Tool"] = "EvidenceFit",
            ["Evidence:VerifyOnStartup"] = "true",
            ["Evidence:ReverifyEveryHours"] = "24",
            ["Evidence:Review:ReviewEveryMonths"] = "0",
            ["Evidence:Review:GraceMonths"] = "6",
        });

        builder.Services.AddEvidenceFitWithoutWebServer(builder.Configuration);
        builder.Services.AddSingleton<IAppShell, MauiShell>();
        builder.Services.AddSingleton<JsBridge>();
        builder.Services.AddSingleton<MainPage>();

#if DEBUG
        builder.Services.AddHybridWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        var app = builder.Build();
        // Not started automatically: MAUI does not run hosted services. Waits until the last check is a day old.
        _ = app.Services.GetRequiredService<SourceVerificationWorker>().StartAsync(CancellationToken.None);
        return app;
    }

    /// <summary>
    /// The release's evidence bundle, copied from the package to the cache folder. Returns a path that does not exist
    /// when the build has none, and the shared code then uses the evidence compiled into the app.
    /// </summary>
    private static string ExtractEvidenceBundle()
    {
        var target = Path.Combine(FileSystem.CacheDirectory, "evidence.json");
        try
        {
            using var source = FileSystem.OpenAppPackageFileAsync("evidence.json").GetAwaiter().GetResult();
            using var file = File.Create(target);
            source.CopyTo(file);
        }
        catch (Exception ex) when (ex is FileNotFoundException or Java.IO.FileNotFoundException)
        {
            if (File.Exists(target)) File.Delete(target); // never keep an older release's bundle
        }
        return target;
    }
}
