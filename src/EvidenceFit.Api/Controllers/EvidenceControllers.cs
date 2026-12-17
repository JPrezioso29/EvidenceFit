using EvidenceFit.Api.Contracts;
using EvidenceFit.Api.Access;
using EvidenceFit.Core.Evidence;
using EvidenceFit.Infrastructure.PubMed;
using EvidenceFit.Infrastructure.Stores;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceFit.Api.Controllers;

public sealed record SourceWithTrust(Source Source, TrustDecision Trust);

/// <param name="Review">Where the claim is in its re-review schedule (ADR-016).</param>
public sealed record ClaimWithStatus(Claim Claim, bool IsSupported, string? Reason, IReadOnlyList<CitationView> TrustedCitations, IReadOnlyList<ExcludedCitation> ExcludedCitations, ReviewStatus Review);

/// <summary>Shared rule validation for user and developer rules.</summary>
internal static class Rules
{
    public static async Task<(SourceRule? Rule, string? Error)> BuildAsync(RuleInput input, RuleScope scope, string? userId, string createdBy, IEvidenceStore store, CancellationToken ct)
    {
        var value = input.Value.Trim();
        switch (input.Target)
        {
            case RuleTarget.Source when await store.GetSourceAsync(value, ct) is null:
                return (null, "Unknown source id.");
            case RuleTarget.EvidenceType when !Enum.TryParse<EvidenceType>(value, ignoreCase: true, out _):
                return (null, $"Evidence type must be one of: {string.Join(", ", Enum.GetNames<EvidenceType>())}.");
            case RuleTarget.Domain:
                value = value.ToLowerInvariant().Replace("https://", "").Replace("http://", "").TrimEnd('/');
                if (value.StartsWith("www.")) value = value[4..];
                if (value.Contains('/') || !value.Contains('.')) return (null, "Enter a domain such as example.com.");
                break;
        }

        return (new SourceRule
        {
            Scope = scope,
            UserId = userId,
            Target = input.Target,
            Value = value,
            Action = input.Action,
            Reason = input.Reason.Trim(),
            CreatedBy = createdBy,
        }, null);
    }
}

/// <summary>
/// The user's view of the evidence base: every source with whether it is trusted FOR THIS USER and why, every
/// claim with whether it is currently usable, and the user's own whitelist/blacklist rules.
/// </summary>
[ApiController]
[Route("api/profiles/{userId}/evidence")]
public sealed class EvidenceController(IEvidenceStore store, IProfileStore profiles) : ControllerBase
{
    [HttpGet("sources")]
    public async Task<IEnumerable<SourceWithTrust>> Sources(string userId, CancellationToken ct)
    {
        var ctx = await store.LoadContextAsync(userId, ct);
        return ctx.Sources.OrderBy(s => s.Title).Select(s => new SourceWithTrust(s, ctx.Trust(s)));
    }

    [HttpGet("claims")]
    public async Task<IEnumerable<ClaimWithStatus>> Claims(string userId, CancellationToken ct)
    {
        var ctx = await store.LoadContextAsync(userId, ct);
        return ctx.Claims.Where(c => c.Status != ClaimStatus.Retired).OrderBy(c => c.Id).Select(c =>
        {
            var check = ctx.Check(c.Id);
            return new ClaimWithStatus(c, check.IsSupported, check.Reason, check.TrustedCitations, check.ExcludedCitations, ctx.ReviewOf(c));
        });
    }

    [HttpGet("rules")]
    public Task<List<SourceRule>> UserRules(string userId, CancellationToken ct) => store.UserRulesAsync(userId, ct);

    [HttpPost("rules")]
    public async Task<ActionResult<SourceRule>> AddRule(string userId, RuleInput input, CancellationToken ct)
    {
        if (await profiles.GetAsync(userId, ct) is null) return NotFound();
        var (rule, error) = await Rules.BuildAsync(input, RuleScope.User, userId, $"user:{userId}", store, ct);
        if (rule is null) return ValidationProblem(error);
        await store.InsertRuleAsync(rule, ct);
        return rule;
    }

    [HttpDelete("rules/{ruleId}")]
    public async Task<IActionResult> DeleteRule(string userId, string ruleId, CancellationToken ct) =>
        await store.DeleteRuleAsync(ruleId, RuleScope.User, userId, ct) ? NoContent() : NotFound();
}

