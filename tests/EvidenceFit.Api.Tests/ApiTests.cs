using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Mongo;
using EvidenceFit.Infrastructure.Seed;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace EvidenceFit.Api.Tests;

/// <summary>Sign-in, default deny, and the one-account-cannot-reach-another rule, through real HTTP and MongoDB.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class SecurityTests(ApiFactory api)
{
    [Theory]
    [InlineData("/api/profiles")]
    [InlineData("/api/exercises")]
    [InlineData("/api/admin/claims")]
    [InlineData("/api/account/export")]
    public async Task Data_endpoints_require_sign_in(string path)
    {
        var response = await api.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_is_empty_when_signed_out()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await api.CreateClient().GetAsync("/api/account/me")).StatusCode);
    }

    [Fact]
    public async Task One_account_cannot_read_or_change_another_accounts_profile()
    {
        var alice = await api.SignedInAsync();
        var bob = await api.SignedInAsync();
        var id = await ApiFactory.ProfileWithDataAsync(alice);

        Assert.Empty(await bob.GetFromJsonAsync<JsonElement[]>("/api/profiles") ?? []);
        foreach (var path in new[] { "", "/plan", "/plan/history", "/workouts", "/workouts/next", "/workouts/progress", "/guidance", "/evidence/rules" })
            Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/profiles/{id}{path}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutAsJsonAsync($"/api/profiles/{id}", ApiFactory.NewProfile("Hijack"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/profiles/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/profiles/{id}/plan/generate", null)).StatusCode);

        // Alice still has everything.
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/profiles/{id}")).StatusCode);
    }

    [Fact]
    public async Task Developer_pages_need_the_admin_role()
    {
        var user = await api.SignedInAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/admin/claims")).StatusCode);

        var admin = await api.SignedInAsync(ApiFactory.AdminEmail);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/admin/claims")).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        var email = $"lock-{Guid.NewGuid():N}@example.test";
        await api.SignedInAsync(email);
        var client = api.CreateClient();
        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/account/login", new { email, password = "wrong wrong wrong" });

        var right = await client.PostAsJsonAsync("/api/account/login", new { email, password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.TooManyRequests, right.StatusCode);
    }

    [Fact]
    public async Task Plan_adjustments_keep_the_profile_owner()
    {
        // Regression: adjustments once saved a copy of the profile without its owner, locking the owner out.
        var client = await api.SignedInAsync();
        var id = await ApiFactory.ProfileWithDataAsync(client);
        (await client.PostAsJsonAsync($"/api/profiles/{id}/plan/adjustments", new { type = "ChangeDaysPerWeek", daysPerWeek = 4 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/profiles/{id}")).StatusCode);
    }
}

/// <summary>Export and permanent deletion (ADR-014), checked behind the API in every collection.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class PersonalDataTests(ApiFactory api)
{
    [Fact]
    public async Task Export_contains_every_kind_of_data_and_no_secrets()
    {
        var client = await api.SignedInAsync();
        await ApiFactory.ProfileWithDataAsync(client);
        var json = await client.GetStringAsync("/api/account/export");
        var profile = JsonDocument.Parse(json).RootElement.GetProperty("profiles")[0];

        foreach (var part in new[] { "plans", "workouts", "bodyweight", "adjustments", "sourceRules" })
            Assert.True(profile.GetProperty(part).GetArrayLength() > 0, $"Export has no {part}.");
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Deleting_a_profile_leaves_nothing_behind_in_any_collection()
    {
        var client = await api.SignedInAsync();
        var id = await ApiFactory.ProfileWithDataAsync(client);
        Assert.NotEmpty(await api.DocumentsReferencingAsync(id));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/profiles/{id}")).StatusCode);

        Assert.Empty(await api.DocumentsReferencingAsync(id));
    }

    [Fact]
    public async Task Deleting_the_account_needs_the_password_and_removes_everything()
    {
        var email = $"gone-{Guid.NewGuid():N}@example.test";
        var client = await api.SignedInAsync(email);
        var id = await ApiFactory.ProfileWithDataAsync(client);
        var accountId = (await client.GetFromJsonAsync<JsonElement>("/api/account/me")).GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/account/delete", new { password = "not the password" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/account/delete", new { password = ApiFactory.Password })).StatusCode);

        Assert.Empty(await api.DocumentsReferencingAsync(id));
        Assert.Empty(await api.DocumentsReferencingAsync(accountId));
        var login = await api.CreateClient().PostAsJsonAsync("/api/account/login", new { email, password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }
}

/// <summary>Evidence rules that depend on what is stored: retractions and seeding.</summary>
[Collection("api"), Trait("Category", "Database")]
public sealed class EvidenceStorageTests(ApiFactory api)
{
    [Fact]
    public async Task A_retracted_source_withholds_the_claims_that_cite_it()
    {
        var client = await api.SignedInAsync();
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
        var admin = await api.SignedInAsync(ApiFactory.AdminEmail);
        var revisions = await admin.GetFromJsonAsync<JsonElement[]>($"/api/admin/claims/{ClaimKeys.TrainingRest}/revisions");
        var first = Assert.Single(revisions!);
        Assert.Equal(1, first.GetProperty("version").GetInt32());
        Assert.Equal(ClaimChange.Seeded, first.GetProperty("change").GetString());
    }

    [Fact]
    public async Task Every_save_and_re_review_is_kept_with_who_and_when()
    {
        var admin = await api.SignedInAsync(ApiFactory.AdminEmail);
        var id = $"test.claim-{Guid.NewGuid():N}"[..30];

        (await admin.PutAsJsonAsync($"/api/admin/claims/{id}", Input("First wording of the test claim.", "Draft"))).EnsureSuccessStatusCode();
        // Re-review needs an approved claim.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/claims/{id}/re-review", new { note = "Checked the source again." })).StatusCode);
        (await admin.PutAsJsonAsync($"/api/admin/claims/{id}", Input("Second wording of the test claim.", "Approved", "Reworded"))).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync($"/api/admin/claims/{id}/re-review", new { note = "Re-read the source; unchanged." })).EnsureSuccessStatusCode();

        var revisions = await admin.GetFromJsonAsync<JsonElement[]>($"/api/admin/claims/{id}/revisions") ?? throw new Xunit.Sdk.XunitException("No revisions returned.");
        Assert.Equal([3, 2, 1], revisions.Select(r => r.GetProperty("version").GetInt32()));
        Assert.Equal([ClaimChange.ReReviewed, ClaimChange.Edited, ClaimChange.Created], revisions.Select(r => r.GetProperty("change").GetString()));
        Assert.All(revisions, r => Assert.Equal(ApiFactory.AdminEmail, r.GetProperty("changedBy").GetString()));
        // Old versions keep exactly what they said.
        Assert.Equal("First wording of the test claim.", revisions[2].GetProperty("snapshot").GetProperty("statement").GetString());
        Assert.Equal("Re-read the source; unchanged.", revisions[0].GetProperty("note").GetString());

        var claims = await admin.GetFromJsonAsync<JsonElement[]>("/api/admin/claims");
        var mine = claims!.Single(c => c.GetProperty("claim").GetProperty("id").GetString() == id);
        Assert.Equal("Current", mine.GetProperty("review").GetProperty("state").GetString());
        Assert.Equal(3, mine.GetProperty("claim").GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Users_cannot_see_the_approval_record()
    {
        var user = await api.SignedInAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync($"/api/admin/claims/{ClaimKeys.TrainingRest}/revisions")).StatusCode);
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
