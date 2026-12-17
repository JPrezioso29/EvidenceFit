namespace EvidenceFit.Core.Evidence;

/// <summary>What a rule matches on.</summary>
public enum RuleTarget
{
    /// <summary>One specific source, by <see cref="Source.Id"/>.</summary>
    Source,
    /// <summary>Every source published in a journal (case-insensitive exact match).</summary>
    Journal,
    /// <summary>Every source whose URL is on a web domain, for example <c>example.com</c>.</summary>
    Domain,
    /// <summary>Every source of a study design, for example <c>NarrativeReview</c>.</summary>
    EvidenceType
}

public enum RuleAction { Whitelist, Blacklist }

/// <summary>Global rules are set by the developer for everyone; user rules apply to one profile only.</summary>
public enum RuleScope { Global, User }

/// <summary>
/// A whitelist or blacklist entry. Rules never edit sources; they are evaluated on every request by
/// <see cref="TrustEvaluator"/>, so adding or removing a rule changes advice immediately.
/// Stored in the MongoDB collection <c>sourceRules</c>.
/// </summary>
public sealed class SourceRule
{
    public string Id { get; set; } = Ids.New();
    public RuleScope Scope { get; set; }

    /// <summary>Set only when <see cref="Scope"/> is <see cref="RuleScope.User"/>.</summary>
    public string? UserId { get; set; }

    public RuleTarget Target { get; set; }
    public string Value { get; set; } = "";
    public RuleAction Action { get; set; }
    public string Reason { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool Matches(Source source) => Target switch
    {
        RuleTarget.Source => string.Equals(source.Id, Value, StringComparison.Ordinal),
        RuleTarget.Journal => string.Equals(source.Journal.Trim(), Value.Trim(), StringComparison.OrdinalIgnoreCase),
        RuleTarget.Domain => source.GetDomain() is { Length: > 0 } d
                             && (d == Value.Trim().ToLowerInvariant() || d.EndsWith("." + Value.Trim().ToLowerInvariant())),
        RuleTarget.EvidenceType => string.Equals(source.EvidenceType.ToString(), Value.Trim(), StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    public string Describe() => $"{Scope.ToString().ToLowerInvariant()} {Action.ToString().ToLowerInvariant()} on {Target} \"{Value}\"";
}
