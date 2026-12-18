# Evidence policy

## When is a source trusted?

`TrustEvaluator.Evaluate` decides, for one source and one user. The first matching row wins:

| # | Condition | Result |
|---|---|---|
| 1 | Source is not `Verified` (retracted, expression of concern, unverified, title mismatch with PubMed, or not found) | Not trusted, whatever any whitelist says |
| 2 | A **developer** blacklist rule matches | Not trusted (users cannot override) |
| 3 | A **user** blacklist rule matches | Not trusted for that user |
| 4 | A developer or user whitelist rule matches | Trusted |
| 5 | Nothing matches | Not trusted (sources are distrusted until whitelisted) |

Out of the box, three global rules trust PubMed-verified **meta-analyses, systematic reviews and position stands** by study type (ADR-018), so these need no one-by-one whitelisting. They are added once per database; a developer who removes one keeps it removed. Other types (narrative reviews, single trials, web pages) still need a whitelist rule. A paper only affects advice through a claim that cites it, and every claim is still reviewed.

Rules match by source id, journal (case-insensitive), web domain (including subdomains) or study type (for example `NarrativeReview`).

## When is a claim usable?

`EvidenceContext.Check`: the claim exists, its status is `Approved`, it is not overdue for re-review (see Approval record), none of its citations is retracted or under an expression of concern (see Verification), and at least one of its citations is trusted. Untrusted citations are dropped from what users see and listed as "Not used" with the reason.

## Adding evidence (developer workflow)

1. **Import.** On the Developer page, search PubMed (default: meta-analyses, systematic reviews and guidelines only) or import by PMID. New sources are verified but not trusted.
2. **Read** the paper. The abstract is a minimum; read the full text when the number you need is not in the abstract.
3. **Write the claim.** Use a stable id (`topic.subject.variant`). Rules:
   - The statement paraphrases what the source says. Don't copy text verbatim.
   - Every parameter is either stated by a source, or explained in `ParameterNotes` as the app's operational choice within what the sources support.
   - Each citation has a locator saying where the support is (for example "Abstract, Conclusions" or "Table 3").
   - Save it as `Draft` first.
4. **Whitelist** the sources you relied on.
5. **Approve** the claim. Users see it on their next request.

To use a new claim in an engine, add its key to `ClaimKeys`, read it through `EvidenceContext.Check`, and add a seed claim plus a test. `SeedDataTests` fails if any key in `ClaimKeys` has no approved seed claim.

## Verification

At startup (setting `Evidence:VerifyOnStartup`), every 24 hours after that (`Evidence:ReverifyEveryHours`, 0 turns it off) and on demand from the Developer page, every PubMed source is checked against PubMed (`SourceVerificationWorker`, `SourceIngestionService.VerifyAllAsync`):

1. **Retracted or flagged research** (checked first). PubMed's record shows the publication type "Retracted Publication", a "Retraction in" link, or an "Expression of concern in" link. A record that is itself a retraction notice counts as retracted. The source becomes `Retracted` or `ExpressionOfConcern`.
2. **Missing record.** `NotFound`.
3. **Title mismatch** after normalization (for example a mistyped PMID). `Mismatch`.

All of these make the source untrusted automatically. Retracted and flagged sources go further: **every claim that cites one is withheld entirely**, even if its other sources are fine, because the reviewer may have taken the numbers or the conclusion from the flagged paper. Users see "no answer" with the reason; the Developer page shows a warning listing the flagged papers and the claims to re-review. The claim comes back only when a developer removes the citation (or retires the claim). A title mismatch only drops that one citation, since it is a bookkeeping problem rather than doubt about the research.

**What is not checked:** sources the developer has blacklisted and that no claim cites. They can never be trusted, so checking them only costs PubMed requests. A blacklisted source a claim still cites is checked, because its retraction must withhold that claim. User blacklists skip nothing, because the source still serves every other user. When a developer removes a blacklist rule, the sources it covered are re-checked at once, so none is trusted on an out-of-date status.

Importing a retracted paper is allowed (so its status is visible) but it can never be trusted. If PubMed can't be reached, statuses are left unchanged and the error is reported. An outage never flips trust either way. Retractions are taken from PubMed only; papers outside PubMed (web sources) are not checked for retraction, which is one more reason they should be rare.

## Approval record and re-review

