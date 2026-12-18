using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Infrastructure.Seed;

/// <summary>
/// The starting evidence base: 29 peer-reviewed sources. Every PMID, title, journal and year below was checked
/// against PubMed esummary on the date noted beside it (2026-12-16 or 2026-12-18), and every claim that cites them (see <see cref="SeedClaims"/>) was
/// checked against the paper's abstract. The startup verification job re-checks titles against PubMed.
/// Source ids are "pmid-{PMID}" so they are stable and readable.
/// </summary>
public static class SeedSources
{
    public static readonly DateTime VerifiedOn = new(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);

    public const string SchoenfeldVolume2017 = "pmid-27433992";
    public const string MortonProtein2018 = "pmid-28698222";
    public const string IssnProtein2017 = "pmid-28642676";
    public const string SchoenfeldFrequency2016 = "pmid-27102172";
    public const string SchoenfeldLoad2017 = "pmid-28834797";
    public const string HelmsRir2016 = "pmid-27531969";
    public const string ZourdosRir2016 = "pmid-26049792";
    public const string Acsm2009 = "pmid-19204579";
    public const string IssnCreatine2017 = "pmid-28615996";
    public const string SchoenfeldRest2016 = "pmid-26605807";
    public const string RefaloFailure2023 = "pmid-36334240";
    public const string IrakiOffseason2019 = "pmid-31247944";
    public const string HelmsContestPrep2014 = "pmid-24864135";
    public const string WatsonSleep2015 = "pmid-26039963";
    public const string Mifflin1990 = "pmid-2305711";

    // Added 2026-12-16 for stall handling (checked against PubMed esummary and abstracts the same day).
    public const string KassianoVariation2022 = "pmid-35438660";
    public const string ColemanDeload2024 = "pmid-38274324";
    public const string BellDeloadDelphi2023 = "pmid-37730925";

    // Added 2026-12-16 for warm-ups, cardio alongside lifting, and lifters aged 65+ (checked against PubMed the same day).
    public const string FradkinWarmUp2010 = "pmid-19996770";
    public const string BehmStretching2016 = "pmid-26642915";
    public const string SchumannConcurrent2022 = "pmid-34757594";
    public const string WilsonConcurrent2012 = "pmid-22002517";
    public const string BordeOlderAdults2015 = "pmid-26420238";
    public const string NscaOlderAdults2019 = "pmid-31343601";

    // Added 2026-12-18 for the menstrual cycle, aerobic activity for health, and free weights vs machines
    // (checked against PubMed esummary and abstracts the same day).
    public const string McNultyMenstrual2020 = "pmid-32661839";
    public const string ThompsonMenstrualRt2020 = "pmid-31677121";
    public const string Who2020 = "pmid-33239350";
    public const string HaugenFreeWeights2023 = "pmid-37582807";
    public const string HeidelFreeWeights2022 = "pmid-34609100";

