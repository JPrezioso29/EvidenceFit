// TypeScript mirrors of the C# types the API returns. Property names are camelCase (System.Text.Json default)
// and enums are their C# names as strings (JsonStringEnumConverter). When you change a C# type, change it here too.

export type Sex = 'Male' | 'Female';
export type Experience = 'Novice' | 'Intermediate' | 'Advanced';
export type PhysiqueGoal = 'BuildMuscle' | 'LoseFat';
export type UnitSystem = 'Kg' | 'Lb';
export type Equipment = 'Barbell' | 'Dumbbell' | 'Cable' | 'Machine' | 'Bench' | 'PullUpBar' | 'Bodyweight';
export type Muscle =
  | 'Chest' | 'Back' | 'Shoulders' | 'Biceps' | 'Triceps'
  | 'Quads' | 'Hamstrings' | 'Glutes' | 'Calves' | 'Abs';

export const ALL_EQUIPMENT: Equipment[] = ['Barbell', 'Dumbbell', 'Cable', 'Machine', 'Bench', 'PullUpBar', 'Bodyweight'];
export const ALL_MUSCLES: Muscle[] = ['Chest', 'Back', 'Shoulders', 'Biceps', 'Triceps', 'Quads', 'Hamstrings', 'Glutes', 'Calves', 'Abs'];

// ---------- Evidence ----------

export interface CitationView {
  sourceId: string;
  title: string;
  authors: string;
  journal: string;
  year: number | null;
  url: string;
  pmid: string | null;
  doi: string | null;
  evidenceType: string;
  locator: string;
}

export interface ExcludedCitation {
  sourceId: string;
  title: string;
  reason: string;
}

/** Every piece of advice. hasAnswer=false means "no answer", with noAnswerReason explaining why. */
export interface Recommendation<T> {
  hasAnswer: boolean;
  value: T | null;
  summary: string;
  citations: CitationView[];
  excludedCitations: ExcludedCitation[];
  noAnswerReason: string | null;
  claimIds: string[];
  caveats: string[];
  /** Reviews published after the advice was written; nobody has compared them with it (ADR-019). */
  newerResearch: NewerEvidence[];
}

export type EvidenceType =
  | 'MetaAnalysis' | 'SystematicReview' | 'PositionStand' | 'ConsensusStatement'
  | 'RandomizedControlledTrial' | 'NarrativeReview' | 'ValidationStudy' | 'Other';
export const ALL_EVIDENCE_TYPES: EvidenceType[] = [
  'MetaAnalysis', 'SystematicReview', 'PositionStand', 'ConsensusStatement',
  'RandomizedControlledTrial', 'NarrativeReview', 'ValidationStudy', 'Other',
];

export interface Source {
  id: string;
  kind: 'PubMed' | 'Web';
  pmid: string | null;
  doi: string | null;
  url: string;
  title: string;
  authors: string;
  journal: string;
  year: number | null;
  evidenceType: EvidenceType;
  verification: VerificationStatus;
  verifiedAtUtc: string | null;
  verificationNote: string | null;
  addedAtUtc: string;
  addedBy: string;
}

export interface TrustDecision {
  isTrusted: boolean;
  reason: string;
  decidingRuleId: string | null;
}

export interface SourceWithTrust {
  source: Source;
  trust: TrustDecision;
}

export type ClaimTopic = 'Training' | 'Progression' | 'Nutrition' | 'Recovery' | 'Supplements';
export type ClaimStatus = 'Draft' | 'Approved' | 'Retired';

export interface Claim {
  id: string;
  topic: ClaimTopic;
  statement: string;
  parameters: Record<string, number>;
  parameterNotes: string | null;
  citations: { sourceId: string; locator: string }[];
  status: ClaimStatus;
  reviewedBy: string | null;
  reviewedAtUtc: string | null;
  /** Goes up by one with every saved change; each version is kept as a ClaimRevision. */
  version: number;
  /** PubMed query the daily check uses to look for newer reviews of this topic. */
  reviewSearchTerm: string | null;
  /** Reviews and guidelines published since the last review, found by the daily check. */
  newerEvidence: NewerEvidence[];
}

export interface NewerEvidence { pmid: string; title: string; year: number | null; foundAtUtc: string }

/** Re-review schedule (ADR-016): Due is still used, Overdue is withheld from users. */
export type ReviewState = 'Current' | 'Due' | 'Overdue' | 'NotApplicable';
export interface ReviewStatus { state: ReviewState; dueUtc: string | null; withheldFromUtc: string | null }

/** One kept version of a claim: the approval record. */
export interface ClaimRevision {
  id: string;
  claimId: string;
  version: number;
  change: string;
  changedBy: string;
  changedAtUtc: string;
  note: string | null;
  snapshot: Claim;
}