- Every save of a claim is kept forever in `claimRevisions`: the exact text, numbers and citations, who saved it, when, and an optional note. The Developer page shows this history per claim.
- **No human reviews the research** (ADR-019). The app runs on automatic checks, and says so to users on every page: the evidence summaries were written by an AI (Claude) from the cited PubMed abstracts and are not reviewed by a human expert.
- **Retractions** are handled automatically: every claim citing a retracted or flagged paper is withheld (see Verification).
- **Newer research**: each day the app searches PubMed for reviews and guidelines on each claim's topic (`ReviewSearchTerm`) added since the claim was written. The claim **stays in use**; every piece of advice built on it says "Newer reviews on this topic were published after this advice was written. They have not been compared with this advice" and lists the papers with PubMed links, so users can read them. The app never claims they will be reviewed.
- **New topics** are added only in development sessions (drafted by Claude from PubMed abstracts, as the existing ones were). Nothing new appears by itself.
- The Developer page's review tools (edit, "still stands", optional calendar `Evidence:Review:ReviewEveryMonths`, default 0) remain for a future team with time for them. Do not turn the calendar on without one: unreviewed claims would be withheld and the app would gradually stop advising.

## Seed evidence (verified 2026-12-16)

All 15 seed PMIDs, titles, journals and years were checked against PubMed esummary, and every seed claim was checked against the paper's abstract. The one exception is the sleep claim, whose recommendation (7 or more hours) is in the full-text consensus statement, not the PubMed abstract. Its locator says so.

Added 2026-12-18, checked the same way: the menstrual cycle (McNulty 2020 meta-analysis, Thompson 2020 systematic review), aerobic activity for health (WHO 2020 guidelines, recorded as a position stand) and free weights vs machines (Haugen 2023 and Heidel 2022 meta-analyses). None has operational numbers: the WHO minutes are stated in its abstract.

## Review list: claims with operational numbers

These claims contain numbers the sources support in direction or range but don't state exactly. Each one's `ParameterNotes` explains the choice. No human reviews them (ADR-019); they are listed so a development session revisits them first. Setting a claim to `Draft` makes the app give no answer for that piece of advice.

| Claim | Operational choice |
|---|---|
| `training.volume` | +4 weekly sets for an emphasized muscle (the meta-analysis supports more sets meaning more growth, without a figure) |
| `training.rep-range` | 6-10 reps for multi-joint and 8-12 for single-joint exercises (an app split of ACSM's 6-12 RM zone) |
| `training.proximity-to-failure` | Target of 1-3 reps in reserve |
| `training.rest` | 90 s (midpoint of ACSM's 1-2 min) |
| `training.rest.trained-compound` | 180 s from a trial in young trained men, applied to all intermediate and advanced lifters |
| `progression.load-increase` | Counting reps + RIR as the reps the lifter "can perform"; smallest step of at least 2% |
| `progression.autoregulation` | Reusing ACSM's 2-10% band for load reductions (the cited source gives no percentage) |
| `nutrition.protein.build` | Range combines Morton 2018's breakpoint (1.6) with Iraki 2019's upper end (2.2) |
| `nutrition.protein.per-meal.cut` | Pre/post-training meal amount shown as a general per-meal guide |
| `progression.stall-variation` | An exercise is "stalled" after 3 sessions without a heavier top set or more reps at the same load (the review defines no plateau); swap suggestions prefer different equipment for the same muscle |
| `training.warm-up` | 60 s per muscle is the split point of the stretching review's dose-response analysis, used as "keep static stretches under 60 s" |
| `training.concurrent-cardio` | "At least 3 hours apart" is the separation the 2022 meta-analysis compared, not a tested optimum; the two cited meta-analyses disagree on running, and the text says so |
| `training.older-adults` | Shown from age 65, the meta-analysis's inclusion criterion; no prescription numbers, because the dose-response data come from low-quality studies |
| `recovery.deload` | No numbers at all: a lighter week is only mentioned as an option, with the weak evidence stated, because the sources support no specific deload prescription |

## Things the app deliberately does not answer

- **Total daily calories from "activity level".** There's no reviewed source for activity multipliers, so the user enters their observed maintenance intake. Without it the app says no answer.
- **Calorie targets for fat loss.** The source gives a rate of loss (0.5-1%/week), not a calorie figure, so the app gives the rate and a trend check.
- **Starting weights.** The app calibrates from the first logged session instead of guessing.
- **Percentage load changes for body-weight-only exercises.**
- **Supplements other than creatine.** Deliberately out of scope for liability reasons, and because many products have questionable safety and efficacy evidence. Do not add supplement claims beyond creatine.
- **Separate training programs for older lifters.** People 65 and over get a cited note that resistance training works for them, and a pointer to the NSCA position statement, but no changed numbers: the dose-response evidence is low quality.
- **Cycle-based training programs.** Women get a cited note that research found no reason for a general rule, and are told to adjust to their own pattern; the app does not change sets or loads by cycle phase, because the evidence is trivial in size and mostly low quality. The note is not shown to male profiles, which the studies did not cover.
- **Injury-specific exercise swaps.** The app cites that free weights and machines build muscle equally, which supports swapping for equipment or preference, but gives no advice for pain or injury: that goes to a health professional.
- **Free-text requests,** for example about pain. They're saved for the developer; the user can remove the exercise themselves.
