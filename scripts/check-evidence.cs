#:project ../src/EvidenceFit.Infrastructure/EvidenceFit.Infrastructure.csproj
#:property PublishAot=false
// The release's evidence gate (docs/DECISIONS.md, ADR-026). No person reviews the research (ADR-019), so this check
// stands between the evidence and a release. A .NET 10 file-based program:
//
//   dotnet run scripts/check-evidence.cs -- [evidence.json]
//
// With a file: checks that bundle (the one scripts/export-evidence.ps1 writes and the release ships). Without one,
// or when the file does not exist: checks the seed evidence compiled into the app, which is what ships then.
// Fails (exit code 1) when any claim the app uses is missing or would be withheld from users: no trusted citation,
// a retracted or flagged source, a citation to a source that is not in the bundle, or a blacklisted source.
// Withholding is safe at run time (no answer rather than a wrong one), but a release should not ship that way
// unnoticed.

using System.Reflection;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.Stores.Local;

var path = args.Length > 0 ? args[0] : null;
var bundle = path is not null && File.Exists(path) ? EvidenceBundle.Read(path) : EvidenceBundle.FromSeed();
Console.WriteLine(path is not null && File.Exists(path)
    ? $"Checking {Path.GetFullPath(path)} (exported {bundle.ExportedAtUtc:yyyy-MM-dd})"
    : "No evidence file: checking the seed evidence compiled into the app.");

var context = new EvidenceContext(bundle.Sources, bundle.Claims, bundle.GlobalRules, []);
var problems = new List<string>();

// Every claim the engines read (ClaimKeys) must be present and usable.
var keys = typeof(ClaimKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
    .Where(f => f.IsLiteral && f.FieldType == typeof(string))
    .Select(f => (string)f.GetRawConstantValue()!)
    .ToList();
foreach (var key in keys)
{
    var check = context.Check(key);
    if (!check.IsSupported) problems.Add($"{key}: would be withheld ({check.Reason ?? "no reason given"})");
}

// Every approved claim must cite only sources that are in the bundle.
var sourceIds = bundle.Sources.Select(s => s.Id).ToHashSet();
foreach (var claim in bundle.Claims.Where(c => c.Status == ClaimStatus.Approved))
    foreach (var citation in claim.Citations.Where(c => !sourceIds.Contains(c.SourceId)))
        problems.Add($"{claim.Id}: cites {citation.SourceId}, which is not in the bundle");

Console.WriteLine($"{keys.Count} claims used by the app, {bundle.Claims.Count} claims and {bundle.Sources.Count} sources in the bundle.");
if (problems.Count == 0)
{
    Console.WriteLine("Evidence check passed.");
    return 0;
}
Console.Error.WriteLine($"Evidence check failed ({problems.Count}):");
foreach (var p in problems) Console.Error.WriteLine("  " + p);
return 1;
