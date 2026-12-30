namespace ResursKapacitet.Api.Data;

// Lagras som text i databasen, så nya värden kräver ingen migrering. Lägg nya sist.
public enum ResourceType { Intern, Konsult, Praktikant }

public enum ObjectType { Forvaltning, Projekt }

public enum AssignmentStatus { Backlogg, Planerad, Pagaende, Pausad, Klar }

// Teammedlem = Läsare som också får redigera sin egen personsida (kontot kopplas till en resurs).
public enum UserRole { Lasare, Planerare, Admin, Teammedlem }

// Fälttyp i applikationsregistret: Lista (värden väljs ur en lista), Text eller Länk.
public enum ApplicationFieldType { Lista, Text, Lank }

// Kontaktpersoner för en applikation: IT (personer utanför teamet) eller verksamheten.
public enum ContactKind { It, Verksamhet }

// Livscykel för ett tekniskt val (ett värde i ett listfält), v1.9.
public enum OptionLifecycle { Aktuell, Utgaende, EjSupporterad }

// Förslag från användarna (v1.11): vad det gäller och hur långt det har kommit.
public enum FeedbackKind { Funktion, Forbattring, Fel }

public enum FeedbackStatus { Ny, Planerad, Pagaende, Klar, Avvisad }

public class Team
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Lead { get; set; }
    public string? Description { get; set; }
    public string Color { get; set; } = "#4f6bed";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Adressen till teamsidan: /team/{Slug}. Sätts automatiskt från namnet om den saknas.</summary>
    public string? Slug { get; set; }
    /// <summary>"Om oss" på teamsidan. Enkel text, radbrytningar behålls.</summary>
    public string? About { get; set; }
    /// <summary>"Så beställer du arbete av oss" på teamsidan. Enkel text.</summary>
    public string? OrderInfo { get; set; }
    /// <summary>Delar av teamsidan som inte visas, kommaseparerade nycklar (se TeamPages.Sections).</summary>
    public string? HiddenSections { get; set; }
    /// <summary>Teamsidans upplägg (v1.40): spalter, ordning och egna rutor som JSON (se TeamLayout). Null = standard.</summary>
    public string? PageLayout { get; set; }
    public List<Resource> Resources { get; set; } = [];
    public List<TeamLink> Links { get; set; } = [];
    /// <summary>
    /// Teamledarens konto (v1.32): godkänner frånvaro och får notiser om teamets frånvaro. Lead är fortfarande namnet
    /// som visas. Inget främmande nyckelvillkor, så att ett borttaget konto inte tar teamet med sig.
    /// </summary>
    public int? LeadUserId { get; set; }
}

/// <summary>Länk på en teamsida (board, Teams-kanal, wiki …).</summary>
public class TeamLink
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public Team? Team { get; set; }
    public string Label { get; set; } = "";
    public string Url { get; set; } = "";
    public int SortOrder { get; set; }
}

/// <summary>Egen länk på en personsida (portfolio, kalender, GitHub …).</summary>
public class PersonLink
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public string Label { get; set; } = "";
    public string Url { get; set; } = "";
    public int SortOrder { get; set; }
}

/// <summary>Gammal adress till en team- eller personsida. Gör att länkar fortsätter fungera när adressen byts.</summary>
public class SlugAlias
{
    public int Id { get; set; }
    /// <summary>"team" eller "person".</summary>
    public string Kind { get; set; } = "";
    public string Slug { get; set; } = "";
    public int TargetId { get; set; }
}

public class Resource
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? TeamId { get; set; }
    public Team? Team { get; set; }
    public string? Role { get; set; }
    public ResourceType Type { get; set; } = ResourceType.Intern;
    /// <summary>Kapacitet h/mån vid 100 %. Null = standardkapacitet från inställningar.</summary>
    public int? CapacityPerMonth { get; set; }
    /// <summary>Ordinarie sysselsättningsgrad. Gäller utanför perioderna i EmploymentPeriods (v1.15).</summary>
    public int EmploymentPercent { get; set; } = 100;
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Adressen till personsidan: /person/{Slug}. Sätts automatiskt från namnet om den saknas.</summary>
    public string? Slug { get; set; }
    /// <summary>"Just nu" på personsidan (högst 80 tecken).</summary>
    public string? Status { get; set; }
    /// <summary>När statusen slutar visas (UTC). Null = visas tills den tas bort.</summary>
    public DateTime? StatusUntil { get; set; }
    /// <summary>"Om mig" som sanerad HTML (se RichText).</summary>
    public string? AboutHtml { get; set; }
    /// <summary>
    /// Kompetenser, en per rad, med katalogens namn (v1.16). Skrivs alltid tillsammans med SkillLinks, så att en äldre
    /// version kan läsa dem efter en rollback. Vid start byggs SkillLinks om där texten skiljer sig.
    /// </summary>
    public string? Skills { get; set; }
    /// <summary>Kopplingarna till kompetenskatalogen (v1.16), i samma ordning som Skills.</summary>
    public List<ResourceSkill> SkillLinks { get; set; } = [];
    /// <summary>Fokusområden (v1.17): de personen valt och de den är områdesansvarig för.</summary>
    public List<ResourceFocusArea> FocusLinks { get; set; } = [];
    /// <summary>Omslagets färg (#rrggbb). Null = teamets färg.</summary>
    public string? CoverColor { get; set; }
    /// <summary>Omslagets mönster: none, lines eller dots. Null = lines.</summary>
    public string? CoverPattern { get; set; }
    /// <summary>Delar av personsidan som inte visas, kommaseparerade nycklar (se PersonPages.Sections).</summary>
    public string? HiddenSections { get; set; }
    public ProfilePhoto? Photo { get; set; }
    public List<PersonLink> Links { get; set; } = [];
    public List<CapacityOverride> CapacityOverrides { get; set; } = [];
    /// <summary>Perioder med annan sysselsättningsgrad än EmploymentPercent (v1.15).</summary>
    public List<EmploymentPeriod> EmploymentPeriods { get; set; } = [];
    public List<Allocation> Allocations { get; set; } = [];
    /// <summary>
    /// Chefen (v1.28): kontot med tilläggsrollen Funktionschef som håller personens medarbetarsamtal. Inget främmande
    /// nyckelvillkor, så att ett borttaget konto inte tar resursen med sig.
    /// </summary>
    public int? ManagerUserId { get; set; }
}

/// <summary>
/// En kompetens i den gemensamma katalogen (v1.16). Key är nyckeln som namn jämförs på (se SkillCatalog.Key).
/// En kompetens som ingen har, och som saknar kategori och andra stavningar, tas bort automatiskt.
/// </summary>
public class Skill
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
    public string? Category { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<SkillAlias> Aliases { get; set; } = [];
    public List<ResourceSkill> Resources { get; set; } = [];
}

/// <summary>En annan stavning av en kompetens, t.ex. VueJS för Vue. Den som skriver stavningen får kompetensen.</summary>
public class SkillAlias
{
    public int Id { get; set; }
    public int SkillId { get; set; }
    public Skill? Skill { get; set; }
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
}

