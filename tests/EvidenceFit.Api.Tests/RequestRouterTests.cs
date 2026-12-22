using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using EvidenceFit.Api.Access;
using EvidenceFit.App;
using EvidenceFit.App.Bridge;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EvidenceFit.Api.Tests;

/// <summary>
/// The Android app's request router (ADR-024). Every request is sent twice: to the desktop app's API over HTTP and
/// to the router, each with a data folder of its own, and the answers must agree: same status code, same JSON
/// field names. That is what lets the same screens run in both apps. No database or Android tools needed.
/// </summary>
public sealed partial class RequestRouterTests : IAsyncLifetime
{
    private const string Token = "router-test-launch-token-0123456789";
    private readonly string _desktopDir = Path.Combine(Path.GetTempPath(), "evidencefit-router-desktop-" + Guid.NewGuid().ToString("N"));
    private readonly string _phoneDir = Path.Combine(Path.GetTempPath(), "evidencefit-router-phone-" + Guid.NewGuid().ToString("N"));
    private WebApplication _desktop = null!;
    private HttpClient _http = null!;
    private ServiceProvider _phone = null!;
    private AppRequestRouter _router = null!;
    private readonly FakeShell _shell = new();

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(Settings(_desktopDir));
        builder.Configuration["Launch:Token"] = Token;
        builder.WebHost.UseTestServer();
        _desktop = EvidenceFitApp.Build(builder, AppMode.Desktop);
        await _desktop.StartAsync();
        _http = _desktop.GetTestClient();
        _http.BaseAddress = new Uri("http://127.0.0.1/");
        _http.DefaultRequestHeaders.Add("Cookie", $"{LaunchTokenHandler.CookieName}={Token}");

