using EvidenceFit.Api;
using EvidenceFit.Api.Access;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Photino.NET;

namespace EvidenceFit.Desktop;

/// <summary>
/// The installed desktop app (ADR-020). Start-up, in order:
/// <list type="number">
///   <item>Make a random secret for this launch.</item>
///   <item>Start the shared API (EvidenceFitApp.cs) in local mode, on 127.0.0.1 at a port the system picks.</item>
///   <item>Open a Photino window at that address, with the secret in the first URL only.</item>
///   <item>When the window closes, stop the API. Nothing keeps running in the background.</item>
/// </list>
/// </summary>
public static class Program
{
    [STAThread] // Photino's Windows window needs a single-threaded apartment
    public static void Main(string[] args)
    {
        var baseDir = AppContext.BaseDirectory;
        var token = LaunchOptions.NewToken();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = baseDir,
            WebRootPath = Path.Combine(baseDir, "wwwroot"),
            EnvironmentName = "Production",
        });
        // Only the app's own settings: the website's appsettings*.json (copied in by the project reference, and
        // naming a MongoDB server and admin emails) must not apply here.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddJsonFile(Path.Combine(baseDir, "evidencefit.desktop.json"), optional: false);
        builder.Configuration.AddCommandLine(args); // e.g. --Local:DataDirectory=D:\EvidenceFitData
        builder.WebHost.UseUrls("http://127.0.0.1:0"); // loopback only, any free port
        builder.Configuration["Launch:Token"] = token;
        builder.Logging.AddDebug();

        var app = EvidenceFitApp.Build(builder, AppMode.Desktop);
        app.StartAsync().GetAwaiter().GetResult();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        // For scripts/smoke-test-desktop.ps1. The address only: the launch secret is never printed or logged.
        Console.WriteLine($"EvidenceFit listening on {address}");

        var window = new PhotinoWindow()
            .SetTitle("EvidenceFit")
            .SetUseOsDefaultSize(false)
            .SetSize(1200, 860)
            .SetMinSize(760, 560)
            .Center()
            .SetResizable(true)
            .SetIconFile(Path.Combine(baseDir, "Assets", OperatingSystem.IsWindows() ? "evidencefit.ico" : "evidencefit.png"))
            // Right-click "Inspect" and the browser's developer tools are for debugging only.
            .SetDevToolsEnabled(Environment.GetEnvironmentVariable("EVIDENCEFIT_DEVTOOLS") == "1")
            .SetContextMenuEnabled(Environment.GetEnvironmentVariable("EVIDENCEFIT_DEVTOOLS") == "1")
            .Load(new Uri($"{address}/?launch={token}"));

        window.WaitForClose();
        app.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
    }
}