/// <summary>En persons kompetens. SortOrder är ordningen på personsidan.</summary>
public class ResourceSkill
{
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public int SkillId { get; set; }
    public Skill? Skill { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Två kompetenser som har liknande namn men inte är samma, t.ex. Java och JavaScript (v1.16.1). De föreslås inte för
/// sammanslagning under Admin › Kompetenser. FirstId är alltid det lägre id:t.
/// </summary>
public class SkillDistinctPair
{
    public int FirstId { get; set; }
    public int SecondId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Fokusområde (v1.17): ett brett område som Frontend eller Arkitektur. Admin håller listan. Personerna väljer själva
/// 0–3 fokusområden, och planerare och admin utser områdesansvariga.
/// </summary>
public class FocusArea
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Adressen i filtret, t.ex. /utvecklare?fokus=frontend.</summary>
    public string Slug { get; set; } = "";
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ResourceFocusArea> Resources { get; set; } = [];
}

/// <summary>En persons fokusområde. IsResponsible: personen är områdesansvarig, vilket bara planerare och admin sätter.</summary>
public class ResourceFocusArea
{
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public int FocusAreaId { get; set; }
    public FocusArea? FocusArea { get; set; }
    public bool IsResponsible { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Prioritet för ett område i kompetensmatrisen (v1.19). Null = inte satt.</summary>
public enum CompetencyPriority { Hog, Medel, Lag, Ingen }

/// <summary>
/// Ett område i kompetensmatrisen (v1.19). Noder utan förälder är rötter, dvs. varsitt träd, t.ex. Systemutvecklare.
/// Syskonen sorteras på SortOrder. ExternalId är id:t i den gamla kompetensmatrisen, så att importen kan köras igen.
/// </summary>
public class CompetencyNode
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public CompetencyNode? Parent { get; set; }
    public string Title { get; set; } = "";
    public CompetencyPriority? Priority { get; set; }
    /// <summary>Beskrivningen som sanerad HTML (se RichText).</summary>
    public string? DescriptionHtml { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Nyckelkompetens: blir en rad i kompetensplanen (v1.20). Får inte ligga under en annan nyckelkompetens.</summary>
    public bool IsKeyCompetency { get; set; }
    /// <summary>Kompetenstyp för en nyckelkompetens, t.ex. Kärnkompetens. Namnet, inte ett id.</summary>
    public string? CompetencyType { get; set; }
    public int? FocusAreaId { get; set; }
    public FocusArea? FocusArea { get; set; }
    public string? ExternalId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<CompetencyNode> Children { get; set; } = [];
    public List<CompetencyNodeLink> Links { get; set; } = [];
    public List<CompetencyNodeSkill> Skills { get; set; } = [];
}

/// <summary>En länk på ett område i kompetensmatrisen.</summary>
public class CompetencyNodeLink
{
    public int Id { get; set; }
    public int NodeId { get; set; }
    public CompetencyNode? Node { get; set; }
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public int SortOrder { get; set; }
}

/// <summary>Koppling från ett område i kompetensmatrisen till en kompetens i katalogen (v1.16).</summary>
public class CompetencyNodeSkill
{
    public int NodeId { get; set; }
    public CompetencyNode? Node { get; set; }
    public int SkillId { get; set; }
    public Skill? Skill { get; set; }
}

/// <summary>En kurs på ett område i kompetensmatrisen. Kursledaren är fritext eller en resurs.</summary>
public class Course
{
    public int Id { get; set; }
    public int NodeId { get; set; }
    public CompetencyNode? Node { get; set; }
    public string Title { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime? End { get; set; }
    /// <summary>Länk till Teams-mötet (eller motsvarande).</summary>
    public string? Url { get; set; }
    public string? TeacherName { get; set; }
    public int? TeacherResourceId { get; set; }
    public Resource? TeacherResource { get; set; }
    public string? Description { get; set; }
    public string? ExternalId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ---------------- Kompetensplaner (v1.20) ----------------

/// <summary>Planens status: utkast, inlämnad (klar för avstämning) och avstämd (efter samtalet).</summary>
public enum CompetencyPlanStatus { Utkast, Inlamnad, Avstamd }

/// <summary>Status för en förflyttning.</summary>
public enum CompetencyMoveStatus { Planerad, Pagar, Klar, Pausad, Struken }

/// <summary>Var en rad i planen kommer ifrån: trädets nyckelkompetenser, ett annat träd eller personens egna.</summary>
public enum CompetencyRowKind { Trad, AnnanRoll, Egen }

/// <summary>Varför förra målet inte nåddes.</summary>
public enum CompetencyHindrance { Tiden, Uppdragen, IngenKurs, Prioriteringar, Annat }

/// <summary>Önskemålens listor: Vill inte jobba med, Vill göra mindre, Vill göra mer, Vill hjälpa till att bygga upp och Hålla kurser.</summary>
public enum CompetencyWishKind { VillInte, Mindre, Mer, ByggaUpp, HallaKurs }

/// <summary>Kan du tänka dig att hålla kurser?</summary>
public enum CompetencyTeachWillingness { Garna, KanTankaMig, HelstInte }

/// <summary>En planperiod, t.ex. Kompetensplan 2027. Samordnaren skapar, ändrar och stänger den.</summary>
public class CompetencyPeriod
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateOnly OpensOn { get; set; }
    public DateOnly DueOn { get; set; }
    /// <summary>När perioden stängdes. En stängd period kan läsas men inte ändras.</summary>
    public DateTime? ClosedAt { get; set; }
    /// <summary>Instruktionen till alla, som sanerad HTML.</summary>
    public string? InstructionsHtml { get; set; }
    /// <summary>Rekommenderat antal förflyttningar, högst. Visas som "1–3".</summary>
    public int RecommendedMoves { get; set; } = 3;
    /// <summary>Föreslaget uppföljningsdatum för nya förflyttningar.</summary>
    public DateOnly? DefaultFollowUpOn { get; set; }
    /// <summary>Resurstyper som ingår, kommaseparerade. Null = Intern.</summary>
    public string? ResourceTypes { get; set; }
    /// <summary>Team som ingår, kommaseparerade id. Null = alla team.</summary>
    public string? TeamIds { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>En persons kompetensplan i en planperiod. Syns bara för personen själv, samordnare och admin.</summary>
public class CompetencyPlan
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public int PeriodId { get; set; }
    public CompetencyPeriod? Period { get; set; }
    /// <summary>Trädet (rollen) som raderna kommer från.</summary>
    public int? TreeId { get; set; }
    /// <summary>Trädet för raderna mot en annan roll.</summary>
    public int? OtherRoleTreeId { get; set; }
    public CompetencyPlanStatus Status { get; set; } = CompetencyPlanStatus.Utkast;
    public DateTime? SubmittedAt { get; set; }
    /// <summary>När en inlämnad plan senast öppnades igen (v1.34). SubmittedAt ligger kvar som jämförelse för det som är nytt.</summary>
    public DateTime? ReopenedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
    /// <summary>Anteckningar från avstämningen. Samordnaren skriver, personen läser.</summary>
    public string? ReviewNotesHtml { get; set; }
    public string? GoalNow { get; set; }
    public string? GoalTomorrow { get; set; }
    public string? GoalFuture { get; set; }
    public string? TargetRole { get; set; }
    public CompetencyTeachWillingness? TeachWillingness { get; set; }
    public string? TeachComment { get; set; }
    /// <summary>Kommentarerna till önskemålens listor, som JSON-objekt med listans namn som nyckel.</summary>
    public string? WishComments { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedBy { get; set; }
    public List<CompetencyPlanRow> Rows { get; set; } = [];
    public List<CompetencyPlanWish> Wishes { get; set; } = [];
}

/// <summary>En rad i planen: en nyckelkompetens, en rad mot en annan roll eller en egen rad.</summary>
public class CompetencyPlanRow
{
    public int Id { get; set; }
    public int PlanId { get; set; }
    public CompetencyPlan? Plan { get; set; }
    public CompetencyRowKind Kind { get; set; }
    /// <summary>Området i trädet. Null för egna rader och om området har tagits bort.</summary>
    public int? NodeId { get; set; }
    public CompetencyNode? Node { get; set; }
    /// <summary>Namnet när raden skapades eller trädet senast lästes, så att planen finns kvar om området tas bort.</summary>
    public string Title { get; set; } = "";
    /// <summary>Rubriken: kompetenstypen, "Mot rollen Testare" eller "Egna rader".</summary>
    public string Group { get; set; } = "";
    public int? Current { get; set; }
    public int? Target { get; set; }
    public int? PreviousCurrent { get; set; }
    public int? PreviousTarget { get; set; }
    public string? HowText { get; set; }
    public CompetencyHindrance? Hindrance { get; set; }
    public string? HindranceText { get; set; }
    public DateOnly? FollowUpOn { get; set; }
    public CompetencyMoveStatus? MoveStatus { get; set; }
    public int SortOrder { get; set; }
    /// <summary>När raden kom in i planen (v1.34). Null på rader från före v1.34. Rader som kommit in efter inlämningen märks som nya.</summary>
    public DateTime? AddedAt { get; set; }
    public List<CompetencyFollowUp> FollowUps { get; set; } = [];
}

/// <summary>Ett märke i önskemålen, t.ex. "Vill göra mer: GIS". Kopplat till ett område, en kompetens eller en applikation, eller fritext.</summary>
public class CompetencyPlanWish
{
    public int Id { get; set; }
    public int PlanId { get; set; }
    public CompetencyPlan? Plan { get; set; }
    public CompetencyWishKind Kind { get; set; }
    public int? NodeId { get; set; }
    public int? SkillId { get; set; }
    public int? ApplicationId { get; set; }
    /// <summary>Märkets text (namnet när det valdes).</summary>
    public string Text { get; set; } = "";
    /// <summary>Null = nytt i år. Satt på önskemål som kopierats från förra planperioden: är det fortfarande aktuellt?</summary>
    public bool? StillRelevant { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>En rad i uppföljningsloggen för en förflyttning.</summary>
public class CompetencyFollowUp
{
    public int Id { get; set; }
    public int RowId { get; set; }
    public CompetencyPlanRow? Row { get; set; }
    public DateOnly Date { get; set; }
    public string AuthorName { get; set; } = "";
    public string Text { get; set; } = "";
    public CompetencyMoveStatus? StatusAfter { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Mina anteckningar: bara personen själv ser dem. Inte admin och inte samordnaren. De kommer inte med i
/// JSON-exporten och skrivs inte i ändringsloggen.
/// </summary>
public class PrivateNote
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    /// <summary>Förflyttningen anteckningen hör till, om någon.</summary>
    public int? RowId { get; set; }
    public CompetencyPlanRow? Row { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// ---------------- Uppföljning och översikt (v1.21) ----------------

/// <summary>Någon är intresserad av en kurs (knappen Jag är intresserad). Samordnaren ser vilka.</summary>
public class CourseInterest
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course? Course { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Profilbild för en personsida. Egen tabell så att resurslistorna inte läser in bilderna.</summary>
public class ProfilePhoto
{
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public string ContentType { get; set; } = "image/jpeg";
    public byte[] Data { get; set; } = [];
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Avvikande kapacitet en viss månad (semester, föräldraledighet, utbildning…).</summary>
public class CapacityOverride
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int Hours { get; set; }
    public string? Reason { get; set; }
}

/// <summary>
/// Period med en annan sysselsättningsgrad än den ordinarie (v1.15), t.ex. föräldraledig på deltid eller 80 % tills
/// vidare. Perioderna för en resurs överlappar inte. Se Services/Employment.cs.
/// </summary>
public class EmploymentPeriod
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    /// <summary>Första dagen.</summary>
    public DateOnly StartDate { get; set; }
    /// <summary>Sista dagen. Null = tills vidare.</summary>
    public DateOnly? EndDate { get; set; }
    /// <summary>Sysselsättningsgrad 0–100 under perioden.</summary>
    public int Percent { get; set; }
    /// <summary>Valfri anteckning, t.ex. "Föräldraledig". Visas bara för planerare, admin och personen själv.</summary>
    public string? Note { get; set; }
}

/// <summary>Förvaltningsobjekt eller projekt.</summary>
public class WorkObject
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public ObjectType Type { get; set; } = ObjectType.Forvaltning;
    public string? Owner { get; set; }
    public int? BudgetHoursPerYear { get; set; }
    public string? Description { get; set; }
    public string Color { get; set; } = "#0f9d8a";
    public bool IsActive { get; set; } = true;
    /// <summary>
    /// Grund-tidkod (v1.12): ProjKod + VHTKod och ibland SpecKod, med samma regler som en tidkod på ett uppdrag.
    /// Gäller för objektets uppdrag som inte har en egen tidkod, och visas då märkt som hämtad från objektet.
    /// Null när objektet inte har någon grund-tidkod. SpecKod är tom text när den saknas.
    /// </summary>
    public string? ProjKod { get; set; }
    public string? VhtKod { get; set; }
    public string? SpecKod { get; set; }
    /// <summary>Valfri anteckning om grund-tidkoden, fritext (v1.12). Kolumnen heter ProjKodDescription.</summary>
    public string? CodeDescription { get; set; }
    /// <summary>
    /// Ansvarigt team (v1.36). Objektet har antingen ett ansvarigt team eller en ansvarig resurs, aldrig båda.
    /// Visas på objektets uppdrag.
    /// </summary>
    public int? ResponsibleTeamId { get; set; }
    public Team? ResponsibleTeam { get; set; }
    /// <summary>Ansvarig resurs (v1.36), i stället för ett ansvarigt team.</summary>
    public int? ResponsibleResourceId { get; set; }
    public Resource? ResponsibleResource { get; set; }
    public List<Assignment> Assignments { get; set; } = [];
}

public class Assignment
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? ObjectId { get; set; }
    public WorkObject? Object { get; set; }
    /// <summary>Totalt estimat i timmar att fördela.</summary>
    public int EstimatedHours { get; set; }
    /// <summary>Rangordning i backloggen (lägre = högre prio).</summary>
    public int Priority { get; set; }
    public AssignmentStatus Status { get; set; } = AssignmentStatus.Backlogg;
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Requester { get; set; }
    public string? Responsible { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Allocation> Allocations { get; set; } = [];
    /// <summary>Tidkoder (ProjKod + VHTKod + SpecKod). Oftast en, ibland flera.</summary>
    public List<AssignmentTimeCode> TimeCodes { get; set; } = [];
    public List<ApplicationAssignment> Applications { get; set; } = [];
    /// <summary>Uppgraderingsuppdrag (v1.9): värdet som uppdraget uppgraderar bort från, t.ex. .NET 8.</summary>
    public int? UpgradeOptionId { get; set; }
    public ApplicationFieldOption? UpgradeOption { get; set; }
    /// <summary>Kompetensbehov (v1.37): kompetenser ur katalogen som uppdraget behöver, Måste eller Bra att ha.</summary>
    public List<AssignmentSkill> Skills { get; set; } = [];
}

/// <summary>
/// Ett kompetensbehov på ett uppdrag (v1.37). IsRequired: Måste, annars Bra att ha. Inga nivåer: nivåerna finns bara i
/// de privata kompetensplanerna.
/// </summary>
public class AssignmentSkill
{
    public int AssignmentId { get; set; }
    public Assignment? Assignment { get; set; }
    public int SkillId { get; set; }
    public Skill? Skill { get; set; }
    public bool IsRequired { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Tidkod på ett uppdrag: ProjKod, VHTKod och SpecKod. Sparas som text så att nollor först behålls.
/// Samma tidkod får finnas på flera uppdrag (v1.33.1). Standardkoden visas först i listor.
/// </summary>
public class AssignmentTimeCode
{
    public int Id { get; set; }
    public int AssignmentId { get; set; }
    public Assignment? Assignment { get; set; }
    public string ProjKod { get; set; } = "";
    public string VhtKod { get; set; } = "";
    public string SpecKod { get; set; } = "";
    /// <summary>Valfri beskrivning, t.ex. "Utveckling". En del av tidkoden, som i tidrapporten (hette benämning före v1.14.2).</summary>
    public string? Label { get; set; }
    public bool IsDefault { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Valfri anteckning om koden, fritext (v1.12), t.ex. vad som ska rapporteras på den. Behövs sällan.</summary>
    public string? Description { get; set; }
}

/// <summary>En applikation i applikationsregistret (uppdragsmatrisen).</summary>
public class Application
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Adressen till applikationssidan: /applikationer/{Slug}. Sätts automatiskt från namnet.</summary>
    public string? Slug { get; set; }
    /// <summary>Förvaltande team.</summary>
    public int? TeamId { get; set; }
    public Team? Team { get; set; }
    public int? ObjectId { get; set; }
    public WorkObject? Object { get; set; }
    public string? DevOpsUrl { get; set; }
    public string? Description { get; set; }
    /// <summary>
    /// Applikationens egen projektkod, t.ex. 994144IT (v1.12). Samma regler som ProjKod i en tidkod. Visas också
    /// på uppdragen som gäller applikationen.
    /// </summary>
    public string? ProjKod { get; set; }
    /// <summary>Valfri beskrivning av projektkoden, fritext (v1.12).</summary>
    public string? ProjKodDescription { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ApplicationFieldValue> FieldValues { get; set; } = [];
    public List<ApplicationContact> Contacts { get; set; } = [];
    public List<ApplicationAssignment> Assignments { get; set; } = [];
}

/// <summary>Fält som admin styr i applikationsregistret, t.ex. Ramverk, Node-version och Container.</summary>
public class ApplicationField
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public ApplicationFieldType Type { get; set; } = ApplicationFieldType.Lista;
    /// <summary>Visas som kolumn i registret.</summary>
    public bool ShowInTable { get; set; } = true;
    public int SortOrder { get; set; }
    public List<ApplicationFieldOption> Options { get; set; } = [];
    /// <summary>
    /// Produkt på endoflife.date för hela fältet (v1.24), t.ex. "nodejs" för Node-version. Värdena är då versioner
    /// och kopplas av sig själva.
    /// </summary>
    public string? EolProduct { get; set; }
    /// <summary>
    /// Listfält där en applikation kan ha flera värden (v1.31), t.ex. Ramverk när ett NuGet-paket byggs för .NET 8, 9
    /// och 10. Värdena sparas i samma rad, ett per rad (se ApplicationViews.ValuesOf).
    /// </summary>
    public bool Multiple { get; set; }
}

/// <summary>Ett värde i ett listfält, t.ex. "Node 24".</summary>
public class ApplicationFieldOption
{
    public int Id { get; set; }
    public int FieldId { get; set; }
    public ApplicationField? Field { get; set; }
    public string Value { get; set; } = "";
    public int SortOrder { get; set; }
    /// <summary>Livscykel som admin satt (v1.9). Supportslutet kan göra den strängare, se Services/Lifecycles.cs.</summary>
    public OptionLifecycle Lifecycle { get; set; } = OptionLifecycle.Aktuell;
    /// <summary>När supporten upphör, om det är känt (v1.9). Hämtas från endoflife.date när värdet är kopplat (v1.24).</summary>
    public DateOnly? SupportEndsOn { get; set; }
    /// <summary>Produkt på endoflife.date (v1.24), t.ex. "dotnet". Tomt när fältet har en produkt.</summary>
    public string? EolProduct { get; set; }
    /// <summary>Version på endoflife.date (v1.24), t.ex. "8.0". Tomt: versionen tolkas ur värdet.</summary>
    public string? EolRelease { get; set; }
    /// <summary>Admin har tagit över datumet för hand, så det hämtas inte (v1.24).</summary>
    public bool EolPaused { get; set; }
    /// <summary>Senaste gången datumet hämtades från endoflife.date (v1.24).</summary>
    public DateTime? EolSyncedAt { get; set; }
    /// <summary>När en hämtning senast ändrade datumet (v1.24), för kortet Ändrat på endoflife.date.</summary>
    public DateTime? EolChangedAt { get; set; }
    /// <summary>Datumet före den senaste ändringen från endoflife.date (v1.24), så att admin kan behålla det.</summary>
    public DateOnly? EolPreviousEndsOn { get; set; }
    /// <summary>Satt för hand med flit (v1.24): värdet räknas inte som otolkat.</summary>
    public bool EolIgnore { get; set; }
}

/// <summary>Senaste svaret från endoflife.date per produkt (v1.24). Product "_products" är listan med produkter.</summary>
public class EndOfLifeCacheEntry
{
    public string Product { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime FetchedAt { get; set; }
}

/// <summary>
/// En applikations värde i ett fält. För listfält är värdet texten på ett av fältets värden. I ett fält med flera
/// värden (v1.31) står de ett per rad, så att en äldre version fortfarande kan läsa raden.
/// </summary>
public class ApplicationFieldValue
{
    public int Id { get; set; }
    public int ApplicationId { get; set; }
    public Application? Application { get; set; }
    public int FieldId { get; set; }
    public ApplicationField? Field { get; set; }
    public string Value { get; set; } = "";
}

/// <summary>Kontaktperson för en applikation, inom IT eller i verksamheten.</summary>
public class ApplicationContact
{
    public int Id { get; set; }
    public int ApplicationId { get; set; }
    public Application? Application { get; set; }
    public ContactKind Kind { get; set; } = ContactKind.It;
    public string Name { get; set; } = "";
    /// <summary>Roll eller ansvar, t.ex. "Drift och servrar".</summary>
    public string? Role { get; set; }
    public string? Email { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Kontaktperson i kontaktregistret (v1.14, Admin › Kontaktpersoner). Kopplas på namn till teamledare,
/// objektägare, beställare, ansvariga och applikationernas kontaktpersoner, som fortfarande sparas som text.
/// Har personen en ersättare visas ersättaren överallt där personen står.
/// </summary>
public class Contact
{
    public int Id { get; set; }
    /// <summary>Unikt namn (stora och små bokstäver räknas som samma).</summary>
    public string Name { get; set; } = "";
    /// <summary>Roll eller titel, t.ex. "Förvaltningsledare".</summary>
    public string? Role { get; set; }
    /// <summary>Organisation eller enhet, t.ex. "Ekonomi".</summary>
    public string? Organization { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    /// <summary>Ersättaren, en annan kontaktperson. Null = ingen ersättare.</summary>
    public int? SubstituteId { get; set; }
    public Contact? Substitute { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Koppling mellan applikation och uppdrag (många-till-många).</summary>
public class ApplicationAssignment
{
    public int ApplicationId { get; set; }
    public Application? Application { get; set; }
    public int AssignmentId { get; set; }
    public Assignment? Assignment { get; set; }
}

/// <summary>En resurs bemannad på ett uppdrag (en rad i planeringsgriden).</summary>
public class Allocation
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public int AssignmentId { get; set; }
    public Assignment? Assignment { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<AllocationMonth> Months { get; set; } = [];
}

public class AllocationMonth
{
    public int Id { get; set; }
    public int AllocationId { get; set; }
    public Allocation? Allocation { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int Hours { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedBy { get; set; }
}

public class ChangeLogEntry
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string User { get; set; } = "";
    public string EntityType { get; set; } = "";
    public int? EntityId { get; set; }
    public string Action { get; set; } = "";
    public string Summary { get; set; } = "";
    public string? Details { get; set; }
    public int? ResourceId { get; set; }
    public int? AssignmentId { get; set; }
}

/// <summary>
/// Förslag på en ny funktion, en förbättring eller ett fel, lämnat med knappen Ge förslag (v1.11).
/// Admin hanterar förslagen under Admin › Förslag: sätter status och svarar.
/// </summary>
public class Feedback
{
    public int Id { get; set; }
    public FeedbackKind Kind { get; set; } = FeedbackKind.Funktion;
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>Sidan i appen där förslaget lämnades, t.ex. /uppdrag/12.</summary>
    public string? Page { get; set; }
    /// <summary>Appens version när förslaget lämnades.</summary>
    public string? AppVersion { get; set; }
    /// <summary>Kontot som lämnade förslaget. Null om det lämnades utan inloggning eller kontot tagits bort.</summary>
    public int? UserId { get; set; }
    /// <summary>Namnet på den som lämnade förslaget (kontots namn, eller det namn som angavs).</summary>
    public string? SubmittedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public FeedbackStatus Status { get; set; } = FeedbackStatus.Ny;
    /// <summary>Svar till den som lämnade förslaget. Syns under Mina förslag.</summary>
    public string? Reply { get; set; }
    /// <summary>Versionen där förslaget blev klart, t.ex. 1.11.0.</summary>
    public string? DoneInVersion { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class User
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; } = UserRole.Lasare;
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
    /// <summary>Resursen som kontot hör till. Kontot får då redigera resursens personsida (Teammedlem, Planerare, Admin).</summary>
    public int? ResourceId { get; set; }
    public Resource? Resource { get; set; }
    /// <summary>Visningsval som sortering och gruppering, som JSON-objekt (v1.13). Se Services/UserPreferences.cs.</summary>
    public string? Preferences { get; set; }
    /// <summary>Tilläggsroller ovanpå grundrollen, kommaseparerade, t.ex. "Utbildningssamordnare" (v1.18). Se Services/Roles.cs.</summary>
    public string? ExtraRoles { get; set; }
    /// <summary>
    /// SSO (v1.26): identitetsleverantörens "sub" för kontot, som aldrig ändras. Null = kontot är inte kopplat till SSO.
    /// Se Services/Sso.cs.
    /// </summary>
    public string? ExternalSubject { get; set; }
    /// <summary>E-postadressen från identitetsleverantören vid senaste SSO-inloggningen (v1.26).</summary>
    public string? Email { get; set; }
    /// <summary>Gruppen som gav rollen när kontot skapades via SSO (v1.26). Bara information, rollen styrs sedan i appen.</summary>
    public string? SsoRoleGroup { get; set; }
    /// <summary>Kontot som det här kontot slogs ihop med (v1.26). Det här kontot är då inaktivt.</summary>
    public int? MergedIntoUserId { get; set; }
}

public class AppSettings
{
    public int Id { get; set; } = 1;
    public string OrganizationName { get; set; } = "Systemutveckling";
    public int StandardCapacity { get; set; } = 160;
    /// <summary>Planeringstak i procent av kapacitet (utrymme för möten, kompetensutveckling…).</summary>
    public int PlanningCeilingPercent { get; set; } = 90;
    /// <summary>12 månadsfaktorer, kommaseparerade (JAN..DEC).</summary>
    public string MonthFactors { get; set; } = "1,1,1,1,1,0.9,0.25,0.9,1,1,1,0.85";
    public int ThresholdLow { get; set; } = 80;
    public int ThresholdHigh { get; set; } = 100;
    public int ThresholdCritical { get; set; } = 110;
    public bool RequireLoginToView { get; set; }
    public int ChangeLogRetentionMonths { get; set; } = 24;
    /// <summary>Nivåtexterna 0–5 i kompetensmatrisen som JSON-lista (v1.19). Null = standardtexterna.</summary>
    public string? CompetencyLevels { get; set; }
    /// <summary>Kompetenstyperna som JSON-lista (v1.19). Null = Kärnkompetens och Breddkompetens.</summary>
    public string? CompetencyTypes { get; set; }
    /// <summary>Flera vill samma: så många som vill höja sig i ett område innan det blir en kurskandidat (v1.21).</summary>
    public int CourseCandidateThreshold { get; set; } = 3;
    /// <summary>Att följa upp: förflyttningar med uppföljning som har passerat eller infaller inom så här många dagar (v1.21).</summary>
    public int FollowUpWindowDays { get; set; } = 14;
    /// <summary>Senaste hämtningen från endoflife.date (v1.24): när, av vem och sammanfattningen som JSON.</summary>
    public DateTime? EndOfLifeLastRun { get; set; }
    public string? EndOfLifeLastRunBy { get; set; }
    public string? EndOfLifeLastResult { get; set; }
    /// <summary>Planerad frånvaro (v1.32): längre än så här många arbetsdagar kräver godkännande. 0 = all frånvaro.</summary>
    public int AbsenceApprovalDays { get; set; } = 3;
    /// <summary>Avvikande arbetsdagar (v1.35): timmar en vanlig arbetsdag för heltid. En förkortad dag jämförs med den.</summary>
    public int NormalWorkdayHours { get; set; } = 8;
    /// <summary>
    /// Arbetsdagar automatiskt (v1.47): kapaciteten följer månadens arbetsdagar jämfört med årets snitt, så att röda
    /// dagar räknas in varje år. Månadsfaktorerna betyder då bara semester och ledighet. Av = som före v1.47.
    /// </summary>
    public bool AutoWorkdays { get; set; }

    public double[] GetMonthFactors()
    {
        var parts = MonthFactors.Split(',', StringSplitOptions.TrimEntries);
        var result = new double[12];
        for (var i = 0; i < 12; i++)
        {
            result[i] = i < parts.Length && double.TryParse(parts[i], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 1.0;
        }
        return result;
    }

    public void SetMonthFactors(IEnumerable<double> factors) =>
        MonthFactors = string.Join(',', factors.Take(12).Select(f =>
            Math.Clamp(f, 0, 2).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
}

// ---------------- Medarbetarsamtal (v1.28) ----------------
// Se docs/plan-medarbetarsamtal.md. Bara medarbetaren och samtalets chef kan öppna ett samtal (Services/ConversationAccess.cs).
// Texterna sparas krypterade (Services/ConversationCrypto.cs). Inget om samtalen skrivs i appens ändringslogg.

public enum ConversationQuestionKind { Text, Skala, Val, Checklista, Uppdrag, Kompetensplan, Onskemal }

/// <summary>Vem som svarar på en fråga.</summary>
public enum ConversationAudience { Bada, Medarbetare, Chef }

public enum ConversationAuthor { Medarbetare, Chef }

public enum ConversationStatus { Forbereder, Delat, Genomfort, Overens, Uppfoljt }

public enum ConversationActionStatus { Planerad, Pagar, Klar, Struken }

/// <summary>En mall: grupper med frågor. En ny version skapas när en mall som används ändras.</summary>
public class ConversationTemplate
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Version { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ConversationQuestion> Questions { get; set; } = [];
}

public class ConversationQuestion
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public ConversationTemplate? Template { get; set; }
    /// <summary>Gruppen, t.ex. "Tillbakablick" eller "Mående".</summary>
    public string Group { get; set; } = "";
    public string Text { get; set; } = "";
    public string? Hint { get; set; }
    public ConversationQuestionKind Kind { get; set; } = ConversationQuestionKind.Text;
    /// <summary>Valen för Val och Checklista, en per rad.</summary>
    public string? Options { get; set; }
    public ConversationAudience Audience { get; set; } = ConversationAudience.Medarbetare;
    public int SortOrder { get; set; }
}

/// <summary>T.ex. Medarbetarsamtal 2027: datum, mall och uppföljning.</summary>
public class ConversationPeriod
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Year { get; set; }
    public DateOnly OpensOn { get; set; }
    public DateOnly ClosesOn { get; set; }
    public DateOnly? FollowUpOn { get; set; }
    public int TemplateId { get; set; }
    public ConversationTemplate? Template { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Ett medarbetarsamtal. Kontona för medarbetaren och chefen låses när samtalet skapas (lager 2): en ny chef på
/// personsidan eller ett annat konto kopplat till resursen ger ingen åtkomst.
/// </summary>
public class Conversation
{
    public int Id { get; set; }
    public int PeriodId { get; set; }
    public ConversationPeriod? Period { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public int EmployeeUserId { get; set; }
    public int ManagerUserId { get; set; }
    /// <summary>Ny chef som väntar på att medarbetaren godkänner (lager 2).</summary>
    public int? PendingManagerUserId { get; set; }
    public DateTime? ScheduledAt { get; set; }
    public ConversationStatus Status { get; set; } = ConversationStatus.Forbereder;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SharedByEmployeeAt { get; set; }
    public DateTime? SharedByManagerAt { get; set; }
    public DateTime? HeldAt { get; set; }
    public DateTime? AgreedByEmployeeAt { get; set; }
    public DateTime? AgreedByManagerAt { get; set; }
    public DateTime? FollowedUpAt { get; set; }
    /// <summary>Underlaget fryst när medarbetaren delar (krypterad JSON).</summary>
    public string? SnapshotJson { get; set; }
    /// <summary>Gemensamma anteckningar (krypterade).</summary>
    public string? JointNotes { get; set; }
    /// <summary>Rader i underlaget som medarbetaren har dolt, som JSON-lista med nycklar.</summary>
    public string? HiddenItems { get; set; }
    public List<ConversationAnswer> Answers { get; set; } = [];
    public List<ConversationAssignmentRating> Ratings { get; set; } = [];
    public List<ConversationAction> Actions { get; set; } = [];
}

public class ConversationAnswer
{
    public int Id { get; set; }
    public int ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    public int QuestionId { get; set; }
    public ConversationAuthor Author { get; set; }
    public int? Value { get; set; }
    /// <summary>Krypterad.</summary>
    public string? Text { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Medarbetarens bedömning av ett uppdrag: Hur gick det?, 1–5, och en kommentar. AssignmentId null = egen rad.</summary>
public class ConversationAssignmentRating
{
    public int Id { get; set; }
    public int ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    public int? AssignmentId { get; set; }
    /// <summary>Krypterad (en egen rad kan beskriva något som inte syns i appen).</summary>
    public string Title { get; set; } = "";
    public int? Rating { get; set; }
    /// <summary>Krypterad.</summary>
    public string? Comment { get; set; }
}

/// <summary>En överenskommelse med ansvarig, datum och status.</summary>
public class ConversationAction
{
    public int Id { get; set; }
    public int ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    /// <summary>Krypterad.</summary>
    public string Text { get; set; } = "";
    /// <summary>Medarbetaren, Chefen eller Båda.</summary>
    public string Owner { get; set; } = "Medarbetaren";
    public DateOnly? DueOn { get; set; }
    public ConversationActionStatus Status { get; set; } = ConversationActionStatus.Planerad;
    public int? AssignmentId { get; set; }
    public int? PlanRowId { get; set; }
    /// <summary>T.ex. Arbetsbelastning, Kompetens eller Uppdrag.</summary>
    public string? Topic { get; set; }
    public bool ChangedAfterAgreement { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Samtalets åtkomstlogg (lager 4): varje öppning, delning, ändring och export. Bara tillägg. Varje rad har en
/// kontrollsumma som bygger på raden före (hashkedja), så att en ändrad eller borttagen rad syns.
/// </summary>
public class ConversationAccessLog
{
    public long Id { get; set; }
    public int ConversationId { get; set; }
    public int Seq { get; set; }
    public int? UserId { get; set; }
    /// <summary>Namnet när raden skrevs, så att raden går att läsa även om kontot byter namn.</summary>
    public string UserName { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = "";
    /// <summary>SSO eller Lösenord.</summary>
    public string? AuthMethod { get; set; }
    /// <summary>Krypterad detalj, t.ex. vad som ändrades (aldrig text ur samtalet).</summary>
    public string? Detail { get; set; }
    public string PrevHash { get; set; } = "";
    public string Hash { get; set; } = "";
}

/// <summary>Ändringshistoriken (lager 4b): varje ändring av en text, med gammalt och nytt värde (krypterade). Bara tillägg.</summary>
public class ConversationRevision
{
    public long Id { get; set; }
    public int ConversationId { get; set; }
    public int Seq { get; set; }
    /// <summary>T.ex. "Svar: Arbetsbelastning" eller "Överenskommelse 3".</summary>
    public string Field { get; set; } = "";
    public int? UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string PrevHash { get; set; } = "";
    public string Hash { get; set; } = "";
}

/// <summary>
/// Ändringar som admin gör på ett konto (lager 3): lösenord, SSO-koppling och resurskoppling. Samtalen läser tabellen
/// och låses tills kontots ägare har bekräftat ändringen.
/// </summary>
public class AccountChange
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int? ByUserId { get; set; }
    public string ByName { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// <summary>Lösenord, SSO-koppling, SSO-koppling borttagen eller Resurskoppling.</summary>
    public string Kind { get; set; } = "";
    public DateTime? ConfirmedAt { get; set; }
    /// <summary>true = "Ja, det var jag som bad om det", false = "Nej".</summary>
    public bool? ConfirmedByOwner { get; set; }
}

public enum SecurityAlertSeverity { Medel, Hog, Kritisk }

/// <summary>
/// Säkerhetslarm (v1.28): misstänkta försök att ta sig in i en medarbetares samtal. Bara tillägg: tabellen har
/// SQLite-triggers som stoppar UPDATE och DELETE, och varje rad har en kontrollsumma i en hashkedja. En kvittering är
/// en ny rad (Kind = Kvittering, AckOfAlertId). Inga främmande nyckelvillkor, så att inget tas bort med en resurs.
/// </summary>
public class SecurityAlert
{
    public long Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Kind { get; set; } = "";
    public SecurityAlertSeverity Severity { get; set; } = SecurityAlertSeverity.Hog;
    public int? ActorUserId { get; set; }
    public string? ActorName { get; set; }
    /// <summary>Resursen (medarbetaren) som larmet gäller. Bara funktionschefen och medarbetaren ser den.</summary>
    public int? SubjectResourceId { get; set; }
    /// <summary>Kontot som larmet gäller (ändrat konto, misslyckade inloggningar).</summary>
    public int? SubjectUserId { get; set; }
    /// <summary>Samtalet. Visas bara för funktionschefen och medarbetaren, aldrig för admin.</summary>
    public int? ConversationId { get; set; }
    /// <summary>Kvitteringen gäller det här larmet.</summary>
    public long? AckOfAlertId { get; set; }
    /// <summary>Vad som hände, utan text ur något samtal.</summary>
    public string Detail { get; set; } = "";
    /// <summary>Samma händelse utan samtalsdetaljer, för admin.</summary>
    public string AdminDetail { get; set; } = "";
    public string? Comment { get; set; }
    public string? AuthMethod { get; set; }
    public string? RemoteAddress { get; set; }
    public string PrevHash { get; set; } = "";
    public string Hash { get; set; } = "";
}

// ---------------- Planerad frånvaro (v1.32) ----------------
// Se docs/plan-franvaro.md. Personen planerar själv. Längre frånvaro godkänns av teamledaren och chefen. Godkänd
// frånvaro drar ner kapaciteten (Services/CapacityCalculator.cs). Andra än personen, godkännarna, planerare och admin
// ser bara att personen är ledig, inte typen.

public enum AbsenceStatus { Vantar, Godkand, InteGodkand }

/// <summary>En period då personen är ledig, med första och sista dagen. Halvdagar räknas som en halv arbetsdag.</summary>
public class Absence
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    /// <summary>Typen, en av Absences.Kinds, t.ex. Semester.</summary>
    public string Kind { get; set; } = "Semester";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool HalfDayStart { get; set; }
    public bool HalfDayEnd { get; set; }
    /// <summary>Benämning i fritext, t.ex. Sommarsemester.</summary>
    public string? Label { get; set; }
    public AbsenceStatus Status { get; set; } = AbsenceStatus.Vantar;
    /// <summary>Godkänd direkt eftersom den var kortare än gränsen.</summary>
    public bool AutoApproved { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Den som satte Inte godkänd, när och varför.</summary>
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }
    /// <summary>
    /// Vilka steg som behövs (v1.44), räknat när frånvaron lades in eller ändrades: teamledaren enligt grundregeln och
    /// chefen enligt chefens regel för typen. Null = frånvaro från före v1.44, där båda behövs när den behöver godkännas.
    /// </summary>
    public bool? NeedsLead { get; set; }
    public bool? NeedsManager { get; set; }
    /// <summary>Kontot som lade in frånvaron (v1.44), t.ex. chefen åt en medarbetare.</summary>
    public int? CreatedByUserId { get; set; }
    public List<AbsenceApproval> Approvals { get; set; } = [];
    public List<AbsenceCheck> Checks { get; set; } = [];
}

/// <summary>Hur chefens regel för en frånvarotyp fungerar (v1.44).</summary>
public enum AbsenceRuleMode
{
    /// <summary>Som grundregeln: chefen godkänner när frånvaron är längre än admins gräns.</summary>
    Grundregel,
    /// <summary>Godkänns automatiskt upp till Amount (Unit). Längre kräver chefens godkännande. 0 = alltid chefen.</summary>
    Grans,
    /// <summary>Chefen godkänner aldrig själv, får bara en notis.</summary>
    Automatiskt,
}

public enum AbsenceRuleUnit { Dagar, Timmar }

/// <summary>
/// Funktionschefens egen regel (v1.44) för en frånvarotyp: vad som godkänns automatiskt och vad som kräver chefens
/// godkännande, för personerna där kontot är chef. Teamledarens steg följer alltid grundregeln.
/// </summary>
public class AbsenceApprovalRule
{
    public int Id { get; set; }
    public int ManagerUserId { get; set; }
    /// <summary>En av Absences.Kinds.</summary>
    public string Kind { get; set; } = "Semester";
    public AbsenceRuleMode Mode { get; set; } = AbsenceRuleMode.Grundregel;
    /// <summary>Gränsen i Unit, i hela eller halva dagar och hela timmar.</summary>
    public double Amount { get; set; }
    public AbsenceRuleUnit Unit { get; set; } = AbsenceRuleUnit.Dagar;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Ett godkännande: av teamledaren, chefen eller (när ingen av dem finns) en planerare.</summary>
public class AbsenceApproval
{
    public int Id { get; set; }
    public int AbsenceId { get; set; }
    public Absence? Absence { get; set; }
    /// <summary>Teamledare, Chef eller Planerare.</summary>
    public string Role { get; set; } = "";
    public int? UserId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

/// <summary>Avstämt: personen har pratat med den ansvariga för ett uppdrag som har timmar under frånvaron.</summary>
public class AbsenceCheck
{
    public int Id { get; set; }
    public int AbsenceId { get; set; }
    public Absence? Absence { get; set; }
    public int AssignmentId { get; set; }
    public bool Done { get; set; }
    public string? Note { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Notis i Att hantera på Översikt, till ett konto. Försvinner från listan när kontot trycker Sett.</summary>
public class AbsenceNotice
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int? AbsenceId { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SeenAt { get; set; }
}

/// <summary>Del av dagen för Borta i dag (v1.41).</summary>
public enum DayPart
{
    HelaDagen,
    Formiddag,
    Eftermiddag,
}

/// <summary>
/// Borta i dag (v1.41): frånvaro som anmäls samma dag. Ingen typ och ingen orsak sparas, så att appen inte hanterar
/// uppgifter om hälsa eller familj. Gallras 30 dagar efter att personen kom tillbaka. Se docs/plan-franvaro-idag.md.
/// </summary>
public class DayAbsence
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    /// <summary>Dagen anmälan gäller från (alltid den dag den görs).</summary>
    public DateOnly StartDate { get; set; }
    /// <summary>Första dagen tillbaka. Null = vet inte än.</summary>
    public DateOnly? ReturnDate { get; set; }
    /// <summary>Hela dagen, förmiddag eller eftermiddag den första dagen.</summary>
    public DayPart Part { get; set; }
    /// <summary>Frivilligt meddelande till teamet, i ren text. Aldrig orsaken.</summary>
    public string? Message { get; set; }
    public int? ReportedByUserId { get; set; }
    public string ReportedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>När chefen påmindes om en anmälan utan återdatum.</summary>
    public DateTime? RemindedAt { get; set; }
}

/// <summary>Frånvarovy på Översikt, t.ex. Julledigt 2026: en period och vilka team som visas.</summary>
public class AbsenceView
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    /// <summary>Teamens id, kommaseparerade. Null = alla team.</summary>
    public string? TeamIds { get; set; }
    /// <summary>Varna när färre än så här många i ett team är på plats en arbetsdag. Null = ingen varning.</summary>
    public int? MinPresent { get; set; }
    /// <summary>Öppen från början. Varje användare kan sedan fälla ihop den själv.</summary>
    public bool OpenByDefault { get; set; } = true;
    public bool IsArchived { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Avvikande arbetsdag (v1.35): en klämdag (0 timmar) eller en förkortad arbetsdag (1 till normal arbetsdag − 1 timmar)
/// för hela organisationen. Admin lägger in dem år för år under Admin › Inställningar. Se docs/plan-klamdagar.md.
/// </summary>
public class WorkdayException
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Arbetade timmar för heltid. 0 = klämdag (alla är lediga).</summary>
    public int Hours { get; set; }
    /// <summary>Benämning i fritext, t.ex. Klämdag efter Kristi himmelsfärd eller Trettondagsafton.</summary>
    public string Name { get; set; } = "";
}

/// <summary>Hur viktig en info från funktionschefen är (v1.38). Styr färg, ordning och om rutan är utfälld.</summary>
public enum ManagerNoteLevel { Info, Viktigt, Kritiskt }

/// <summary>
/// Info från funktionschefen (v1.38): visas överst på Översikt för personerna där kontot är satt som chef,
/// från StartDate till EndDate. Efter slutdatumet ligger den kvar under Tidigare info. Se docs/plan-info-fran-chefen.md.
/// </summary>
public class ManagerNote
{
    public int Id { get; set; }
    /// <summary>Kontot som skrev infon (har tilläggsrollen Funktionschef). Mottagarna är personerna med det kontot som chef.</summary>
    public int AuthorUserId { get; set; }
    public string Title { get; set; } = "";
    /// <summary>Sanerad HTML (Services/RichText.cs, med bilder från ManagerNoteImage).</summary>
    public string BodyHtml { get; set; } = "";
    public ManagerNoteLevel Level { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    /// <summary>Teamens id, kommaseparerade. Null = alla chefens medarbetare.</summary>
    public string? TeamIds { get; set; }
    /// <summary>Chefen har bett om bekräftelse: mottagarna får knappen Jag har läst.</summary>
    public bool RequireAck { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Att ett konto har bekräftat att det läst en info (v1.38). Bara när infon ber om bekräftelse.</summary>
public class ManagerNoteAck
{
    public int Id { get; set; }
    public int NoteId { get; set; }
    public int UserId { get; set; }
    public DateTime AckAt { get; set; } = DateTime.UtcNow;
}

/// <summary>En bild i en info från funktionschefen (v1.38). Sparas i appen, så att texten inte länkar till andra sajter.</summary>
public class ManagerNoteImage
{
    public int Id { get; set; }
    public int AuthorUserId { get; set; }
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ---------------- Checklistor när någon börjar eller slutar (v1.39) ----------------

public enum ChecklistKind { Borjar, Slutar }

/// <summary>Rollen som ansvarar för en uppgift. Vem det är räknas fram när uppgiften visas, så att en ny chef eller teamledare tar över.</summary>
public enum ChecklistRole { Personen, Chef, Teamledare, Planerare, Admin, Utbildningssamordnare }

/// <summary>En mall per typ och anställningstyp. ResourceType null = alla anställningstyper. En ändrad mall påverkar bara nya checklistor.</summary>
public class ChecklistTemplate
{
    public int Id { get; set; }
    public ChecklistKind Kind { get; set; }
    public ResourceType? ResourceType { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public List<ChecklistTemplateTask> Tasks { get; set; } = [];
}

public class ChecklistTemplateTask
{
    public int Id { get; set; }
    public int TemplateId { get; set; }
    public ChecklistTemplate? Template { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public ChecklistRole Role { get; set; }
    /// <summary>Dagar från datumet, t.ex. -14 eller 28.</summary>
    public int OffsetDays { get; set; }
    /// <summary>Adress i appen (/team) eller en länk till ett annat system.</summary>
    public string? Link { get; set; }
    /// <summary>Kontroll som appen gör själv (se Onboarding.Checks). Null = en vanlig kryssruta.</summary>
    public string? CheckKey { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// En persons checklista. Slutar är inte berättad för teamet förrän AnnouncedAt är satt: till dess finns datumet bara här och
/// inte på personen (Resource.EndDate). Se docs/plan-onboarding.md.
/// </summary>
public class Checklist
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    public ChecklistKind Kind { get; set; }
    /// <summary>Första dagen (Börjar) eller sista dagen (Slutar).</summary>
    public DateOnly Date { get; set; }
    /// <summary>Mallen som checklistan startades från. Bara information, inget främmande nyckelvillkor.</summary>
    public int? TemplateId { get; set; }
    /// <summary>Faddern (Börjar). Bockar av uppgiften Fadder utsedd.</summary>
    public int? BuddyResourceId { get; set; }
    public DateTime? AnnouncedAt { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public string StartedBy { get; set; } = "";
    /// <summary>När allt var klart.</summary>
    public DateTime? ClosedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    /// <summary>När appen stängde av kontot dagen efter sista dagen. Görs bara en gång, så att admin kan aktivera kontot igen.</summary>
    public DateTime? AccountClosedAt { get; set; }
    public List<ChecklistTask> Tasks { get; set; } = [];
}

/// <summary>En uppgift i en checklista. Kopierad från mallen, eller tillagd för hand (IsCustom).</summary>
public class ChecklistTask
{
    public int Id { get; set; }
    public int ChecklistId { get; set; }
    public Checklist? Checklist { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public ChecklistRole Role { get; set; }
    public int OffsetDays { get; set; }
    public DateOnly DueOn { get; set; }
    public string? Link { get; set; }
    public string? CheckKey { get; set; }
    public DateTime? DoneAt { get; set; }
    /// <summary>Vem som bockade av. Null när appen gjorde det.</summary>
    public string? DoneBy { get; set; }
    public bool NotNeeded { get; set; }
    public bool IsCustom { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>
/// Kalendern (v1.43): en person jobbar från en annan ort eller är på tjänsteresa. Personen är i tjänst, så det räknas
/// aldrig som frånvaro och påverkar inte kapaciteten. Gallras 90 dagar efter slutdatumet. Se docs/plan-kalender.md.
/// </summary>
public class WorkLocation
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public Resource? Resource { get; set; }
    /// <summary>Bara orten, aldrig en adress.</summary>
    public string Place { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    /// <summary>Frivillig kommentar i ren text.</summary>
    public string? Comment { get; set; }
    public int? CreatedByUserId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Kalendern (v1.43): en händelse för hela gruppen, t.ex. en konferens. Visas alltid för alla inloggade.</summary>
public class CalendarEvent
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string? Place { get; set; }
    public string? Url { get; set; }
    /// <summary>Frivillig beskrivning i ren text.</summary>
    public string? Description { get; set; }
    public int? CreatedByUserId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ---- Ledningsgruppens veckomöte (v1.45). Se docs/plan-ledningsgrupp.md. ----

/// <summary>
/// Ledningsgruppen: chefen (ägaren), teamledarna och de chefen lägger till, t.ex. arkitekten. Det finns bara en.
/// Bara medlemmarna når något om gruppen, inte heller admin (Services/Leadership.cs).
/// </summary>
public class LeadershipGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = "Ledningsgrupp";
    /// <summary>Chefen som skapade gruppen (tilläggsrollen Funktionschef). Ändrar inställningar och ordnar agendan.</summary>
    public int OwnerUserId { get; set; }
    /// <summary>Veckodag för mötet, som DayOfWeek (1 = måndag … 5 = fredag).</summary>
    public int MeetingWeekday { get; set; } = (int)DayOfWeek.Tuesday;
    public string StartTime { get; set; } = "09:00";
    public string EndTime { get; set; } = "10:00";
    public string? MeetingUrl { get; set; }
    /// <summary>Inget möte på helgdagar och klämdagar (följer arbetskalendern).</summary>
    public bool SkipHolidays { get; set; } = true;
    /// <summary>Sista dag att skicka in: antal dagar före mötet och klockslag.</summary>
    public int DeadlineDaysBefore { get; set; } = 1;
    public string DeadlineTime { get; set; } = "16:00";
    public bool ReminderEnabled { get; set; } = true;
    public int ReminderDaysBefore { get; set; } = 1;
    public string ReminderTime { get; set; } = "09:00";
    /// <summary>Påminn bara den som inte har skickat in något till mötet.</summary>
    public bool ReminderOnlyMissing { get; set; } = true;
    /// <summary>Påminn den som har en åtgärd som inte är klar.</summary>
    public bool ReminderOpenActions { get; set; } = true;
    public string ReminderText { get; set; } = "Veckomötet i morgon. Har du något att ta upp?";
    /// <summary>Förslag från appen: team över så här många procent en kommande månad. 0 = av.</summary>
    public int SuggestOverPercent { get; set; } = 105;
    /// <summary>Förslag: uppdrag som saknar timmar kommande kvartal.</summary>
    public bool SuggestMissingHours { get; set; } = true;
    /// <summary>Förslag: mer än så här många procent av ett team borta samma vecka. 0 = av.</summary>
    public int SuggestAbsencePercent { get; set; } = 34;
    /// <summary>Förslag: teknik som går ur support inom så här många månader. 0 = av.</summary>
    public int SuggestEolMonths { get; set; } = 9;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class LeadershipMember
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public int UserId { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

public enum LeadershipMeetingStatus { Planerat, Pagar, Avslutat }

public class LeadershipMeeting
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public DateOnly Date { get; set; }
    public string StartTime { get; set; } = "09:00";
    public string EndTime { get; set; } = "10:00";
    public LeadershipMeetingStatus Status { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    /// <summary>Läget (nyckeltalen) som JSON, fryst när mötet startade.</summary>
    public string? Snapshot { get; set; }
    /// <summary>Punkten som mötet är på just nu.</summary>
    public int? CurrentItemId { get; set; }
}

public enum LeadershipItemKind { Beslut, Diskussion, Info }

public enum LeadershipItemStatus { Kvar, Behandlad }

/// <summary>En punkt på agendan: inskickad av en medlem eller tagen upp från ett förslag från appen.</summary>
public class LeadershipItem
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public int MeetingId { get; set; }
    public string Title { get; set; } = "";
    public LeadershipItemKind Kind { get; set; } = LeadershipItemKind.Diskussion;
    public string? Background { get; set; }
    /// <summary>Fria anteckningar från mötet.</summary>
    public string? Notes { get; set; }
    public int? Minutes { get; set; }
    /// <summary>Kopplat till: Uppdrag, Team, Person eller Applikation (Leadership.LinkTypes).</summary>
    public string? LinkType { get; set; }
    public int? LinkId { get; set; }
    public int SubmittedByUserId { get; set; }
    /// <summary>Bara chefen (och den som skickade in) ser punkten, tills chefen tar upp den i gruppen.</summary>
    public bool Private { get; set; }
    /// <summary>Förslaget från appen som punkten kom från, t.ex. "over:3:2027-02".</summary>
    public string? SuggestionKey { get; set; }
    public int SortOrder { get; set; }
    public LeadershipItemStatus Status { get; set; }
    /// <summary>Hur många gånger punkten har följt med till nästa möte.</summary>
    public int CarryCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class LeadershipDecision
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public int MeetingId { get; set; }
    public int? ItemId { get; set; }
    public string Text { get; set; } = "";
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class LeadershipAction
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public int MeetingId { get; set; }
    public int? ItemId { get; set; }
    public string Title { get; set; } = "";
    /// <summary>Ansvarig, en medlem i ledningsgruppen. Åtgärden syns i Dina uppgifter på Översikt.</summary>
    public int AssigneeUserId { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTime? DoneAt { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Inte nu på ett förslag från appen. Förslaget visas igen när läget (Fingerprint) ändras.</summary>
public class LeadershipDismissal
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public string Key { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public DateTime DismissedAt { get; set; } = DateTime.UtcNow;
}
