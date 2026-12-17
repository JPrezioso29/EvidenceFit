using System.Net.Http.Json;
using EvidenceFit.Infrastructure.Mongo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace EvidenceFit.Api.Tests;

/// <summary>
/// Runs the developer's workbench in memory against a real MongoDB, in a database of its own that is dropped when
/// the test class finishes, with a data folder of its own for the test profiles. PubMed is never called
/// (verification off), so the tests need no network.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{

    public static string MongoUrl => Environment.GetEnvironmentVariable("EVIDENCEFIT_TEST_MONGO") ?? "mongodb://localhost:27017/?serverSelectionTimeoutMS=3000";
    public string DatabaseName { get; } = $"evidencefit_test_{Guid.NewGuid():N}";
    public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), $"evidencefit-test-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mongo:ConnectionString"] = MongoUrl,
            ["Mongo:Database"] = DatabaseName,
            ["Evidence:VerifyOnStartup"] = "false",
            ["Evidence:ReverifyEveryHours"] = "0",
            ["Local:DataDirectory"] = DataDirectory,
        }));
    }

    /// <summary>The test database, for checks that look behind the API.</summary>
    public IMongoDatabase Db => Services.GetRequiredService<MongoContext>().Database;

    public Task InitializeAsync()
    {
        // Starting the server runs the startup tasks (indexes and seed data) before any request.
        _ = Server;
        return Task.CompletedTask;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await new MongoClient(MongoUrl).DropDatabaseAsync(DatabaseName);
        await base.DisposeAsync();
        if (Directory.Exists(DataDirectory)) Directory.Delete(DataDirectory, recursive: true);
    }

    /// <summary>The data file's text, for checks that look behind the API.</summary>
    public string DataFileText() => File.ReadAllText(Services.GetRequiredService<EvidenceFit.Infrastructure.Stores.Local.LocalDataFile>().FilePath);

    /// <summary>The data file's text, or "" before anything was saved.</summary>
    public string DataFileTextOrEmpty()
    {
        var path = Services.GetRequiredService<EvidenceFit.Infrastructure.Stores.Local.LocalDataFile>().FilePath;
        return File.Exists(path) ? File.ReadAllText(path) : "";
    }

    public static object NewProfile(string name = "Test") => new
    {
        displayName = name, sex = "Male", birthYear = 1990, heightCm = 180, bodyweightKg = 80, experience = "Novice",
        goal = "BuildMuscle", daysPerWeek = 3, units = "Kg",
        availableEquipment = new[] { "Barbell", "Dumbbell", "Bench", "Cable", "Machine", "Bodyweight" },
    };

    /// <summary>Creates a profile with a plan, one workout, a bodyweight entry, a rule and a note.</summary>
    public static async Task<string> ProfileWithDataAsync(HttpClient client, string name = "Test")
    {
        var profile = await (await client.PostAsJsonAsync("/api/profiles", NewProfile(name))).EnsureSuccessStatusCode()
            .Content.ReadFromJsonAsync<JsonElementWrapper>();
        var id = profile!.Id;
        (await client.PostAsync($"/api/profiles/{id}/plan/generate", null)).EnsureSuccessStatusCode();
        var next = await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/profiles/{id}/workouts/next");
        var exerciseId = next.GetProperty("exercises")[0].GetProperty("exerciseId").GetString();
        (await client.PostAsJsonAsync($"/api/profiles/{id}/workouts", new
        {
            dayIndex = 0, exercises = new[] { new { exerciseId, sets = new[] { new { weightKg = 50, reps = 8, rir = 2 } } } },
        })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/profiles/{id}/guidance/bodyweight", new { dateUtc = "2026-12-16T00:00:00Z", weightKg = 80 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/profiles/{id}/evidence/rules", new { target = "Source", value = "pmid-19204579", action = "Blacklist", reason = "test rule" })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"/api/profiles/{id}/plan/adjustments", new { type = "Note", note = "a private note" })).EnsureSuccessStatusCode();
        return id;
    }

    /// <summary>Every document in every collection that mentions this id in a userId, ownerId or _id field.</summary>
    public async Task<List<string>> DocumentsReferencingAsync(string id)
    {
        var found = new List<string>();
        foreach (var name in await (await Db.ListCollectionNamesAsync()).ToListAsync())
        {
            var filter = new BsonDocument("$or", new BsonArray { new BsonDocument("userId", id), new BsonDocument("ownerId", id), new BsonDocument("_id", id) });
            var count = await Db.GetCollection<BsonDocument>(name).CountDocumentsAsync(filter);
            if (count > 0) found.Add($"{name}: {count}");
        }
        return found;
    }
}

public sealed record JsonElementWrapper(string Id);

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>;
