using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<CapacityOverride> CapacityOverrides => Set<CapacityOverride>();
    public DbSet<EmploymentPeriod> EmploymentPeriods => Set<EmploymentPeriod>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<SkillAlias> SkillAliases => Set<SkillAlias>();
    public DbSet<ResourceSkill> ResourceSkills => Set<ResourceSkill>();
    public DbSet<AssignmentSkill> AssignmentSkills => Set<AssignmentSkill>();
    public DbSet<SkillDistinctPair> SkillDistinctPairs => Set<SkillDistinctPair>();
    public DbSet<FocusArea> FocusAreas => Set<FocusArea>();
    public DbSet<ResourceFocusArea> ResourceFocusAreas => Set<ResourceFocusArea>();
    public DbSet<WorkObject> Objects => Set<WorkObject>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<Allocation> Allocations => Set<Allocation>();
    public DbSet<AllocationMonth> AllocationMonths => Set<AllocationMonth>();
    public DbSet<ChangeLogEntry> ChangeLog => Set<ChangeLogEntry>();
    public DbSet<User> Users => Set<User>();
    public DbSet<AppSettings> Settings => Set<AppSettings>();
    public DbSet<TeamLink> TeamLinks => Set<TeamLink>();
    public DbSet<PersonLink> PersonLinks => Set<PersonLink>();
    public DbSet<SlugAlias> SlugAliases => Set<SlugAlias>();
    public DbSet<ProfilePhoto> ProfilePhotos => Set<ProfilePhoto>();
    public DbSet<AssignmentTimeCode> TimeCodes => Set<AssignmentTimeCode>();
    public DbSet<Application> Applications => Set<Application>();
    public DbSet<ApplicationField> ApplicationFields => Set<ApplicationField>();
    public DbSet<ApplicationFieldOption> ApplicationFieldOptions => Set<ApplicationFieldOption>();
    public DbSet<ApplicationFieldValue> ApplicationFieldValues => Set<ApplicationFieldValue>();
    public DbSet<EndOfLifeCacheEntry> EndOfLifeCache => Set<EndOfLifeCacheEntry>();
    public DbSet<ApplicationContact> ApplicationContacts => Set<ApplicationContact>();
    public DbSet<ApplicationAssignment> ApplicationAssignments => Set<ApplicationAssignment>();
    public DbSet<Feedback> Feedback => Set<Feedback>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<CompetencyNode> CompetencyNodes => Set<CompetencyNode>();
    public DbSet<CompetencyNodeLink> CompetencyNodeLinks => Set<CompetencyNodeLink>();
    public DbSet<CompetencyNodeSkill> CompetencyNodeSkills => Set<CompetencyNodeSkill>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CompetencyPeriod> CompetencyPeriods => Set<CompetencyPeriod>();
    public DbSet<CompetencyPlan> CompetencyPlans => Set<CompetencyPlan>();
    public DbSet<CompetencyPlanRow> CompetencyPlanRows => Set<CompetencyPlanRow>();
    public DbSet<CompetencyPlanWish> CompetencyPlanWishes => Set<CompetencyPlanWish>();
    public DbSet<CompetencyFollowUp> CompetencyFollowUps => Set<CompetencyFollowUp>();
    public DbSet<PrivateNote> PrivateNotes => Set<PrivateNote>();
    public DbSet<CourseInterest> CourseInterests => Set<CourseInterest>();
    // Medarbetarsamtal och säkerhetslarm (v1.28). Se docs/plan-medarbetarsamtal.md.
    public DbSet<ConversationTemplate> ConversationTemplates => Set<ConversationTemplate>();
    public DbSet<ConversationQuestion> ConversationQuestions => Set<ConversationQuestion>();
    public DbSet<ConversationPeriod> ConversationPeriods => Set<ConversationPeriod>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationAnswer> ConversationAnswers => Set<ConversationAnswer>();
    public DbSet<ConversationAssignmentRating> ConversationAssignmentRatings => Set<ConversationAssignmentRating>();
    public DbSet<ConversationAction> ConversationActions => Set<ConversationAction>();
    public DbSet<ConversationAccessLog> ConversationAccessLogs => Set<ConversationAccessLog>();
    public DbSet<ConversationRevision> ConversationRevisions => Set<ConversationRevision>();
    public DbSet<AccountChange> AccountChanges => Set<AccountChange>();
    public DbSet<SecurityAlert> SecurityAlerts => Set<SecurityAlert>();
    // Planerad frånvaro (v1.32). Se docs/plan-franvaro.md.
    public DbSet<Absence> Absences => Set<Absence>();
    public DbSet<WorkdayException> WorkdayExceptions => Set<WorkdayException>();
    public DbSet<AbsenceApproval> AbsenceApprovals => Set<AbsenceApproval>();
    public DbSet<AbsenceCheck> AbsenceChecks => Set<AbsenceCheck>();
    public DbSet<AbsenceNotice> AbsenceNotices => Set<AbsenceNotice>();
    public DbSet<AbsenceView> AbsenceViews => Set<AbsenceView>();
    public DbSet<AbsenceApprovalRule> AbsenceApprovalRules => Set<AbsenceApprovalRule>();
    public DbSet<DayAbsence> DayAbsences => Set<DayAbsence>();
    public DbSet<WorkLocation> WorkLocations => Set<WorkLocation>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<ManagerNote> ManagerNotes => Set<ManagerNote>();
    public DbSet<ManagerNoteAck> ManagerNoteAcks => Set<ManagerNoteAck>();
    public DbSet<ManagerNoteImage> ManagerNoteImages => Set<ManagerNoteImage>();
    public DbSet<LeadershipGroup> LeadershipGroups => Set<LeadershipGroup>();
    public DbSet<LeadershipMember> LeadershipMembers => Set<LeadershipMember>();
    public DbSet<LeadershipMeeting> LeadershipMeetings => Set<LeadershipMeeting>();
    public DbSet<LeadershipItem> LeadershipItems => Set<LeadershipItem>();
    public DbSet<LeadershipDecision> LeadershipDecisions => Set<LeadershipDecision>();
    public DbSet<LeadershipAction> LeadershipActions => Set<LeadershipAction>();
    public DbSet<LeadershipDismissal> LeadershipDismissals => Set<LeadershipDismissal>();
    public DbSet<ChecklistTemplate> ChecklistTemplates => Set<ChecklistTemplate>();
    public DbSet<Checklist> Checklists => Set<Checklist>();
    public DbSet<ChecklistTask> ChecklistTasks => Set<ChecklistTask>();

    // Team, resurser och applikationer som saknar adress (slug) får en innan de sparas – oavsett var de skapas
    // (admin, import, demodata). Se Services/Slugs.cs.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        Slugs.AssignMissingAsync(this, CancellationToken.None).GetAwaiter().GetResult();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        await Slugs.AssignMissingAsync(this, ct);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
        // SQLite sparar inte DateTimeKind – alla tider lagras och läses som UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
    }

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Team>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Color).HasMaxLength(16);
            e.Property(x => x.Slug).HasMaxLength(Slugs.MaxLength);
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.About).HasMaxLength(4000);
            e.Property(x => x.OrderInfo).HasMaxLength(2000);
            e.Property(x => x.HiddenSections).HasMaxLength(200);
            e.Property(x => x.PageLayout).HasMaxLength(40000);
        });

        b.Entity<TeamLink>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(80).IsRequired();
            e.Property(x => x.Url).HasMaxLength(500).IsRequired();
            e.HasOne(x => x.Team).WithMany(t => t.Links).HasForeignKey(x => x.TeamId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PersonLink>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(80).IsRequired();
            e.Property(x => x.Url).HasMaxLength(500).IsRequired();
            e.HasOne(x => x.Resource).WithMany(r => r.Links).HasForeignKey(x => x.ResourceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SlugAlias>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(16).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(Slugs.MaxLength).IsRequired();
            e.HasIndex(x => new { x.Kind, x.Slug }).IsUnique();
        });

        b.Entity<Resource>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasOne(x => x.Team).WithMany(t => t.Resources).HasForeignKey(x => x.TeamId)
                .OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Slug).HasMaxLength(Slugs.MaxLength);
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Status).HasMaxLength(PersonPages.StatusMaxLength);
            e.Property(x => x.AboutHtml).HasMaxLength(RichText.MaxLength);
            e.Property(x => x.Skills).HasMaxLength(2000);
            e.Property(x => x.CoverColor).HasMaxLength(16);
            e.Property(x => x.CoverPattern).HasMaxLength(16);
            e.Property(x => x.HiddenSections).HasMaxLength(200);
        });

        b.Entity<ProfilePhoto>(e =>
        {
            e.HasKey(x => x.ResourceId);
            e.Property(x => x.ContentType).HasMaxLength(40);
            e.HasOne(x => x.Resource).WithOne(r => r.Photo).HasForeignKey<ProfilePhoto>(x => x.ResourceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<WorkdayException>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.HasIndex(x => x.Date).IsUnique();
        });

        b.Entity<Absence>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(40).IsRequired();
            e.Property(x => x.Label).HasMaxLength(80);
            e.Property(x => x.CreatedBy).HasMaxLength(120);
            e.Property(x => x.DecidedBy).HasMaxLength(120);
            e.Property(x => x.DecisionComment).HasMaxLength(500);
            e.HasIndex(x => new { x.ResourceId, x.StartDate });
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AbsenceApprovalRule>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(40).IsRequired();
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.ManagerUserId, x.Kind }).IsUnique();
        });

        b.Entity<AbsenceApproval>(e =>
        {
            e.Property(x => x.Role).HasMaxLength(20).IsRequired();
            e.Property(x => x.UserName).HasMaxLength(120).IsRequired();
            e.HasOne(x => x.Absence).WithMany(a => a.Approvals).HasForeignKey(x => x.AbsenceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AbsenceCheck>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(200);
            e.HasIndex(x => new { x.AbsenceId, x.AssignmentId }).IsUnique();
            e.HasOne(x => x.Absence).WithMany(a => a.Checks).HasForeignKey(x => x.AbsenceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AbsenceNotice>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(400).IsRequired();
            e.HasIndex(x => new { x.UserId, x.SeenAt });
        });

        b.Entity<AbsenceView>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.TeamIds).HasMaxLength(400);
        });

        // Borta i dag (v1.41).
        b.Entity<DayAbsence>(e =>
        {
            e.Property(x => x.Message).HasMaxLength(200);
            e.Property(x => x.ReportedBy).HasMaxLength(120).IsRequired();
            e.Property(x => x.Part).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.ResourceId, x.StartDate });
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
        });

        // Kalendern (v1.43): annan ort eller tjänsteresa, och händelser för gruppen.
        b.Entity<WorkLocation>(e =>
        {
            e.Property(x => x.Place).HasMaxLength(80).IsRequired();
            e.Property(x => x.Comment).HasMaxLength(200);
            e.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.StartDate, x.EndDate });
            e.HasIndex(x => x.ResourceId);
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CalendarEvent>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120).IsRequired();
            e.Property(x => x.Place).HasMaxLength(120);
            e.Property(x => x.Url).HasMaxLength(500);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.CreatedBy).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.StartDate, x.EndDate });
        });

        // Info från funktionschefen (v1.38).
        b.Entity<ManagerNote>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(160).IsRequired();
            e.Property(x => x.BodyHtml).HasMaxLength(RichText.MaxLength).IsRequired();
            e.Property(x => x.TeamIds).HasMaxLength(400);
            e.HasIndex(x => new { x.AuthorUserId, x.EndDate });
        });
        b.Entity<ManagerNoteAck>(e => e.HasIndex(x => new { x.NoteId, x.UserId }).IsUnique());
        b.Entity<ManagerNoteImage>(e => e.Property(x => x.ContentType).HasMaxLength(40).IsRequired());

        // Checklistor när någon börjar eller slutar (v1.39).
        b.Entity<ChecklistTemplate>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
        });
        b.Entity<ChecklistTemplateTask>(e =>
        {
            e.HasOne(x => x.Template).WithMany(t => t.Tasks).HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Link).HasMaxLength(500);
            e.Property(x => x.CheckKey).HasMaxLength(30);
        });
        b.Entity<Checklist>(e =>
        {
            e.HasIndex(x => x.ResourceId);
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.StartedBy).HasMaxLength(120).IsRequired();
        });
        b.Entity<ChecklistTask>(e =>
        {
            e.HasOne(x => x.Checklist).WithMany(c => c.Tasks).HasForeignKey(x => x.ChecklistId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Link).HasMaxLength(500);
            e.Property(x => x.CheckKey).HasMaxLength(30);
            e.Property(x => x.DoneBy).HasMaxLength(120);
        });

        b.Entity<CapacityOverride>(e =>
        {
            e.HasIndex(x => new { x.ResourceId, x.Year, x.Month }).IsUnique();
            e.HasOne(x => x.Resource).WithMany(r => r.CapacityOverrides).HasForeignKey(x => x.ResourceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<EmploymentPeriod>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(Services.Employment.NoteMaxLength);
            e.HasIndex(x => new { x.ResourceId, x.StartDate });
            e.HasOne(x => x.Resource).WithMany(r => r.EmploymentPeriods).HasForeignKey(x => x.ResourceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Kompetenskatalogen (v1.16).
        b.Entity<Skill>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(Services.SkillCatalog.NameMaxLength).IsRequired();
            e.Property(x => x.Key).HasMaxLength(Services.SkillCatalog.NameMaxLength).IsRequired();
            e.HasIndex(x => x.Key).IsUnique();
            e.Property(x => x.Category).HasMaxLength(Services.SkillCatalog.CategoryMaxLength);
        });
        b.Entity<SkillAlias>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(Services.SkillCatalog.NameMaxLength).IsRequired();
            e.Property(x => x.Key).HasMaxLength(Services.SkillCatalog.NameMaxLength).IsRequired();
            e.HasIndex(x => x.Key).IsUnique();
            e.HasOne(x => x.Skill).WithMany(s => s.Aliases).HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ResourceSkill>(e =>
        {
            e.HasKey(x => new { x.ResourceId, x.SkillId });
            e.HasIndex(x => x.SkillId);
            e.HasOne(x => x.Resource).WithMany(r => r.SkillLinks).HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Skill).WithMany(s => s.Resources).HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AssignmentSkill>(e =>
        {
            e.HasKey(x => new { x.AssignmentId, x.SkillId });
            e.HasIndex(x => x.SkillId);
            e.HasOne(x => x.Assignment).WithMany(a => a.Skills).HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Skill).WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SkillDistinctPair>(e =>
        {
            e.HasKey(x => new { x.FirstId, x.SecondId });
            e.HasIndex(x => x.SecondId);
            e.HasOne<Skill>().WithMany().HasForeignKey(x => x.FirstId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Skill>().WithMany().HasForeignKey(x => x.SecondId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<FocusArea>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(40).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(60).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Description).HasMaxLength(200);
        });

        b.Entity<ResourceFocusArea>(e =>
        {
            e.HasKey(x => new { x.ResourceId, x.FocusAreaId });
            e.HasIndex(x => x.FocusAreaId);
            e.HasOne(x => x.Resource).WithMany(r => r.FocusLinks).HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.FocusArea).WithMany(f => f.Resources).HasForeignKey(x => x.FocusAreaId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<WorkObject>(e =>
        {
            e.ToTable("WorkObjects");
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Color).HasMaxLength(16);
            // Grund-tidkoden (v1.12). Beskrivningen behåller kolumnnamnet från migreringen GrundProjektkod.
            e.Property(x => x.ProjKod).HasMaxLength(Services.TimeCodes.PartMaxLength);
            e.Property(x => x.VhtKod).HasMaxLength(Services.TimeCodes.PartMaxLength);
            e.Property(x => x.SpecKod).HasMaxLength(Services.TimeCodes.PartMaxLength);
            e.Property(x => x.CodeDescription).HasColumnName("ProjKodDescription").HasMaxLength(Services.TimeCodes.DescriptionMaxLength);
            // Ansvarigt team eller ansvarig resurs (v1.36). Tas teamet eller resursen bort blir objektet utan ansvarig.
            e.HasOne(x => x.ResponsibleTeam).WithMany().HasForeignKey(x => x.ResponsibleTeamId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.ResponsibleResource).WithMany().HasForeignKey(x => x.ResponsibleResourceId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Assignment>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.HasOne(x => x.Object).WithMany(o => o.Assignments).HasForeignKey(x => x.ObjectId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.Status, x.Priority });
            e.HasOne(x => x.UpgradeOption).WithMany().HasForeignKey(x => x.UpgradeOptionId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Allocation>(e =>
        {
            e.HasIndex(x => new { x.ResourceId, x.AssignmentId }).IsUnique();
            e.HasOne(x => x.Resource).WithMany(r => r.Allocations).HasForeignKey(x => x.ResourceId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Assignment).WithMany(a => a.Allocations).HasForeignKey(x => x.AssignmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AllocationMonth>(e =>
        {
            e.HasIndex(x => new { x.AllocationId, x.Year, x.Month }).IsUnique();
            e.HasIndex(x => x.Year);
            e.HasOne(x => x.Allocation).WithMany(a => a.Months).HasForeignKey(x => x.AllocationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ChangeLogEntry>(e =>
        {
            e.HasIndex(x => x.Timestamp);
            e.HasIndex(x => x.ResourceId);
            e.HasIndex(x => x.AssignmentId);
            e.Property(x => x.User).HasMaxLength(120);
            e.Property(x => x.EntityType).HasMaxLength(40);
            e.Property(x => x.Action).HasMaxLength(40);
        });

        b.Entity<User>(e =>
        {
            e.Property(x => x.UserName).HasMaxLength(60).IsRequired();
            e.Property(x => x.Preferences).HasMaxLength(Services.UserPreferences.MaxLength);
            e.HasIndex(x => x.UserName).IsUnique();
            e.HasIndex(x => x.ExternalSubject).IsUnique();
            // Ett konto per resurs. Tas resursen bort finns kontot kvar utan koppling.
            e.HasIndex(x => x.ResourceId).IsUnique();
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<AssignmentTimeCode>(e =>
        {
            e.ToTable("AssignmentTimeCodes");
            e.Property(x => x.ProjKod).HasMaxLength(Services.TimeCodes.PartMaxLength).IsRequired();
            e.Property(x => x.VhtKod).HasMaxLength(Services.TimeCodes.PartMaxLength).IsRequired();
            e.Property(x => x.SpecKod).HasMaxLength(Services.TimeCodes.PartMaxLength).IsRequired();
            e.Property(x => x.Label).HasMaxLength(Services.TimeCodes.LabelMaxLength);
            e.Property(x => x.Description).HasMaxLength(Services.TimeCodes.DescriptionMaxLength);
            // Samma tidkod får finnas på flera uppdrag (v1.33.1) och flera gånger på samma uppdrag med olika
            // beskrivning (v1.14.1). Indexet är bara för sökning, inte unikt.
            e.HasIndex(x => new { x.ProjKod, x.VhtKod, x.SpecKod });
            e.HasOne(x => x.Assignment).WithMany(a => a.TimeCodes).HasForeignKey(x => x.AssignmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Application>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(Slugs.MaxLength);
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.DevOpsUrl).HasMaxLength(500);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.ProjKod).HasMaxLength(Services.TimeCodes.PartMaxLength);
            e.Property(x => x.ProjKodDescription).HasMaxLength(Services.TimeCodes.DescriptionMaxLength);
            e.HasOne(x => x.Team).WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Object).WithMany().HasForeignKey(x => x.ObjectId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<ApplicationField>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.EolProduct).HasMaxLength(80);
        });

        b.Entity<ApplicationFieldOption>(e =>
        {
            e.Property(x => x.Value).HasMaxLength(100).IsRequired();
            e.HasIndex(x => new { x.FieldId, x.Value }).IsUnique();
            e.Property(x => x.EolProduct).HasMaxLength(80);
            e.Property(x => x.EolRelease).HasMaxLength(40);
            e.HasOne(x => x.Field).WithMany(f => f.Options).HasForeignKey(x => x.FieldId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ApplicationFieldValue>(e =>
        {
            e.Property(x => x.Value).HasMaxLength(500).IsRequired();
            e.HasIndex(x => new { x.ApplicationId, x.FieldId }).IsUnique();
            e.HasIndex(x => x.FieldId);
            e.HasOne(x => x.Application).WithMany(a => a.FieldValues).HasForeignKey(x => x.ApplicationId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Field).WithMany().HasForeignKey(x => x.FieldId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ApplicationContact>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Role).HasMaxLength(120);
            e.Property(x => x.Email).HasMaxLength(200);
            e.HasOne(x => x.Application).WithMany(a => a.Contacts).HasForeignKey(x => x.ApplicationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ApplicationAssignment>(e =>
        {
            e.HasKey(x => new { x.ApplicationId, x.AssignmentId });
            e.HasIndex(x => x.AssignmentId);
            e.HasOne(x => x.Application).WithMany(a => a.Assignments).HasForeignKey(x => x.ApplicationId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Assignment).WithMany(a => a.Applications).HasForeignKey(x => x.AssignmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Feedback>(e =>
        {
            e.ToTable("Feedback");
            e.Property(x => x.Title).HasMaxLength(Services.FeedbackRules.TitleMaxLength).IsRequired();
            e.Property(x => x.Description).HasMaxLength(Services.FeedbackRules.DescriptionMaxLength);
            e.Property(x => x.Page).HasMaxLength(Services.FeedbackRules.PageMaxLength);
            e.Property(x => x.AppVersion).HasMaxLength(40);
            e.Property(x => x.SubmittedBy).HasMaxLength(120);
            e.Property(x => x.Reply).HasMaxLength(Services.FeedbackRules.ReplyMaxLength);
            e.Property(x => x.DoneInVersion).HasMaxLength(40);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.UserId);
            // Tas kontot bort finns förslaget kvar, med namnet.
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        // Kontaktregistret (v1.14). Namnet är unikt; att stora och små bokstäver räknas lika kontrolleras i koden.
        b.Entity<Contact>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(Services.Contacts.NameMaxLength).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Role).HasMaxLength(Services.Contacts.TextMaxLength);
            e.Property(x => x.Organization).HasMaxLength(Services.Contacts.TextMaxLength);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(Services.Contacts.PhoneMaxLength);
            // Tas ersättaren bort får personen ingen ersättare.
            e.HasOne(x => x.Substitute).WithMany().HasForeignKey(x => x.SubstituteId).OnDelete(DeleteBehavior.SetNull);
        });

        // Kompetensmatrisen (v1.19).
        b.Entity<CompetencyNode>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(Services.Competency.TitleMaxLength).IsRequired();
            e.Property(x => x.DescriptionHtml).HasMaxLength(Services.RichText.MaxLength);
            e.Property(x => x.CompetencyType).HasMaxLength(Services.Competency.TypeMaxLength);
            e.Property(x => x.ExternalId).HasMaxLength(60);
            e.HasIndex(x => x.ExternalId);
            e.HasIndex(x => new { x.ParentId, x.SortOrder });
            e.HasOne(x => x.Parent).WithMany(p => p.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Cascade);
            // Tas fokusområdet bort finns området kvar utan koppling.
            e.HasOne(x => x.FocusArea).WithMany().HasForeignKey(x => x.FocusAreaId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<CompetencyNodeLink>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(Services.Competency.TitleMaxLength).IsRequired();
            e.Property(x => x.Url).HasMaxLength(Services.Competency.UrlMaxLength).IsRequired();
            e.HasOne(x => x.Node).WithMany(n => n.Links).HasForeignKey(x => x.NodeId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CompetencyNodeSkill>(e =>
        {
            e.HasKey(x => new { x.NodeId, x.SkillId });
            e.HasIndex(x => x.SkillId);
            e.HasOne(x => x.Node).WithMany(n => n.Skills).HasForeignKey(x => x.NodeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Skill).WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Course>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(Services.Competency.TitleMaxLength).IsRequired();
            e.Property(x => x.Url).HasMaxLength(Services.Competency.UrlMaxLength);
            e.Property(x => x.TeacherName).HasMaxLength(Services.Competency.TitleMaxLength);
            e.Property(x => x.Description).HasMaxLength(Services.Competency.CourseDescriptionMaxLength);
            e.Property(x => x.ExternalId).HasMaxLength(60);
            e.HasIndex(x => x.ExternalId);
            e.HasIndex(x => x.Start);
            e.HasOne(x => x.Node).WithMany().HasForeignKey(x => x.NodeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TeacherResource).WithMany().HasForeignKey(x => x.TeacherResourceId).OnDelete(DeleteBehavior.SetNull);
        });

        // Kompetensplaner (v1.20). Allt tas bort tillsammans med resursen.
        b.Entity<CompetencyPeriod>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(Services.CompetencyPlans.NameMaxLength).IsRequired();
            e.Property(x => x.InstructionsHtml).HasMaxLength(Services.RichText.MaxLength);
            e.Property(x => x.ResourceTypes).HasMaxLength(200);
            e.Property(x => x.TeamIds).HasMaxLength(1000);
        });
        b.Entity<CompetencyPlan>(e =>
        {
            e.HasIndex(x => new { x.ResourceId, x.PeriodId }).IsUnique();
            e.HasIndex(x => x.PeriodId);
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Period).WithMany().HasForeignKey(x => x.PeriodId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.ReviewedBy).HasMaxLength(120);
            e.Property(x => x.UpdatedBy).HasMaxLength(120);
            e.Property(x => x.ReviewNotesHtml).HasMaxLength(Services.RichText.MaxLength);
            e.Property(x => x.GoalNow).HasMaxLength(Services.CompetencyPlans.TextMaxLength);
            e.Property(x => x.GoalTomorrow).HasMaxLength(Services.CompetencyPlans.TextMaxLength);
            e.Property(x => x.GoalFuture).HasMaxLength(Services.CompetencyPlans.TextMaxLength);
            e.Property(x => x.TargetRole).HasMaxLength(Services.Competency.TitleMaxLength);
            e.Property(x => x.TeachComment).HasMaxLength(Services.CompetencyPlans.TextMaxLength);
            e.Property(x => x.WishComments).HasMaxLength(8000);
        });
        b.Entity<CompetencyPlanRow>(e =>
        {
            e.HasIndex(x => new { x.PlanId, x.SortOrder });
            e.HasOne(x => x.Plan).WithMany(p => p.Rows).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
            // Tas området bort finns raden kvar med sitt namn.
            e.HasOne(x => x.Node).WithMany().HasForeignKey(x => x.NodeId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Title).HasMaxLength(Services.Competency.TitleMaxLength).IsRequired();
            e.Property(x => x.Group).HasMaxLength(Services.Competency.TitleMaxLength + 20).IsRequired();
            e.Property(x => x.HowText).HasMaxLength(Services.CompetencyPlans.TextMaxLength);
            e.Property(x => x.HindranceText).HasMaxLength(Services.CompetencyPlans.TextMaxLength);
        });
        b.Entity<CompetencyPlanWish>(e =>
        {
            e.HasOne(x => x.Plan).WithMany(p => p.Wishes).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Text).HasMaxLength(Services.Competency.TitleMaxLength).IsRequired();
        });
        b.Entity<CompetencyFollowUp>(e =>
        {
            e.HasOne(x => x.Row).WithMany(r => r.FollowUps).HasForeignKey(x => x.RowId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.AuthorName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Text).HasMaxLength(Services.CompetencyPlans.TextMaxLength).IsRequired();
        });
        b.Entity<CourseInterest>(e =>
        {
            e.HasIndex(x => new { x.CourseId, x.ResourceId }).IsUnique();
            e.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PrivateNote>(e =>
        {
            e.HasIndex(x => x.ResourceId);
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Row).WithMany().HasForeignKey(x => x.RowId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Text).HasMaxLength(Services.CompetencyPlans.NoteMaxLength).IsRequired();
        });

        // ---- Medarbetarsamtal (v1.28) ----
        // Texterna krypteras med AES-256-GCM (lager 5). Samtalen tas bort med resursen eller perioden, och då försvinner
        // historiken och åtkomstloggen med dem. Säkerhetslarmen har inga främmande nycklar och tas aldrig bort.
        var enc = new ConversationCrypto.Converter();
        b.Entity<ConversationTemplate>(e => e.Property(x => x.Name).HasMaxLength(120).IsRequired());
        b.Entity<ConversationQuestion>(e =>
        {
            e.HasOne(x => x.Template).WithMany(t => t.Questions).HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Group).HasMaxLength(80).IsRequired();
            e.Property(x => x.Text).HasMaxLength(400).IsRequired();
            e.Property(x => x.Hint).HasMaxLength(1000);
            e.Property(x => x.Options).HasMaxLength(2000);
        });
        b.Entity<ConversationPeriod>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasOne(x => x.Template).WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Conversation>(e =>
        {
            e.HasIndex(x => new { x.PeriodId, x.ResourceId }).IsUnique();
            e.HasIndex(x => x.EmployeeUserId);
            e.HasIndex(x => x.ManagerUserId);
            e.HasOne(x => x.Period).WithMany().HasForeignKey(x => x.PeriodId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.SnapshotJson).HasConversion(enc);
            e.Property(x => x.JointNotes).HasConversion(enc);
            e.Property(x => x.HiddenItems).HasMaxLength(8000);
        });
        b.Entity<ConversationAnswer>(e =>
        {
            e.HasIndex(x => new { x.ConversationId, x.QuestionId, x.Author }).IsUnique();
            e.HasOne(x => x.Conversation).WithMany(c => c.Answers).HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Text).HasConversion(enc);
        });
        b.Entity<ConversationAssignmentRating>(e =>
        {
            e.HasOne(x => x.Conversation).WithMany(c => c.Ratings).HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Title).HasConversion(enc).IsRequired();
            e.Property(x => x.Comment).HasConversion(enc);
        });
        b.Entity<ConversationAction>(e =>
        {
            e.HasOne(x => x.Conversation).WithMany(c => c.Actions).HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Text).HasConversion(enc).IsRequired();
            e.Property(x => x.Owner).HasMaxLength(40).IsRequired();
            e.Property(x => x.Topic).HasMaxLength(80);
        });
        b.Entity<ConversationAccessLog>(e =>
        {
            e.HasIndex(x => new { x.ConversationId, x.Seq }).IsUnique();
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.UserName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Action).HasMaxLength(80).IsRequired();
            e.Property(x => x.AuthMethod).HasMaxLength(20);
            e.Property(x => x.Detail).HasConversion(enc);
            e.Property(x => x.PrevHash).HasMaxLength(80);
            e.Property(x => x.Hash).HasMaxLength(80);
        });
        b.Entity<ConversationRevision>(e =>
        {
            e.HasIndex(x => new { x.ConversationId, x.Seq }).IsUnique();
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            // Fältet kan innehålla en egen rads rubrik, så det krypteras också.
            e.Property(x => x.Field).HasMaxLength(200).HasConversion(enc).IsRequired();
            e.Property(x => x.UserName).HasMaxLength(120).IsRequired();
            e.Property(x => x.OldValue).HasConversion(enc);
            e.Property(x => x.NewValue).HasConversion(enc);
            e.Property(x => x.PrevHash).HasMaxLength(80);
            e.Property(x => x.Hash).HasMaxLength(80);
        });
        b.Entity<AccountChange>(e =>
        {
            e.HasIndex(x => x.UserId);
            e.Property(x => x.ByName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(60).IsRequired();
        });
        b.Entity<SecurityAlert>(e =>
        {
            e.HasIndex(x => x.AckOfAlertId);
            e.Property(x => x.Kind).HasMaxLength(80).IsRequired();
            e.Property(x => x.ActorName).HasMaxLength(120);
            e.Property(x => x.Detail).HasMaxLength(1000).IsRequired();
            e.Property(x => x.AdminDetail).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Comment).HasMaxLength(1000);
            e.Property(x => x.AuthMethod).HasMaxLength(20);
            e.Property(x => x.RemoteAddress).HasMaxLength(64);
            e.Property(x => x.PrevHash).HasMaxLength(80);
            e.Property(x => x.Hash).HasMaxLength(80);
        });

        b.Entity<AppSettings>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.CompetencyLevels).HasMaxLength(4000);
            e.Property(x => x.CompetencyTypes).HasMaxLength(1000);
            e.Property(x => x.EndOfLifeLastRunBy).HasMaxLength(120);
            e.Property(x => x.EndOfLifeLastResult).HasMaxLength(20000);
        });

        b.Entity<EndOfLifeCacheEntry>(e =>
        {
            e.HasKey(x => x.Product);
            e.Property(x => x.Product).HasMaxLength(80);
        });

        // Ledningsgruppens veckomöte (v1.45).
        b.Entity<LeadershipGroup>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.StartTime).HasMaxLength(5).IsRequired();
            e.Property(x => x.EndTime).HasMaxLength(5).IsRequired();
            e.Property(x => x.DeadlineTime).HasMaxLength(5).IsRequired();
            e.Property(x => x.ReminderTime).HasMaxLength(5).IsRequired();
            e.Property(x => x.MeetingUrl).HasMaxLength(500);
            e.Property(x => x.ReminderText).HasMaxLength(200).IsRequired();
        });
        b.Entity<LeadershipMember>(e => e.HasIndex(x => new { x.GroupId, x.UserId }).IsUnique());
        b.Entity<LeadershipMeeting>(e =>
        {
            e.Property(x => x.StartTime).HasMaxLength(5).IsRequired();
            e.Property(x => x.EndTime).HasMaxLength(5).IsRequired();
            e.HasIndex(x => new { x.GroupId, x.Date });
        });
        b.Entity<LeadershipItem>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(160).IsRequired();
            e.Property(x => x.Background).HasMaxLength(2000);
            e.Property(x => x.Notes).HasMaxLength(10000);
            e.Property(x => x.LinkType).HasMaxLength(20);
            e.Property(x => x.SuggestionKey).HasMaxLength(120);
            e.HasIndex(x => x.MeetingId);
        });
        b.Entity<LeadershipDecision>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(1000).IsRequired();
            e.HasIndex(x => x.MeetingId);
        });
        b.Entity<LeadershipAction>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.AssigneeUserId);
        });
        b.Entity<LeadershipDismissal>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(120).IsRequired();
            e.Property(x => x.Fingerprint).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.GroupId, x.Key }).IsUnique();
        });
    }
}