/// <summary>
/// Developer-only endpoints: import and verify sources, global whitelist/blacklist, and claim review.
/// Only in the developer's workbench, which grants the Admin role to its own pages (Access/AccessSetup.cs, ADR-022).
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = AppRoles.Admin)]
[DeveloperOnly] // evidence is edited in the developer's workbench and ships with each app release (ADR-020)
public sealed class AdminController(IEvidenceStore store, SourceIngestionService ingestion, IAdjustmentStore adjustments) : ControllerBase
{
    /// <summary>Recorded on imports, rules and approvals: the email of the developer who made the change.</summary>
    private string Developer => User.Identity?.Name ?? "developer";

    // ----- Sources -----

    /// <summary>All sources with their trust under GLOBAL rules only (what a user with no rules of their own gets).</summary>
    [HttpGet("sources")]
    public async Task<IEnumerable<SourceWithTrust>> Sources(CancellationToken ct)
    {
        var ctx = await store.LoadContextAsync(null, ct);
        return ctx.Sources.OrderByDescending(s => s.AddedAtUtc).Select(s => new SourceWithTrust(s, ctx.Trust(s)));
    }

    [HttpPost("sources/pubmed")]
    public Task<ImportResult> ImportPubMed(PubMedImportInput input, CancellationToken ct) =>
        ingestion.ImportPmidsAsync(input.Pmids, Developer, ct);

    [HttpPost("sources/pubmed-search")]
    public Task<ImportResult> SearchPubMed(PubMedSearchInput input, CancellationToken ct) =>
        ingestion.SearchAndImportAsync(input.Term, input.MaxResults, input.ReviewsOnly, Developer, ct);

    [HttpPost("sources/verify")]
    public Task<VerificationReport> Verify(CancellationToken ct) => ingestion.VerifyAllAsync(ct);

    /// <summary>
    /// Adds a non-PubMed source (for example a government guideline page). It is only marked Verified if the
    /// developer confirms they checked it; like every new source, it is untrusted until whitelisted.
    /// </summary>
    [HttpPost("sources/web")]
    public async Task<ActionResult<Source>> AddWebSource(WebSourceInput input, CancellationToken ct)
    {
        var source = new Source
        {
            Kind = SourceKind.Web,
            Url = input.Url.Trim(),
            Title = input.Title.Trim(),
            Authors = input.Authors.Trim(),
            Journal = input.Publisher.Trim(),
            Year = input.Year,
            EvidenceType = input.EvidenceType,
            Verification = input.DeveloperVerified ? VerificationStatus.Verified : VerificationStatus.Unverified,
            VerifiedAtUtc = input.DeveloperVerified ? DateTime.UtcNow : null,
            VerificationNote = input.DeveloperVerified ? "Checked manually by the developer." : "Awaiting manual check.",
            AddedBy = Developer,
        };
        await store.InsertSourceAsync(source, ct);
        return source;
    }

    // ----- Global rules -----

    [HttpGet("rules")]
    public Task<List<SourceRule>> GlobalRules(CancellationToken ct) => store.GlobalRulesAsync(ct);

    [HttpPost("rules")]
    public async Task<ActionResult<SourceRule>> AddRule(RuleInput input, CancellationToken ct)
    {
        var (rule, error) = await Rules.BuildAsync(input, RuleScope.Global, null, Developer, store, ct);
        if (rule is null) return ValidationProblem(error);
        await store.InsertRuleAsync(rule, ct);
        return rule;
    }

    /// <summary>
    /// Deletes a global rule. Lifting a blacklist re-checks the sources it covered right away, because verification
    /// skips developer-blacklisted sources (ADR-018) and their stored status may be out of date.
    /// </summary>
    [HttpDelete("rules/{ruleId}")]
    public async Task<IActionResult> DeleteRule(string ruleId, CancellationToken ct)
    {
        var rule = (await store.GlobalRulesAsync(ct)).FirstOrDefault(r => r.Id == ruleId);
        if (rule is null || !await store.DeleteRuleAsync(ruleId, RuleScope.Global, null, ct)) return NotFound();
        if (rule.Action == RuleAction.Blacklist)
            await ingestion.VerifyMatchingAsync(rule, ct);
        return NoContent();
    }