        // Exactly the Android app's composition (MauiProgram.cs), minus MAUI itself.
        var config = new ConfigurationBuilder().AddInMemoryCollection(Settings(_phoneDir)).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddEvidenceFitWithoutWebServer(config);
        services.AddSingleton<IAppShell>(_shell);
        _phone = services.BuildServiceProvider();
        _router = _phone.GetRequiredService<AppRequestRouter>();
    }

    public async Task DisposeAsync()
    {
        await _desktop.DisposeAsync();
        await _phone.DisposeAsync();
        foreach (var dir in new[] { _desktopDir, _phoneDir })
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    private static Dictionary<string, string?> Settings(string dir) => new()
    {
        ["Local:DataDirectory"] = dir,
        ["Local:EvidenceFile"] = Path.Combine(dir, "no-bundle.json"), // the compiled-in seed evidence, in both
        ["Evidence:VerifyOnStartup"] = "false",
        ["Evidence:ReverifyEveryHours"] = "0",
    };

    /// <summary>Sends one request to both apps and checks that they agree. Returns both bodies.</summary>
    private async Task<(JsonElement? Desktop, JsonElement? Phone)> Both(string method, string desktopPath, string phonePath, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), "/api" + desktopPath);
        var json = body is null ? null : JsonSerializer.Serialize(body, AppRequestRouter.Json);
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        var http = await _http.SendAsync(request);
        var httpBody = await http.Content.ReadAsStringAsync();

        var phone = await _router.HandleAsync(method, phonePath, json);

        Assert.True((int)http.StatusCode == phone.Status,
            $"{method} {phonePath}: desktop {(int)http.StatusCode} {httpBody}, phone {phone.Status} {phone.Body}");
        JsonElement? d = httpBody.Length == 0 ? null : JsonDocument.Parse(httpBody).RootElement.Clone();
        JsonElement? p = phone.Body.Length == 0 ? null : JsonDocument.Parse(phone.Body).RootElement.Clone();
        if (phone.Status is >= 200 and < 300)
            Assert.Equal(Shape(d), Shape(p));
        return (d, p);
    }

    /// <summary>The field names of a JSON value (of its first item for an array), sorted: what the screens rely on.</summary>
    private static string Shape(JsonElement? e) => e switch
    {
        null => "",
        { ValueKind: JsonValueKind.Object } o => string.Join(",", o.EnumerateObject().Select(p => p.Name).Order()),
        { ValueKind: JsonValueKind.Array } a => "[" + (a.GetArrayLength() == 0 ? "" : Shape(a[0])) + "]",
        { } v => v.ValueKind.ToString(),
    };

    private static object Profile(string name = "Router Test") => new
    {
        displayName = name,
        sex = "Female",
        birthYear = 1990,
        heightCm = 168,
        bodyweightKg = 64,
        experience = "Novice",
        goal = "BuildMuscle",
        daysPerWeek = 3,
        units = "Kg",
        availableEquipment = new[] { "Barbell", "Dumbbell", "Bench", "Machine", "Cable" },
    };

    [Fact]
    public async Task The_phone_answers_like_the_desktop_app_through_a_whole_training_week()
    {
        await Both("GET", "/account/settings", "/account/settings");
        await Both("GET", "/profiles", "/profiles");
        var (dp, pp) = await Both("POST", "/profiles", "/profiles", Profile());
        var d = dp!.Value.GetProperty("id").GetString();
        var p = pp!.Value.GetProperty("id").GetString();

        await Both("GET", $"/profiles/{d}", $"/profiles/{p}");
        await Both("PUT", $"/profiles/{d}", $"/profiles/{p}", Profile("Renamed"));
        await Both("GET", "/exercises", "/exercises");
        await Both("GET", $"/profiles/{d}/plan", $"/profiles/{p}/plan"); // 204: no plan yet
        await Both("POST", $"/profiles/{d}/plan/generate", $"/profiles/{p}/plan/generate", new { });
        await Both("GET", $"/profiles/{d}/plan", $"/profiles/{p}/plan");
        await Both("GET", $"/profiles/{d}/plan/history", $"/profiles/{p}/plan/history");

        var (next, _) = await Both("GET", $"/profiles/{d}/workouts/next", $"/profiles/{p}/workouts/next");
        await Both("GET", $"/profiles/{d}/workouts/next?day=1", $"/profiles/{p}/workouts/next?day=1");
        await Both("GET", $"/profiles/{d}/workouts/draft", $"/profiles/{p}/workouts/draft"); // 204
        var draft = new { dayIndex = 0, sets = new Dictionary<string, object[]> { ["x"] = [new { weight = "40", reps = "8", rir = "2" }] } };
        await Both("PUT", $"/profiles/{d}/workouts/draft", $"/profiles/{p}/workouts/draft", draft);
        await Both("DELETE", $"/profiles/{d}/workouts/draft", $"/profiles/{p}/workouts/draft");

        var first = next!.Value.GetProperty("exercises")[0];
        var exerciseId = first.GetProperty("exerciseId").GetString();
        var log = new
        {
            dayIndex = 0,
            exercises = new[] { new { exerciseId, sets = new[] { new { weightKg = 40.0, reps = 10, rir = 2 }, new { weightKg = 40.0, reps = 9, rir = 1 } } } },
        };
        await Both("POST", $"/profiles/{d}/workouts", $"/profiles/{p}/workouts", log);
        await Both("GET", $"/profiles/{d}/workouts?limit=50", $"/profiles/{p}/workouts?limit=50");
        await Both("GET", $"/profiles/{d}/workouts/progress?weeks=12", $"/profiles/{p}/workouts/progress?weeks=12");

        await Both("GET", $"/profiles/{d}/guidance", $"/profiles/{p}/guidance");
        await Both("POST", $"/profiles/{d}/guidance/bodyweight", $"/profiles/{p}/guidance/bodyweight", new { weightKg = 64.5 });
        await Both("GET", $"/profiles/{d}/plan/adjustments", $"/profiles/{p}/plan/adjustments");
        await Both("POST", $"/profiles/{d}/plan/adjustments", $"/profiles/{p}/plan/adjustments", new { type = "ChangeDaysPerWeek", daysPerWeek = 4 });

        await Both("GET", $"/profiles/{d}/evidence/sources", $"/profiles/{p}/evidence/sources");
        await Both("GET", $"/profiles/{d}/evidence/claims", $"/profiles/{p}/evidence/claims");
        var rule = new { target = "Domain", value = "example.com", action = "Blacklist", reason = "Router test rule" };
        var (dr, pr) = await Both("POST", $"/profiles/{d}/evidence/rules", $"/profiles/{p}/evidence/rules", rule);
        await Both("GET", $"/profiles/{d}/evidence/rules", $"/profiles/{p}/evidence/rules");
        await Both("DELETE", $"/profiles/{d}/evidence/rules/{dr!.Value.GetProperty("id").GetString()}",
            $"/profiles/{p}/evidence/rules/{pr!.Value.GetProperty("id").GetString()}");

        await Both("PATCH", "/account/settings", "/account/settings", new { activeProfileId = "", theme = "dark", barWeight = new Dictionary<string, double> { ["Kg"] = 15 } });
        await Both("GET", "/account/data", "/account/data");
        await Both("DELETE", $"/profiles/{d}", $"/profiles/{p}");
        await Both("GET", "/profiles", "/profiles");
    }

    [Fact]
    public async Task The_phone_refuses_what_the_desktop_app_refuses()
    {
        // Unknown profile: the ownership check (404) runs before anything else.
        await Both("GET", "/profiles/nope/plan", "/profiles/nope/plan");
        await Both("POST", "/profiles/nope/workouts", "/profiles/nope/workouts", new { dayIndex = 0, exercises = Array.Empty<object>() });
        // Attribute validation (400), including inside lists.
        await Both("POST", "/profiles", "/profiles", new { displayName = "", birthYear = 1800, heightCm = 5, bodyweightKg = 1, daysPerWeek = 9, availableEquipment = Array.Empty<string>() });
        var (_, pp) = await Both("POST", "/profiles", "/profiles", Profile());
        var p = pp!.Value.GetProperty("id").GetString();
        var (dp, _) = await Both("GET", "/profiles", "/profiles");
        var desktopId = dp!.Value[0].GetProperty("id").GetString();
        var badSets = new { dayIndex = 0, exercises = new[] { new { exerciseId = "x", sets = new[] { new { weightKg = 40.0, reps = 500, rir = 2 } } } } };
        var http = await _http.PostAsJsonAsync($"/api/profiles/{desktopId}/workouts", badSets, AppRequestRouter.Json);
        var phone = await _router.HandleAsync("POST", $"/profiles/{p}/workouts", JsonSerializer.Serialize(badSets, AppRequestRouter.Json));
        Assert.Equal(400, (int)http.StatusCode);
        Assert.Equal(400, phone.Status);
        Assert.Contains("Reps", phone.Body);
        // Service-level refusals (400 with the reason), and unknown paths (404).
        await Both("PATCH", "/account/settings", "/account/settings", new { theme = "purple" });
        await Both("POST", $"/profiles/{desktopId}/evidence/rules", $"/profiles/{p}/evidence/rules",
            new { target = "Source", value = "no-such-source", action = "Blacklist", reason = "Unknown source" });
        await Both("GET", "/no-such-route", "/no-such-route");
        Assert.Equal(404, (await _router.HandleAsync("GET", "/admin/sources", null)).Status); // the workbench only
    }

    [Fact]
    public async Task Links_open_in_the_browser_and_only_web_addresses_are_accepted()
    {
        Assert.Equal(204, (await _router.HandleAsync("POST", "/shell/open", """{"url":"https://pubmed.ncbi.nlm.nih.gov/19996770/"}""")).Status);
        Assert.Equal("https://pubmed.ncbi.nlm.nih.gov/19996770/", Assert.Single(_shell.Opened).AbsoluteUri);
        Assert.Equal(400, (await _router.HandleAsync("POST", "/shell/open", """{"url":"file:///data/evidencefit-data.json"}""")).Status);
        Assert.Single(_shell.Opened);
    }

    [Fact]
    public async Task Licence_texts_are_served_only_when_listed_in_the_index()
    {
        var index = await _router.HandleAsync("GET", "/licenses", null);
        Assert.True(index.Status == 200, index.Body);
        Assert.Contains("Apache-2.0", index.Body);
        var text = await _router.HandleAsync("GET", "/licenses/Apache-2.0.txt", null);
        Assert.Equal(200, text.Status);
        Assert.Contains("Apache License", text.Body);
        Assert.Equal(200, (await _router.HandleAsync("GET", "/licenses/dotnet-LICENSE.txt", null)).Status);
        Assert.Equal(404, (await _router.HandleAsync("GET", "/licenses/..%2Fevidence.json", null)).Status);
        Assert.Equal(404, (await _router.HandleAsync("GET", "/licenses/README.md", null)).Status);
    }

    /// <summary>
    /// Every request the screens make (src/evidencefit.client/src/api/client.ts) must have a route on the phone,
    /// except the developer's /admin pages, which exist only in the workbench.
    /// </summary>
    [Fact]
    public void Every_client_path_has_a_route()
    {
        var client = File.ReadAllText(Path.Combine(RepoRoot(), "src", "evidencefit.client", "src", "api", "client.ts"));
        var calls = ClientCall().Matches(client)
            .Select(m => (Method: m.Groups["m"].Value switch { "get" => "GET", "post" => "POST", "put" => "PUT", "patch" => "PATCH", _ => "DELETE" },
                Path: m.Groups["p"].Value))
            .Where(c => !c.Path.StartsWith("/admin"))
            .ToList();
        Assert.True(calls.Count > 25, $"Only {calls.Count} client calls found: has client.ts changed shape?");

        var routes = _router.Routes.ToList();
        foreach (var (method, path) in calls)
        {
            // "${u}" is a value; "next${day...}" and "?limit=50" are query strings, which routes ignore.
            var segments = path.Split('?')[0].Trim('/').Split('/')
                .Select(s => s.StartsWith("${") ? "{}" : s.Split("${")[0]).ToArray();
            var found = routes.Any(r =>
            {
                var parts = r.Template.Split('/');
                return r.Method == method && parts.Length == segments.Length &&
                       parts.Zip(segments).All(x => x.Second == "{}" ? x.First.StartsWith('{') : x.First == x.Second);
            });
            Assert.True(found, $"No phone route for {method} {path} (add it to AppRequestRouter.BuildRoutes)");
        }
    }

    [GeneratedRegex(@"\b(?<m>get|post|put|patch|del)(?:<[^(]*?>)?\(\s*['`](?<p>/[^'`]*)['`]")]
    private static partial Regex ClientCall();

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "EvidenceFit.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("EvidenceFit.slnx not found above the test folder.");
    }

    /// <summary>The phone's shell: records opened links, and reads packaged files from the repository's licenses folder.</summary>
    private sealed class FakeShell : IAppShell
    {
        public List<Uri> Opened { get; } = [];

        public Task OpenLinkAsync(Uri uri)
        {
            Opened.Add(uri);
            return Task.CompletedTask;
        }

        public async Task<string?> ReadPackagedTextAsync(string relativePath)
        {
            // Separators converted: the test folder may be a long "\\?\" path, which does not accept "/".
            var path = Path.Combine(RepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? await File.ReadAllTextAsync(path) : null;
        }
    }
}
