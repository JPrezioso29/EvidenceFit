using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Api.Tests;

/// <summary>
/// A new release must open the data file an earlier release wrote, with nothing lost, and an older release must
/// never rewrite a newer file (ADR-026). DataFiles/ holds one file per release, as that release wrote it; when a
/// release changes the file's format, add its file here and to <see cref="Releases"/>. Each test starts the app
/// on its own copy, as a person upgrading would.
/// </summary>
[Trait("Category", "Database")]
public sealed class DataFileUpgradeTests
{
    public static TheoryData<string> Releases => new() { "data-0.1.0.json" };

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "DataFiles", name);

    /// <summary>Starts the app with <paramref name="fileText"/> as its data file and runs <paramref name="test"/>.</summary>
    private static async Task WithAppOnAsync(string fileText, Func<HttpClient, ApiFactory, Task> test)
    {
        var app = new ApiFactory();
        Directory.CreateDirectory(app.DataDirectory);
        await File.WriteAllTextAsync(Path.Combine(app.DataDirectory, LocalDataFile.FileName), fileText);
        await ((IAsyncLifetime)app).InitializeAsync();
        try
        {
            await test(app.CreateClient(), app);
        }
        finally
        {
            await ((IAsyncLifetime)app).DisposeAsync();
        }
    }

    [Theory, MemberData(nameof(Releases))]
    public async Task A_data_file_from_an_earlier_release_opens_with_everything_in_it(string release)
    {
        await WithAppOnAsync(await File.ReadAllTextAsync(Fixture(release)), async (client, app) =>
        {
            var settings = await client.GetFromJsonAsync<JsonElement>("/api/account/settings");
            var id = settings.GetProperty("activeProfileId").GetString()!;
            var profile = await client.GetFromJsonAsync<JsonElement>($"/api/profiles/{id}");
            Assert.Equal("Sample Lifter", profile.GetProperty("displayName").GetString());
            Assert.Equal("dark", settings.GetProperty("theme").GetString());

            // The plan, its change history, the logged workout and the unsaved draft all come back, and the app
            // can work out the next session from them.
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/profiles/{id}/plan")).StatusCode);
            Assert.Single(await client.GetFromJsonAsync<JsonElement[]>($"/api/profiles/{id}/plan/adjustments") ?? []);
            Assert.Single(await client.GetFromJsonAsync<JsonElement[]>($"/api/profiles/{id}/workouts") ?? []);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/profiles/{id}/workouts/draft")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/profiles/{id}/workouts/next")).StatusCode);

            // A change is saved in this version's format, and nothing else is lost.
            (await client.PostAsJsonAsync($"/api/profiles/{id}/guidance/bodyweight", new { weightKg = 64.5 }))
                .EnsureSuccessStatusCode();
            var saved = JsonNode.Parse(app.DataFileText())!;
            Assert.Equal(PersonalData.CurrentFormat, (int)saved["formatVersion"]!);
            Assert.Equal(2, saved["bodyweight"]!.AsArray().Count);
            Assert.Single(saved["sourceRules"]!.AsArray());
        });
    }

    [Fact]
    public async Task A_data_file_from_a_newer_release_is_refused_and_left_untouched()
    {
        var newer = JsonNode.Parse(await File.ReadAllTextAsync(Fixture("data-0.1.0.json")))!;
        newer["formatVersion"] = PersonalData.CurrentFormat + 1;
        newer["somethingNew"] = "a field this version does not know";
        var text = newer.ToJsonString();

        await WithAppOnAsync(text, async (client, app) =>
        {
            var response = await client.GetAsync("/api/profiles");
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("newer version", await response.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Conflict,
                (await client.PatchAsJsonAsync("/api/account/settings", new { theme = "light" })).StatusCode);
            Assert.Equal(text, app.DataFileText());
        });
    }

    [Fact]
    public async Task A_file_written_before_settings_and_drafts_existed_opens_with_the_defaults()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"evidencefit-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var old = JsonNode.Parse(await File.ReadAllTextAsync(Fixture("data-0.1.0.json")))!.AsObject();
            old.Remove("settings");
            old.Remove("workoutDrafts");
            await File.WriteAllTextAsync(Path.Combine(dir, LocalDataFile.FileName), old.ToJsonString());

            var file = new LocalDataFile(Options.Create(new LocalOptions { DataDirectory = dir }), NullLogger<LocalDataFile>.Instance);
            var data = await file.ReadAsync(d => d);
            Assert.Single(data.Profiles);
            Assert.Equal("system", data.Settings.Theme);
            Assert.Empty(data.WorkoutDrafts);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