    // ----- Claims -----

    [HttpGet("claims")]
    public async Task<IEnumerable<ClaimWithStatus>> Claims(CancellationToken ct)
    {
        var ctx = await store.LoadContextAsync(null, ct);
        return ctx.Claims.OrderBy(c => c.Id).Select(c =>
        {
            var check = ctx.Check(c.Id);
            return new ClaimWithStatus(c, check.IsSupported, check.Reason, check.TrustedCitations, check.ExcludedCitations, ctx.ReviewOf(c));
        });
    }

    /// <summary>
    /// Creates or replaces a claim. Every cited source must exist. Saving with status Approved records who approved
    /// it and when; any edit to an approved claim is a new review. Every save is kept as a numbered revision.
    /// </summary>
    [HttpPut("claims/{id}")]
    public async Task<ActionResult<Claim>> UpsertClaim(string id, ClaimInput input, CancellationToken ct)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z0-9][a-z0-9.-]{2,80}$"))
            return ValidationProblem("Claim ids are lower-case words separated by dots or dashes, for example nutrition.protein.build.");
        foreach (var c in input.Citations)
            if (await store.GetSourceAsync(c.SourceId, ct) is null)
                return ValidationProblem($"Unknown source id '{c.SourceId}'.");

        var existing = await store.GetClaimAsync(id, ct);
        var approved = input.Status == ClaimStatus.Approved;
        var claim = new Claim
        {
            Id = id,
            Topic = input.Topic,
            Statement = input.Statement.Trim(),
            Parameters = new(input.Parameters),
            ParameterNotes = string.IsNullOrWhiteSpace(input.ParameterNotes) ? null : input.ParameterNotes.Trim(),
            Citations = input.Citations.Select(c => new ClaimCitation { SourceId = c.SourceId, Locator = c.Locator.Trim() }).ToList(),
            Status = input.Status,
            ReviewedBy = approved ? Developer : null,
            ReviewedAtUtc = approved ? DateTime.UtcNow : null,
            ReviewSearchTerm = string.IsNullOrWhiteSpace(input.ReviewSearchTerm) ? null : input.ReviewSearchTerm.Trim(),
            // An approval is a fresh review, which settles the newer papers found so far.
            NewerEvidence = approved ? [] : existing?.NewerEvidence ?? [],
        };
        return await store.SaveClaimAsync(claim, Developer, existing is null ? ClaimChange.Created : ClaimChange.Edited, input.Note, ct);
    }

    /// <summary>
    /// Records that a developer re-read an approved claim and its sources (and any newer reviews listed on it) and
    /// it still stands, unchanged. This restarts its review schedule and is kept as a revision with the note.
    /// If the claim needs changing instead, save the edit, which counts as a review too.
    /// </summary>
    [HttpPost("claims/{id}/re-review")]
    public async Task<ActionResult<Claim>> ReReview(string id, ReReviewInput input, CancellationToken ct)
    {
        var claim = await store.GetClaimAsync(id, ct);
        if (claim is null) return NotFound();
        if (claim.Status != ClaimStatus.Approved) return ValidationProblem("Only approved claims are re-reviewed. Save the claim as Approved instead.");
        claim.ReviewedBy = Developer;
        claim.ReviewedAtUtc = DateTime.UtcNow;
        claim.NewerEvidence = [];
        return await store.SaveClaimAsync(claim, Developer, ClaimChange.ReReviewed, input.Note.Trim(), ct);
    }

    /// <summary>The claim's approval record: every saved version, newest first.</summary>
    [HttpGet("claims/{id}/revisions")]
    public async Task<ActionResult<List<ClaimRevision>>> Revisions(string id, CancellationToken ct) =>
        await store.GetClaimAsync(id, ct) is null ? NotFound() : await store.RevisionsAsync(id, ct);

    // ----- User feedback -----

    /// <summary>Free-text notes users left with their adjustment requests, for the developer to act on.</summary>
    [HttpGet("notes")]
    public Task<List<Core.Training.AdjustmentRequest>> Notes(CancellationToken ct) => adjustments.NotesAsync(ct);
}
