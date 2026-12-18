namespace EvidenceFit.Core.Evidence;

public enum ClaimTopic { Training, Progression, Nutrition, Recovery, Supplements }

/// <summary>
/// Review state of a claim. Only <see cref="Approved"/> claims can be used by the engines.
/// New claims start as <see cref="Draft"/>, so nothing reaches users until it is saved as approved on the Developer
/// page. No human checks the research itself (ADR-019): claims are written and checked against PubMed by an AI.
/// </summary>
public enum ClaimStatus { Draft, Approved, Retired }

/// <summary>
/// A single reviewed statement of evidence, for example "a daily protein intake of 1.6-2.2 g/kg supports muscle gain".
///
/// Claims are the ONLY place advice comes from. The engines (plan generator, progression, nutrition)
/// never contain hard-coded numbers: they read <see cref="Parameters"/> from an approved claim, and only after
/// <see cref="EvidenceContext.Check"/> has confirmed the claim still has at least one trusted citation.
/// Stored in the MongoDB collection <c>claims</c>; <see cref="Id"/> is a stable, human-readable key.
/// </summary>
public sealed class Claim
{
    /// <summary>Stable key such as <c>nutrition.protein.build</c>. Engines refer to claims by this key (see <see cref="ClaimKeys"/>).</summary>
    public string Id { get; set; } = "";
    public ClaimTopic Topic { get; set; }

    /// <summary>Plain-language paraphrase of what the cited sources say. Shown to users.</summary>
    public string Statement { get; set; } = "";

    /// <summary>Numbers the engines use, for example <c>minGPerKg = 1.6</c>.</summary>
    public Dictionary<string, double> Parameters { get; set; } = new();

    /// <summary>
    /// Honest note on how the parameters relate to the sources, required whenever a number is the app's
    /// operational choice within a cited range rather than a figure the source states directly.
    /// </summary>
    public string? ParameterNotes { get; set; }

    public List<ClaimCitation> Citations { get; set; } = new();
    public ClaimStatus Status { get; set; } = ClaimStatus.Draft;
    /// <summary>Who last approved or re-reviewed the claim, and when. Every earlier version is in <see cref="ClaimRevision"/>.</summary>
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }

    /// <summary>Increases by one with every saved change; matches <see cref="ClaimRevision.Version"/>.</summary>
    public int Version { get; set; }

    /// <summary>
    /// Optional PubMed query for this claim's topic. The daily check searches it for reviews and guidelines
    /// published after <see cref="ReviewedAtUtc"/> and lists them in <see cref="NewerEvidence"/>.
    /// </summary>
    public string? ReviewSearchTerm { get; set; }

    /// <summary>Newer reviews found by the daily check, for the developer to read. Cleared by a re-review.</summary>
    public List<NewerEvidence> NewerEvidence { get; set; } = new();
}

/// <summary>Points a claim at a source, with where in the source the support is found.</summary>
public sealed class ClaimCitation
{
    public string SourceId { get; set; } = "";

    /// <summary>Where the support is, for example "Abstract, Conclusions".</summary>
    public string Locator { get; set; } = "";
}
