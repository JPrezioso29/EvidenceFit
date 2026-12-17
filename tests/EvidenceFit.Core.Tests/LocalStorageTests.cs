using EvidenceFit.Core.Evidence;
using EvidenceFit.Core.Training;
using EvidenceFit.Infrastructure.Seed;
using EvidenceFit.Infrastructure.Stores.Local;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EvidenceFit.Core.Tests;

/// <summary>The installed app's storage (ADR-020): data safety first.</summary>
public sealed class LocalStorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "evidencefit-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private LocalDataFile NewFile() => new(Options.Create(new LocalOptions { DataDirectory = _dir }), NullLogger<LocalDataFile>.Instance);

    private static UserProfile Profile(string name = "Test") => new() { DisplayName = name, OwnerId = "local", BirthYear = 1990, BodyweightKg = 80 };

    [Fact]
    public async Task Saved_data_survives_a_restart()
    {
        await new LocalProfileStore(NewFile()).InsertAsync(Profile("Alex"));
        var reopened = await new LocalProfileStore(NewFile()).ListForOwnerAsync("local");
        Assert.Equal("Alex", Assert.Single(reopened).DisplayName);
        Assert.False(File.Exists(Path.Combine(_dir, LocalDataFile.FileName + ".tmp")), "The temporary file must be swapped in, not left behind.");
    }

    [Fact]
    public async Task Changing_an_object_that_was_read_does_not_change_stored_data()
    {
        var file = NewFile();
        var store = new LocalProfileStore(file);
        var p = Profile("Before");
        await store.InsertAsync(p);
        var read = await store.GetAsync(p.Id);
        read!.DisplayName = "Changed without saving";
        Assert.Equal("Before", (await store.GetAsync(p.Id))!.DisplayName);
    }

    [Fact]
    public async Task An_unreadable_file_is_kept_and_the_newest_backup_is_loaded()
    {
        var store = new LocalProfileStore(NewFile());
        await store.InsertAsync(Profile("Saved yesterday"));
        await store.InsertAsync(Profile("Second save makes the daily backup"));
        File.WriteAllText(Path.Combine(_dir, LocalDataFile.FileName), "{ this is not json");

        var recovered = await new LocalProfileStore(NewFile()).ListForOwnerAsync("local");

        Assert.Contains(recovered, p => p.DisplayName == "Saved yesterday");
        Assert.Single(Directory.GetFiles(_dir, "evidencefit-data.unreadable-*.json"));
    }

    [Fact]
    public async Task An_unreadable_file_with_no_backup_is_never_overwritten()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, LocalDataFile.FileName), "{ broken");
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LocalProfileStore(NewFile()).ListForOwnerAsync("local"));
        Assert.Equal("{ broken", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "evidencefit-data.unreadable-*.json"))));
    }

    [Fact]
    public async Task Restoring_keeps_a_copy_of_what_it_replaced()
    {
        var file = NewFile();
        await new LocalProfileStore(file).InsertAsync(Profile("Current"));
        await file.ReplaceAllAsync(new PersonalData { Profiles = [Profile("From backup")] });

        Assert.Equal("From backup", Assert.Single(await new LocalProfileStore(NewFile()).ListForOwnerAsync("local")).DisplayName);
        Assert.Single(Directory.GetFiles(Path.Combine(_dir, "backups"), "before-restore-*.json"));
    }

    [Fact]
    public async Task A_backup_from_a_newer_app_version_is_refused()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => NewFile().ReplaceAllAsync(new PersonalData { FormatVersion = PersonalData.CurrentFormat + 1 }));
    }

    [Fact]
    public async Task Plans_get_increasing_versions_and_only_the_newest_is_active()
    {
        var plans = new LocalPlanStore(NewFile());
        await plans.SaveNewVersionAsync(new TrainingPlan { UserId = "p1" });
        await plans.SaveNewVersionAsync(new TrainingPlan { UserId = "p1" });
        var history = await plans.HistoryAsync("p1");
        Assert.Equal([2, 1], history.Select(p => p.Version));
        Assert.Equal([true, false], history.Select(p => p.IsActive));
        Assert.Equal(2, (await plans.GetActiveAsync("p1"))!.Version);
    }

    [Fact]
    public async Task Deleting_a_profile_removes_all_of_its_data_in_one_save()
    {
        var file = NewFile();
        var p = Profile();
        await new LocalProfileStore(file).InsertAsync(p);
        await new LocalPlanStore(file).SaveNewVersionAsync(new TrainingPlan { UserId = p.Id });
        await new LocalWorkoutStore(file).InsertAsync(new WorkoutLog { UserId = p.Id });

        await new LocalPersonalDataStore(file).DeleteProfileAsync(p.Id);

        Assert.Null(await new LocalPersonalDataStore(NewFile()).ExportProfileAsync(p.Id));
        Assert.Empty(await new LocalWorkoutStore(NewFile()).RecentAsync(p.Id, 10));
    }

    [Fact]
    public async Task Shipped_evidence_is_read_only_but_check_results_are_kept_on_the_device()
    {
        var file = NewFile();
        var options = Options.Create(new LocalOptions { DataDirectory = _dir, EvidenceFile = Path.Combine(_dir, "missing-evidence.json") });
        var store = new LocalEvidenceStore(new LocalEvidence(options, file, NullLogger<LocalEvidence>.Instance), file, Options.Create(new ReviewPolicy()));

        await Assert.ThrowsAsync<NotSupportedException>(() => store.InsertRuleAsync(new SourceRule { Scope = RuleScope.Global }));

        var source = (await store.GetSourceAsync(SeedSources.Acsm2009))!;
        source.Verification = VerificationStatus.Retracted;
        await store.ReplaceSourceAsync(source);

        var reopened = new LocalEvidenceStore(new LocalEvidence(options, NewFile(), NullLogger<LocalEvidence>.Instance), NewFile(), Options.Create(new ReviewPolicy()));
        Assert.Equal(VerificationStatus.Retracted, (await reopened.GetSourceAsync(SeedSources.Acsm2009))!.Verification);
        // And the safety rule still holds on the device: a claim citing it is withheld.
        Assert.False((await reopened.LoadContextAsync(null)).Check(ClaimKeys.TrainingRest).IsSupported);
    }

    [Fact]
    public async Task Seed_evidence_answers_claims_without_any_server()
    {
        var file = NewFile();
        var options = Options.Create(new LocalOptions { DataDirectory = _dir, EvidenceFile = Path.Combine(_dir, "missing-evidence.json") });
        var store = new LocalEvidenceStore(new LocalEvidence(options, file, NullLogger<LocalEvidence>.Instance), file, Options.Create(new ReviewPolicy()));
        var ctx = await store.LoadContextAsync(null);
        Assert.All(SeedClaims.All, c => Assert.True(ctx.Check(c.Id).IsSupported, c.Id));
    }

    [Fact]
    public async Task An_exported_evidence_file_is_read_back_whole_and_used_instead_of_the_seed()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "evidence.json");
        var bundle = EvidenceBundle.FromSeed();
        bundle.Claims.RemoveAll(c => c.Id == ClaimKeys.TrainingRest); // so the file is distinguishable from the seed
        await File.WriteAllBytesAsync(path, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(bundle, LocalJson.Options));

        var file = NewFile();
        var options = Options.Create(new LocalOptions { DataDirectory = _dir, EvidenceFile = path });
        var store = new LocalEvidenceStore(new LocalEvidence(options, file, NullLogger<LocalEvidence>.Instance), file, Options.Create(new ReviewPolicy()));
        var ctx = await store.LoadContextAsync(null);

        Assert.Equal(SeedSources.All.Count, (await store.ListSourcesAsync()).Count);
        Assert.False(ctx.Check(ClaimKeys.TrainingRest).IsSupported); // not in the file: no answer
        Assert.True(ctx.Check(ClaimKeys.TrainingVolume).IsSupported);
    }
}