    public static IReadOnlyList<Source> All { get; } =
    [
        S("27433992", "Dose-response relationship between weekly resistance training volume and increases in muscle mass: A systematic review and meta-analysis.",
            "Schoenfeld BJ, Ogborn D, Krieger JW", "J Sports Sci", 2017, "10.1080/02640414.2016.1210197", EvidenceType.MetaAnalysis),
        S("28698222", "A systematic review, meta-analysis and meta-regression of the effect of protein supplementation on resistance training-induced gains in muscle mass and strength in healthy adults.",
            "Morton RW, Murphy KT, McKellar SR, et al.", "Br J Sports Med", 2018, "10.1136/bjsports-2017-097608", EvidenceType.MetaAnalysis),
        S("28642676", "International Society of Sports Nutrition Position Stand: protein and exercise.",
            "Jäger R, Kerksick CM, Campbell BI, et al.", "J Int Soc Sports Nutr", 2017, "10.1186/s12970-017-0177-8", EvidenceType.PositionStand),
        S("27102172", "Effects of Resistance Training Frequency on Measures of Muscle Hypertrophy: A Systematic Review and Meta-Analysis.",
            "Schoenfeld BJ, Ogborn D, Krieger JW", "Sports Med", 2016, "10.1007/s40279-016-0543-8", EvidenceType.MetaAnalysis),
        S("28834797", "Strength and Hypertrophy Adaptations Between Low- vs. High-Load Resistance Training: A Systematic Review and Meta-analysis.",
            "Schoenfeld BJ, Grgic J, Ogborn D, et al.", "J Strength Cond Res", 2017, "10.1519/JSC.0000000000002200", EvidenceType.MetaAnalysis),
        S("27531969", "Application of the Repetitions in Reserve-Based Rating of Perceived Exertion Scale for Resistance Training.",
            "Helms ER, Cronin J, Storey A, et al.", "Strength Cond J", 2016, "10.1519/SSC.0000000000000218", EvidenceType.NarrativeReview),
        S("26049792", "Novel Resistance Training-Specific Rating of Perceived Exertion Scale Measuring Repetitions in Reserve.",
            "Zourdos MC, Klemp A, Dolan C, et al.", "J Strength Cond Res", 2016, "10.1519/JSC.0000000000001049", EvidenceType.ValidationStudy),
        S("19204579", "American College of Sports Medicine position stand. Progression models in resistance training for healthy adults.",
            "American College of Sports Medicine", "Med Sci Sports Exerc", 2009, "10.1249/MSS.0b013e3181915670", EvidenceType.PositionStand),
        S("28615996", "International Society of Sports Nutrition position stand: safety and efficacy of creatine supplementation in exercise, sport, and medicine.",
            "Kreider RB, Kalman DS, Antonio J, et al.", "J Int Soc Sports Nutr", 2017, "10.1186/s12970-017-0173-z", EvidenceType.PositionStand),
        S("26605807", "Longer Interset Rest Periods Enhance Muscle Strength and Hypertrophy in Resistance-Trained Men.",
            "Schoenfeld BJ, Pope ZK, Benik FM, et al.", "J Strength Cond Res", 2016, "10.1519/JSC.0000000000001272", EvidenceType.RandomizedControlledTrial),
        S("36334240", "Influence of Resistance Training Proximity-to-Failure on Skeletal Muscle Hypertrophy: A Systematic Review with Meta-analysis.",
            "Refalo MC, Helms ER, Trexler ET, et al.", "Sports Med", 2023, "10.1007/s40279-022-01784-y", EvidenceType.MetaAnalysis),
        S("31247944", "Nutrition Recommendations for Bodybuilders in the Off-Season: A Narrative Review.",
            "Iraki J, Fitschen P, Espinar S, et al.", "Sports (Basel)", 2019, "10.3390/sports7070154", EvidenceType.NarrativeReview),
        S("24864135", "Evidence-based recommendations for natural bodybuilding contest preparation: nutrition and supplementation.",
            "Helms ER, Aragon AA, Fitschen PJ", "J Int Soc Sports Nutr", 2014, "10.1186/1550-2783-11-20", EvidenceType.NarrativeReview),
        S("26039963", "Recommended Amount of Sleep for a Healthy Adult: A Joint Consensus Statement of the American Academy of Sleep Medicine and Sleep Research Society.",
            "Watson NF, Badr MS, Belenky G, et al.", "Sleep", 2015, "10.5665/sleep.4716", EvidenceType.ConsensusStatement),
        S("2305711", "A new predictive equation for resting energy expenditure in healthy individuals.",
            "Mifflin MD, St Jeor ST, Hill LA, et al.", "Am J Clin Nutr", 1990, "10.1093/ajcn/51.2.241", EvidenceType.ValidationStudy),
        S("35438660", "Does Varying Resistance Exercises Promote Superior Muscle Hypertrophy and Strength Gains? A Systematic Review.",
            "Kassiano W, Nunes JP, Costa B, et al.", "J Strength Cond Res", 2022, "10.1519/JSC.0000000000004258", EvidenceType.SystematicReview),
        S("38274324", "Gaining more from doing less? The effects of a one-week deload period during supervised resistance training on muscular adaptations.",
            "Coleman M, Burke R, Augustin F, et al.", "PeerJ", 2024, "10.7717/peerj.16777", EvidenceType.RandomizedControlledTrial),
        S("37730925", "Integrating Deloading into Strength and Physique Sports Training Programmes: An International Delphi Consensus Approach.",
            "Bell L, Strafford BW, Coleman M, et al.", "Sports Med Open", 2023, "10.1186/s40798-023-00633-0", EvidenceType.ConsensusStatement),
        S("19996770", "Effects of warming-up on physical performance: a systematic review with meta-analysis.",
            "Fradkin AJ, Zazryn TR, Smoliga JM", "J Strength Cond Res", 2010, "10.1519/JSC.0b013e3181c643a0", EvidenceType.MetaAnalysis),
        S("26642915", "Acute effects of muscle stretching on physical performance, range of motion, and injury incidence in healthy active individuals: a systematic review.",
            "Behm DG, Blazevich AJ, Kay AD, McHugh M", "Appl Physiol Nutr Metab", 2016, "10.1139/apnm-2015-0235", EvidenceType.SystematicReview),
        S("34757594", "Compatibility of Concurrent Aerobic and Strength Training for Skeletal Muscle Size and Function: An Updated Systematic Review and Meta-Analysis.",
            "Schumann M, Feuerbacher JF, Sünkeler M, et al.", "Sports Med", 2022, "10.1007/s40279-021-01587-7", EvidenceType.MetaAnalysis),
        S("22002517", "Concurrent training: a meta-analysis examining interference of aerobic and resistance exercises.",
            "Wilson JM, Marin PJ, Rhea MR, et al.", "J Strength Cond Res", 2012, "10.1519/JSC.0b013e31823a3e2d", EvidenceType.MetaAnalysis),
        S("26420238", "Dose-Response Relationships of Resistance Training in Healthy Old Adults: A Systematic Review and Meta-Analysis.",
            "Borde R, Hortobágyi T, Granacher U", "Sports Med", 2015, "10.1007/s40279-015-0385-9", EvidenceType.MetaAnalysis),
        S("31343601", "Resistance Training for Older Adults: Position Statement From the National Strength and Conditioning Association.",
            "Fragala MS, Cadore EL, Dorgo S, et al.", "J Strength Cond Res", 2019, "10.1519/JSC.0000000000003230", EvidenceType.PositionStand),
        S("32661839", "The Effects of Menstrual Cycle Phase on Exercise Performance in Eumenorrheic Women: A Systematic Review and Meta-Analysis.",
            "McNulty KL, Elliott-Sale KJ, Dolan E, et al.", "Sports Med", 2020, "10.1007/s40279-020-01319-3", EvidenceType.MetaAnalysis),
        S("31677121", "The Effect of the Menstrual Cycle and Oral Contraceptives on Acute Responses and Chronic Adaptations to Resistance Training: A Systematic Review of the Literature.",
            "Thompson B, Almarjawi A, Sculley D, Janse de Jonge X", "Sports Med", 2020, "10.1007/s40279-019-01219-1", EvidenceType.SystematicReview),
        // A WHO guideline: recorded as a position stand, the closest type (an official recommendation from a body).
        S("33239350", "World Health Organization 2020 guidelines on physical activity and sedentary behaviour.",
            "Bull FC, Al-Ansari SS, Biddle S, et al.", "Br J Sports Med", 2020, "10.1136/bjsports-2020-102955", EvidenceType.PositionStand),
        S("37582807", "Effect of free-weight vs. machine-based strength training on maximal strength, hypertrophy and jump performance - a systematic review and meta-analysis.",
            "Haugen ME, Vårvik FT, Larsen S, et al.", "BMC Sports Sci Med Rehabil", 2023, "10.1186/s13102-023-00713-4", EvidenceType.MetaAnalysis),
        S("34609100", "Machines and free weight exercises: a systematic review and meta-analysis comparing changes in muscle size, strength, and power.",
            "Heidel KA, Novak ZJ, Dankel SJ", "J Sports Med Phys Fitness", 2022, "10.23736/S0022-4707.21.12929-9", EvidenceType.MetaAnalysis),
    ];

    private static Source S(string pmid, string title, string authors, string journal, int year, string doi, EvidenceType type) => new()
    {
        Id = $"pmid-{pmid}",
        Kind = SourceKind.PubMed,
        Pmid = pmid,
        Doi = doi,
        Url = Source.PubMedUrl(pmid),
        Title = title,
        Authors = authors,
        Journal = journal,
        Year = year,
        EvidenceType = type,
        Verification = VerificationStatus.Verified,
        VerifiedAtUtc = VerifiedOn,
        VerificationNote = "Checked against PubMed esummary when the seed data was written.",
        AddedAtUtc = VerifiedOn,
        AddedBy = "seed",
    };
}