/** What the developer sends to save a claim. */
export interface ClaimInput {
  topic: ClaimTopic;
  statement: string;
  parameters: Record<string, number>;
  parameterNotes: string | null;
  citations: { sourceId: string; locator: string }[];
  status: ClaimStatus;
  reviewSearchTerm: string | null;
  /** Optional reason for the change, kept with the revision. */
  note: string | null;
}

export interface ClaimWithStatus {
  claim: Claim;
  isSupported: boolean;
  reason: string | null;
  trustedCitations: CitationView[];
  excludedCitations: ExcludedCitation[];
  review: ReviewStatus;
}

export type RuleTarget = 'Source' | 'Journal' | 'Domain' | 'EvidenceType';
export type RuleAction = 'Whitelist' | 'Blacklist';

export interface SourceRule {
  id: string;
  scope: 'Global' | 'User';
  userId: string | null;
  target: RuleTarget;
  value: string;
  action: RuleAction;
  reason: string;
  createdBy: string;
  createdAtUtc: string;
}

export interface RuleInput {
  target: RuleTarget;
  value: string;
  action: RuleAction;
  reason: string;
}

export interface ImportResult {
  imported: Source[];
  alreadyPresent: string[];
  notFound: string[];
}

export type VerificationStatus = 'Unverified' | 'Verified' | 'Mismatch' | 'NotFound' | 'Retracted' | 'ExpressionOfConcern';

/** Retracted papers and papers under an expression of concern: never used, and they withhold every claim citing them. */
export const isFlaggedResearch = (v: VerificationStatus) => v === 'Retracted' || v === 'ExpressionOfConcern';

export const verificationLabel = (v: VerificationStatus) =>
  v === 'ExpressionOfConcern' ? 'Expression of concern' : v === 'NotFound' ? 'Not found' : v;

export interface VerificationReport {
  checked: number;
  verified: number;
  mismatch: number;
  notFound: number;
  /** Retracted or under an expression of concern. */
  flagged: number;
  /** Titles that became flagged in this run. */
  newlyFlagged: string[];
  errors: string[];
  /** Not checked: blacklisted by the developer and cited by no claim. */
  skipped: number;
}

// ---------- Profile and training ----------

/** The caller (AccountController.AccountView). There are no accounts: data lives on this device (ADR-022). */
export interface AccountView {
  id: string;
  /** True in the developer's workbench: shows the Developer page. */
  isAdmin: boolean;
  /** True in the installed app's window, which has no address bar: new-tab links open in the browser. */
  isDesktopApp: boolean;
}

/** Where the installed app keeps its data (AccountController.LocalDataInfo). */
export interface LocalDataInfo {
  dataFile: string;
  backupFolder: string;
  lastSavedUtc: string | null;
  profiles: number;
}

/** One entry of licenses/index.json, shown on the licences screen. */
export interface LicensedComponent {
  name: string;
  version: string;
  license: string;
  copyright: string;
  url: string;
  usedFor: string;
  files: string[];
}

export interface LicenseIndex {
  /** EvidenceFit's own licence (ADR-023). */
  app: { name: string; license: string; copyright: string; files: string[] };
  note: string;
  components: LicensedComponent[];
}

export interface UserProfile {
  id: string;
  /** Always "local": there are no accounts (ADR-022). */
  ownerId: string;
  displayName: string;
  sex: Sex;
  birthYear: number;
  heightCm: number;
  bodyweightKg: number;
  experience: Experience;
  goal: PhysiqueGoal;
  daysPerWeek: number;
  units: UnitSystem;
  availableEquipment: Equipment[];
  excludedExerciseIds: string[];
  emphasizedMuscles: Muscle[];
  maintenanceCaloriesKcal: number | null;
  loadIncrementsKg: Record<string, number>;
}

export type ProfileInput = Omit<UserProfile, 'id' | 'ownerId' | 'excludedExerciseIds' | 'emphasizedMuscles' | 'loadIncrementsKg'> & {
  loadIncrementsKg?: Record<string, number>;
};

export interface Exercise {
  id: string;
  name: string;
  primaryMuscle: Muscle;
  secondaryMuscles: Muscle[];
  equipment: Equipment[];
  isCompound: boolean;
  isBodyweight: boolean;
}

export interface PrescriptionValues {
  sets: number;
  repMin: number;
  repMax: number;
  targetRirMin: number | null;
  targetRirMax: number | null;
  restSeconds: number | null;
}

export interface PlannedExerciseView {
  exerciseId: string;
  exerciseName: string;
  primaryMuscle: Muscle;
  isCompound: boolean;
  prescription: Recommendation<PrescriptionValues>;
}

export interface PlanView {
  planId: string;
  version: number;
  createdAtUtc: string;
  splitName: string;
  origin: string;
  warnings: string[];
  rationale: Recommendation<string>[];
  days: { index: number; name: string; exercises: PlannedExerciseView[] }[];
  hasUnsupportedParts: boolean;
}

