using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EvidenceFit.Infrastructure.Stores;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Api.Tests;

/// <summary>
/// ADR-025: everything the person changes is in the data file as soon as they change it, so it is there the next
/// time the app opens with no backup step. Each test reads the file with a new <see cref="LocalDataFile"/>, as
/// the app does when it starts again.
/// </summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class SavedAsYouGoTests(ApiFactory api)
{
    private PersonalData ReopenedFile() =>
        new LocalDataFile(Options.Create(new LocalOptions { DataDirectory = api.DataDirectory }), NullLogger<LocalDataFile>.Instance)
            .ReadAsync(d => d).GetAwaiter().GetResult();

    [Fact]
    public async Task Settings_are_saved_to_the_data_file_and_survive_a_restart()
    {
        var client = api.CreateClient();
        var id = await ApiFactory.ProfileWithDataAsync(client, "Settings");

        var patch = await client.PatchAsJsonAsync("/api/account/settings",
            new { activeProfileId = id, theme = "dark", barWeight = new Dictionary<string, double> { ["Kg"] = 15 } });
        patch.EnsureSuccessStatusCode();

        var settings = ReopenedFile().Settings;
        Assert.Equal(id, settings.ActiveProfileId);
        Assert.Equal("dark", settings.Theme);
        Assert.Equal(15, settings.BarWeight["Kg"]);

        // Only what is sent changes.
        (await client.PatchAsJsonAsync("/api/account/settings", new { theme = "light" })).EnsureSuccessStatusCode();
        settings = ReopenedFile().Settings;
        Assert.Equal(("light", id, 15.0), (settings.Theme, settings.ActiveProfileId, settings.BarWeight["Kg"]));
    }

    [Fact]
    public async Task Bad_settings_are_refused_and_an_unknown_profile_is_not_remembered()
    {
        var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync("/api/account/settings", new { theme = "pink" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync("/api/account/settings",
            new { barWeight = new Dictionary<string, double> { ["Kg"] = 500 } })).StatusCode);

        var saved = await (await client.PatchAsJsonAsync("/api/account/settings", new { activeProfileId = "no-such-profile" }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<AppSettings>();
        Assert.Null(saved!.ActiveProfileId);
    }

    [Fact]
    public async Task Unsaved_workout_entries_survive_a_restart_and_go_when_the_workout_is_saved()
    {
        var client = api.CreateClient();
        var id = await ApiFactory.ProfileWithDataAsync(client, "Draft");
        var next = await client.GetFromJsonAsync<JsonElement>($"/api/profiles/{id}/workouts/next");
        var exerciseId = next.GetProperty("exercises")[0].GetProperty("exerciseId").GetString()!;

        (await client.PutAsJsonAsync($"/api/profiles/{id}/workouts/draft", new
        {
            planId = next.GetProperty("planId").GetString(),
            dayIndex = next.GetProperty("dayIndex").GetInt32(),
            sets = new Dictionary<string, object[]> { [exerciseId] = [new { weight = "62.5", reps = "8", rir = "2" }] },
        })).EnsureSuccessStatusCode();

        var draft = Assert.Single(ReopenedFile().WorkoutDrafts, d => d.UserId == id);
        Assert.Equal("62.5", draft.Sets[exerciseId][0].Weight);
        var served = await client.GetFromJsonAsync<WorkoutDraft>($"/api/profiles/{id}/workouts/draft");
        Assert.Equal("8", served!.Sets[exerciseId][0].Reps);

        // Saving the workout replaces the draft.
        (await client.PostAsJsonAsync($"/api/profiles/{id}/workouts", new
        {
            dayIndex = next.GetProperty("dayIndex").GetInt32(),
            exercises = new[] { new { exerciseId, sets = new[] { new { weightKg = 62.5, reps = 8, rir = 2 } } } },
        })).EnsureSuccessStatusCode();
        Assert.DoesNotContain(ReopenedFile().WorkoutDrafts, d => d.UserId == id);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync($"/api/profiles/{id}/workouts/draft")).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_profile_removes_its_draft_and_forgets_it_as_the_active_profile()
    {
        var client = api.CreateClient();
        var id = await ApiFactory.ProfileWithDataAsync(client, "Gone");
        (await client.PatchAsJsonAsync("/api/account/settings", new { activeProfileId = id })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/profiles/{id}/workouts/draft", new { planId = "p", dayIndex = 0, sets = new { } })).EnsureSuccessStatusCode();

        (await client.DeleteAsync($"/api/profiles/{id}")).EnsureSuccessStatusCode();
        var file = ReopenedFile();
        Assert.DoesNotContain(file.WorkoutDrafts, d => d.UserId == id);
        Assert.NotEqual(id, file.Settings.ActiveProfileId);
    }
}
