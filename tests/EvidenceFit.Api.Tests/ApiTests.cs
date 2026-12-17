using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Mongo;
using EvidenceFit.Infrastructure.Seed;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace EvidenceFit.Api.Tests;

/// <summary>
/// Who may use the developer's workbench (ADR-022): its own pages and programs on this PC, never another web site.
/// The test client sends no Sec-Fetch-Site header, like a program that is not a browser.
/// </summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class WorkbenchAccessTests(ApiFactory api)
{
    private async Task<HttpStatusCode> GetFrom(string site, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Sec-Fetch-Site", site);
        return (await api.CreateClient().SendAsync(request)).StatusCode;
    }

    [Theory]
    [InlineData("/api/profiles")]
    [InlineData("/api/account/backup")]
    [InlineData("/api/admin/claims")]
    public async Task Other_sites_are_refused_and_the_own_page_gets_in(string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await GetFrom("cross-site", path));
        // Another web app on localhost (a different port) is "same-site", not "same-origin".
        Assert.Equal(HttpStatusCode.Unauthorized, await GetFrom("same-site", path));
        Assert.Equal(HttpStatusCode.OK, await GetFrom("same-origin", path));
        Assert.Equal(HttpStatusCode.OK, await GetFrom("none", path));
    }

    [Fact]
    public async Task A_post_from_another_site_changes_nothing()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/profiles") { Content = JsonContent.Create(ApiFactory.NewProfile("Forged")) };
        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().SendAsync(request)).StatusCode);
        Assert.DoesNotContain("Forged", api.DataFileTextOrEmpty());
    }

    [Fact]
    public async Task Another_host_name_is_refused()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/profiles");
        request.Headers.Host = "evil.example";
        Assert.Equal(HttpStatusCode.BadRequest, (await api.CreateClient().SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task The_workbench_is_the_developer_and_has_no_sign_in()
    {
        var client = api.CreateClient();
        var me = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.True(me.GetProperty("isAdmin").GetBoolean());
        Assert.False(me.GetProperty("isDesktopApp").GetBoolean());
        foreach (var gone in new[] { "/api/account/login", "/api/account/register", "/api/account/delete" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(gone, new { email = "a@b.c", password = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/account/export")).StatusCode);
        // The link opener belongs to the installed app's window only.
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/shell/open", new { url = "https://example.org" })).StatusCode);
    }

    [Fact]
    public async Task Plan_adjustments_keep_the_profile_owner()
    {
        // Regression: adjustments once saved a copy of the profile without its owner, locking the owner out.
        var client = api.CreateClient();
        var id = await ApiFactory.ProfileWithDataAsync(client);
        (await client.PostAsJsonAsync($"/api/profiles/{id}/plan/adjustments", new { type = "ChangeDaysPerWeek", daysPerWeek = 4 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/profiles/{id}")).StatusCode);
    }
}

/// <summary>ADR-022: personal data, the developer's test profiles included, never goes into MongoDB.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class PersonalDataTests(ApiFactory api)
{
    [Fact]
    public async Task Profiles_and_their_data_and_rules_go_to_the_data_file_not_MongoDB()
    {
        var client = api.CreateClient();
        var id = await ApiFactory.ProfileWithDataAsync(client);

        Assert.Empty(await api.DocumentsReferencingAsync(id));
        Assert.Empty(await api.DocumentsReferencingAsync("local"));
        Assert.Contains(id, api.DataFileText());
        // The person's own blacklist rule is in the backup, and still applies to their advice.
        var backup = JsonDocument.Parse(await client.GetStringAsync("/api/account/backup")).RootElement;
        Assert.Contains(backup.GetProperty("sourceRules").EnumerateArray(), r => r.GetProperty("value").GetString() == "pmid-19204579");
        var rules = await client.GetFromJsonAsync<JsonElement>($"/api/profiles/{id}/evidence/rules");
        Assert.Contains("pmid-19204579", rules.GetRawText());
    }

    [Fact]
    public async Task Deleting_a_profile_leaves_nothing_behind()
    {
        var client = api.CreateClient();
        var id = await ApiFactory.ProfileWithDataAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/profiles/{id}")).StatusCode);
        Assert.DoesNotContain(id, api.DataFileText());
        Assert.Empty(await api.DocumentsReferencingAsync(id));
    }
}

/// <summary>Evidence rules that depend on what is stored: retractions and seeding.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class EvidenceStorageTests(ApiFactory api)
{
    [Fact]
    public async Task A_retracted_source_withholds_the_claims_that_cite_it()
    {
        var client = api.CreateClient();
        var id = await ApiFactory.ProfileWithDataAsync(client);
        var sources = api.Services.GetRequiredService<MongoContext>().Sources;
        // The rest claim cites only ACSM. Mark ACSM retracted, as the verification job would.
        await sources.UpdateOneAsync(s => s.Id == SeedSources.Acsm2009,
            Builders<Source>.Update.Set(s => s.Verification, VerificationStatus.Retracted));
        try
        {
            var claims = await client.GetFromJsonAsync<JsonElement[]>($"/api/profiles/{id}/evidence/claims");
            var rest = claims!.Single(c => c.GetProperty("claim").GetProperty("id").GetString() == ClaimKeys.TrainingRest);
            Assert.False(rest.GetProperty("isSupported").GetBoolean());
        }
        finally
        {
            await sources.UpdateOneAsync(s => s.Id == SeedSources.Acsm2009,
                Builders<Source>.Update.Set(s => s.Verification, VerificationStatus.Verified));
        }
    }

    [Fact]
    public async Task Seeding_again_inserts_nothing_and_keeps_developer_edits()
    {
        var claims = api.Services.GetRequiredService<MongoContext>().Claims;
        await claims.UpdateOneAsync(c => c.Id == ClaimKeys.RecoverySleep, Builders<Claim>.Update.Set(c => c.Status, ClaimStatus.Draft));
        try
        {
            var before = await claims.CountDocumentsAsync(FilterDefinition<Claim>.Empty);
            await api.Services.GetRequiredService<DatabaseSeeder>().SeedAsync(CancellationToken.None);
            Assert.Equal(before, await claims.CountDocumentsAsync(FilterDefinition<Claim>.Empty));
            Assert.Equal(ClaimStatus.Draft, (await claims.Find(c => c.Id == ClaimKeys.RecoverySleep).FirstAsync()).Status);
        }
        finally
        {
            await claims.UpdateOneAsync(c => c.Id == ClaimKeys.RecoverySleep, Builders<Claim>.Update.Set(c => c.Status, ClaimStatus.Approved));
        }
    }
}

/// <summary>The approval record (ADR-016): every save is a kept revision; re-review restarts the schedule.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class ApprovalRecordTests(ApiFactory api)
{
    private static object Input(string statement, string status, string? note = null) => new
    {
        topic = "Training", statement, parameters = new Dictionary<string, double>(), status, note,
        reviewSearchTerm = "resistance training test",
        citations = new[] { new { sourceId = SeedSources.Acsm2009, locator = "Abstract" } },
    };

    [Fact]
    public async Task Seed_claims_start_with_version_one()
    {
        var admin = api.CreateClient();
        var revisions = await admin.GetFromJsonAsync<JsonElement[]>($"/api/admin/claims/{ClaimKeys.TrainingRest}/revisions");
        var first = Assert.Single(revisions!);
        Assert.Equal(1, first.GetProperty("version").GetInt32());
        Assert.Equal(ClaimChange.Seeded, first.GetProperty("change").GetString());
    }

    [Fact]
    public async Task Every_save_and_re_review_is_kept_with_who_and_when()
    {
        var admin = api.CreateClient();
        var id = $"test.claim-{Guid.NewGuid():N}"[..30];

        (await admin.PutAsJsonAsync($"/api/admin/claims/{id}", Input("First wording of the test claim.", "Draft"))).EnsureSuccessStatusCode();
        // Re-review needs an approved claim.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/claims/{id}/re-review", new { note = "Checked the source again." })).StatusCode);
        (await admin.PutAsJsonAsync($"/api/admin/claims/{id}", Input("Second wording of the test claim.", "Approved", "Reworded"))).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/admin/claims/{id}/re-review", new { note = "Re-read the source; unchanged." })).EnsureSuccessStatusCode();

        var revisions = await admin.GetFromJsonAsync<JsonElement[]>($"/api/admin/claims/{id}/revisions") ?? throw new Xunit.Sdk.XunitException("No revisions returned.");
        Assert.Equal([3, 2, 1], revisions.Select(r => r.GetProperty("version").GetInt32()));
        Assert.Equal([ClaimChange.ReReviewed, ClaimChange.Edited, ClaimChange.Created], revisions.Select(r => r.GetProperty("change").GetString()));
        Assert.All(revisions, r => Assert.Equal("developer", r.GetProperty("changedBy").GetString()));
        // Old versions keep exactly what they said.
        Assert.Equal("First wording of the test claim.", revisions[2].GetProperty("snapshot").GetProperty("statement").GetString());
        Assert.Equal("Re-read the source; unchanged.", revisions[0].GetProperty("note").GetString());

        var claims = await admin.GetFromJsonAsync<JsonElement[]>("/api/admin/claims");
        var mine = claims!.Single(c => c.GetProperty("claim").GetProperty("id").GetString() == id);
        Assert.Equal("Current", mine.GetProperty("review").GetProperty("state").GetString());
        Assert.Equal(3, mine.GetProperty("claim").GetProperty("version").GetInt32());
    }
}

/// <summary>Databases from before revision history: claims without a version field get version 1 at startup.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class RevisionBackfillTests(ApiFactory api)
{
    [Fact]
    public async Task Claims_without_a_version_field_are_recorded_as_version_one()
    {
        var raw = api.Db.GetCollection<MongoDB.Bson.BsonDocument>("claims");
        var revisions = api.Services.GetRequiredService<MongoContext>().ClaimRevisions;
        await raw.UpdateOneAsync(new MongoDB.Bson.BsonDocument("_id", ClaimKeys.RecoverySleep), new MongoDB.Bson.BsonDocument("$unset", new MongoDB.Bson.BsonDocument("version", "")));
        await revisions.DeleteManyAsync(r => r.ClaimId == ClaimKeys.RecoverySleep);

        await api.Services.GetRequiredService<DatabaseSeeder>().SeedAsync(CancellationToken.None);

        var claim = await api.Services.GetRequiredService<MongoContext>().Claims.Find(c => c.Id == ClaimKeys.RecoverySleep).FirstAsync();
        Assert.Equal(1, claim.Version);
        Assert.Equal(1, await revisions.CountDocumentsAsync(r => r.ClaimId == ClaimKeys.RecoverySleep));
    }
}

/// <summary>ADR-018: verified reviews are trusted by study type, set up once per database.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class StudyTypeTrustTests(ApiFactory api)
{
    [Fact]
    public async Task Review_types_are_whitelisted_once_and_a_removed_rule_stays_removed()
    {
        var rules = api.Services.GetRequiredService<MongoContext>().SourceRules;
        var typeRules = await rules.Find(r => r.Scope == RuleScope.Global && r.Target == RuleTarget.EvidenceType && r.Action == RuleAction.Whitelist).ToListAsync();
        Assert.Equal(DatabaseSeeder.TrustedReviewTypes.Select(t => t.ToString()).Order(), typeRules.Select(r => r.Value).Order());

        var removed = typeRules.Single(r => r.Value == nameof(EvidenceType.PositionStand));
        await rules.DeleteOneAsync(r => r.Id == removed.Id);
        try
        {
            await api.Services.GetRequiredService<DatabaseSeeder>().SeedAsync(CancellationToken.None);
            Assert.False(await rules.Find(r => r.Target == RuleTarget.EvidenceType && r.Value == nameof(EvidenceType.PositionStand)).AnyAsync());
        }
        finally
        {
            await rules.InsertOneAsync(removed);
        }
    }
}