export type LoadDecisionKind = 'FirstSession' | 'IncreaseLoad' | 'AddReps' | 'DecreaseLoad' | 'HoldLoad';

export interface LoadDecision {
  kind: LoadDecisionKind;
  loadKg: number | null;
  previousLoadKg: number | null;
  instruction: string;
}

export interface SetLog {
  weightKg: number;
  reps: number;
  rir: number | null;
}

export interface NextExerciseView {
  exerciseId: string;
  exerciseName: string;
  isBodyweight: boolean;
  /** Done with a barbell: the workout screen shows plates per side. */
  usesBarbell: boolean;
  prescription: Recommendation<PrescriptionValues>;
  load: Recommendation<LoadDecision>;
  lastSets: SetLog[];
  /** Present only when the exercise has stopped progressing (StallDetector). */
  stall: Recommendation<StallAdvice> | null;
}

export interface StallAdvice {
  sessionsWithoutProgress: number;
  options: string[];
  alternatives: Exercise[];
}

// ---------- Progress charts (WorkoutsController.Progress) ----------

export interface ExercisePoint {
  performedAtUtc: string;
  topWeightKg: number;
  topReps: number;
  sets: number;
  volumeKg: number;
}

export interface ExerciseProgress {
  exerciseId: string;
  exerciseName: string;
  primaryMuscle: Muscle;
  isBodyweight: boolean;
  points: ExercisePoint[];
}

export interface WeekSets {
  weekStartUtc: string;
  setsByMuscle: Partial<Record<Muscle, number>>;
}

export interface ProgressView {
  exercises: ExerciseProgress[];
  weeks: WeekSets[];
  plannedSetsByMuscle: Partial<Record<Muscle, number>>;
}

/** Settings kept in the data file (ADR-025). Server: Stores/StoreInterfaces.cs AppSettings. */
export interface AppSettings {
  activeProfileId: string | null;
  theme: 'system' | 'light' | 'dark';
  /** Plate calculator bar weight per unit system; missing means the usual bar. */
  barWeight: Partial<Record<UnitSystem, number>>;
}

/** Only the fields present change. An empty activeProfileId clears it. */
export interface SettingsPatch {
  activeProfileId?: string;
  theme?: AppSettings['theme'];
  barWeight?: Partial<Record<UnitSystem, number>>;
}

/** One set row as typed on the workout screen, in the profile's units. */
export interface WorkoutDraftSet { weight: string; reps: string; rir: string }

/** The workout screen's entries, saved as they are typed and removed when the workout is saved (ADR-025). */
export interface WorkoutDraft {
  planId: string;
  dayIndex: number;
  sets: Record<string, WorkoutDraftSet[]>;
}

export interface NextWorkoutView {
  planId: string;
  planVersion: number;
  dayIndex: number;
  dayName: string;
  dayCount: number;
  exercises: NextExerciseView[];
}

export interface WorkoutLog {
  id: string;
  planId: string;
  planVersion: number;
  dayIndex: number;
  performedAtUtc: string;
  exercises: { exerciseId: string; sets: SetLog[] }[];
  notes: string | null;
}

export interface WorkoutInput {
  dayIndex: number;
  exercises: { exerciseId: string; sets: SetLog[] }[];
  notes?: string;
}

export interface LoggedWorkoutView {
  log: WorkoutLog;
  nextTime: NextExerciseView[];
}

export type AdjustmentType =
  | 'ChangeDaysPerWeek' | 'ExcludeExercise' | 'IncludeExercise' | 'SetEquipment'
  | 'EmphasizeMuscle' | 'RemoveEmphasis' | 'Note';

export interface AdjustmentInput {
  type: AdjustmentType;
  daysPerWeek?: number;
  exerciseId?: string;
  equipment?: Equipment[];
  muscle?: Muscle;
  userNote?: string;
}

export interface AdjustmentRequest extends AdjustmentInput {
  id: string;
  createdAtUtc: string;
  status: 'Applied' | 'Rejected' | 'Recorded';
  outcome: string;
  resultingPlanVersion: number | null;
}

export interface AdjustmentOutcome {
  request: AdjustmentRequest;
  plan: PlanView | null;
}

// ---------- Nutrition ----------

export interface Target {
  label: string;
  min: number | null;
  max: number | null;
  unit: string;
}

export interface GuidanceSection {
  title: string;
  items: Recommendation<Target>[];
}

export interface WeightTrend {
  ratePctPerWeek: number;
  rateKgPerWeek: number;
  status: 'BelowTarget' | 'WithinTarget' | 'AboveTarget';
  entriesUsed: number;
}

export interface BodyweightEntry {
  id: string;
  dateUtc: string;
  weightKg: number;
}

export interface GuidanceView {
  sections: GuidanceSection[];
  trend: Recommendation<WeightTrend>;
  recentWeights: BodyweightEntry[];
}
