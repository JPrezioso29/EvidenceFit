using System.Net;
using System.Net.Http.Json;
using EvidenceFit.Api;
using EvidenceFit.Api.Access;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;

namespace EvidenceFit.Api.Tests;

/// <summary>
/// The installed app's API (ADR-020, ADR-022): no MongoDB, and only the window holding this launch's secret
/// gets in. No database needed, so these run everywhere.
/// </summary>
public sealed class DesktopModeTests : IAsyncLifetime
{
    private const string Token = "test-launch-token-0123456789";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "evidencefit-desktop-" + Guid.NewGuid().ToString("N"));
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Launch:Token"] = Token,
            ["Local:DataDirectory"] = _dir,
            ["Local:EvidenceFile"] = Path.Combine(_dir, "no-bundle.json"), // use the compiled-in seed evidence
            ["Evidence:VerifyOnStartup"] = "false",
            ["Evidence:ReverifyEveryHours"] = "0",
        });
        builder.WebHost.UseTestServer();
        _app = EvidenceFitApp.Build(builder, AppMode.Desktop);
        await _app.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private HttpClient Client(bool withCookie)
    {
        var client = _app.GetTestClient();
        client.BaseAddress = new Uri("http://127.0.0.1/");
        if (withCookie) client.DefaultRequestHeaders.Add("Cookie", $"{LaunchTokenHandler.CookieName}={Token}");
        return client;
    }

    [Fact]
    public async Task The_launch_url_sets_the_cookie_and_drops_the_secret_from_the_address()
    {
        var res = await Client(false).GetAsync($"/?launch={Token}");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/", res.Headers.Location?.OriginalString);
        var cookie = Assert.Single(res.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith($"{LaunchTokenHandler.CookieName}={Token}", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_wrong_secret_sets_no_cookie()
    {
        var res = await Client(false).GetAsync("/?launch=guess");
        Assert.False(res.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Without_the_secret_data_is_refused()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(false).GetAsync("/api/profiles")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Client(false).GetAsync("/api/account/me")).StatusCode);
    }

    [Fact]
    public async Task Another_host_name_is_refused_even_with_the_secret()
    {
        var client = Client(true);
        client.BaseAddress = new Uri("http://attacker.example/");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/profiles")).StatusCode);
    }

    [Fact]
    public async Task With_the_secret_the_window_is_the_local_owner()
    {
        var me = await Client(true).GetFromJsonAsync<AccountViewDto>("/api/account/me");
        Assert.True(me!.IsDesktopApp);
        Assert.False(me.IsAdmin);
        Assert.Equal("local", me.Id);
    }

    [Fact]
    public async Task Developer_page_and_sign_in_do_not_exist()
    {
        var client = Client(true);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/account/login", new { email = "a@b.c", password = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/admin/claims")).StatusCode);
    }

    [Fact]
    public async Task A_profile_and_plan_are_saved_to_the_file_and_advice_cites_sources()
    {
        var client = Client(true);
        var created = await client.PostAsJsonAsync("/api/profiles", ApiFactory.NewProfile("Desk"));
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<IdDto>())!.Id;

        var plan = await client.PostAsync($"/api/profiles/{id}/plan/generate", null);
        plan.EnsureSuccessStatusCode();
        Assert.Contains("citations", await plan.Content.ReadAsStringAsync());
        Assert.True(File.Exists(Path.Combine(_dir, "evidencefit-data.json")));

        var info = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/account/data");
        Assert.Equal(1, info.GetProperty("profiles").GetInt32());
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, info.GetProperty("lastSavedUtc").ValueKind);

        var backup = await client.GetStringAsync("/api/account/backup");
        Assert.Contains("\"Desk\"", backup);
    }

    [Fact]
    public async Task Licences_are_readable_without_the_secret_and_only_listed_files_are_served()
    {
        var client = Client(false);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/licenses")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/licenses/Apache-2.0.txt")).StatusCode);
        // EvidenceFit's own notice (ADR-023).
        Assert.Contains("Copyright 2026 JPrezioso29", await client.GetStringAsync("/api/licenses/NOTICE.txt"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/licenses/index.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/licenses/..%2F..%2Fevidencefit.desktop.json")).StatusCode);
    }

    [Fact]
    public async Task Restoring_a_backup_or_a_website_export_replaces_the_data_and_keeps_a_copy()
    {
        var client = Client(true);
        (await client.PostAsJsonAsync("/api/profiles", ApiFactory.NewProfile("Before"))).EnsureSuccessStatusCode();
        var backup = await client.GetByteArrayAsync("/api/account/backup");
        (await client.PostAsJsonAsync("/api/profiles", ApiFactory.NewProfile("After backup"))).EnsureSuccessStatusCode();

        Assert.Equal(1, await RestoreAsync(client, backup));
        Assert.Equal(["Before"], (await client.GetFromJsonAsync<List<NameDto>>("/api/profiles"))!.Select(p => p.DisplayName));
        Assert.Single(Directory.GetFiles(Path.Combine(_dir, "backups"), "before-restore-*.json"));

        // A website "Download my data" file: profiles belong to an account there, and to this device after.
        var website = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            exportedAtUtc = DateTime.UtcNow, email = "someone@example.test", accountCreatedAtUtc = DateTime.UtcNow,
            profiles = new[] { new { profile = new { id = "p-web", ownerId = "website-account", displayName = "From website", birthYear = 1990, bodyweightKg = 80, heightCm = 180 },
                plans = Array.Empty<object>(), workouts = Array.Empty<object>(), bodyweight = Array.Empty<object>(), adjustments = Array.Empty<object>(), sourceRules = Array.Empty<object>() } },
        });
        Assert.Equal(1, await RestoreAsync(client, website));
        var restored = (await client.GetFromJsonAsync<List<NameDto>>("/api/profiles"))!;
        Assert.Equal("From website", Assert.Single(restored).DisplayName);

        var bad = new MultipartFormDataContent { { new ByteArrayContent("not json"u8.ToArray()), "file", "x.json" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/account/restore", bad)).StatusCode);
    }

    [Fact]
    public async Task Only_web_addresses_can_be_opened_in_the_browser()
    {
        var client = Client(true);
        foreach (var url in new[] { "file:///C:/Windows/System32/calc.exe", "C:\\Windows\\notepad.exe", "javascript:alert(1)", "ms-settings:" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/shell/open", new { url })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(false).PostAsJsonAsync("/api/shell/open", new { url = "https://pubmed.ncbi.nlm.nih.gov/" })).StatusCode);
    }

    private static async Task<int> RestoreAsync(HttpClient client, byte[] file)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "backup.json" } };
        var res = await client.PostAsync("/api/account/restore", form);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("profiles").GetInt32();
    }

    private sealed record NameDto(string Id, string DisplayName);
    private sealed record AccountViewDto(string Id, bool IsAdmin, bool IsDesktopApp);
    private sealed record IdDto(string Id);
}
