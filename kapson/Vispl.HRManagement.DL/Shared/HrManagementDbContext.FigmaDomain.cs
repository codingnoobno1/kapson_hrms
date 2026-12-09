using Microsoft.EntityFrameworkCore;

namespace Vispl.HRManagement.DL.Shared;

public sealed partial class HrManagementDbContext
{
    public DbSet<EmployeeSkillEntity> EmployeeSkills => Set<EmployeeSkillEntity>();
    public DbSet<OnboardingWizardDraftEntity> OnboardingWizardDrafts => Set<OnboardingWizardDraftEntity>();
    public DbSet<OnboardingOfferEntity> OnboardingOffers => Set<OnboardingOfferEntity>();
    public DbSet<ApplicationFeedbackRecordEntity> ApplicationFeedbackRecords => Set<ApplicationFeedbackRecordEntity>();
    public DbSet<LoanSuretyEntity> LoanSureties => Set<LoanSuretyEntity>();
    public DbSet<LoanApprovalActionEntity> LoanApprovalActions => Set<LoanApprovalActionEntity>();
    public DbSet<LoanClearanceRecordEntity> LoanClearanceRecords => Set<LoanClearanceRecordEntity>();
    public DbSet<SupportTicketEntity> SupportTickets => Set<SupportTicketEntity>();
    public DbSet<HrAuditLogEntity> AuditLogs => Set<HrAuditLogEntity>();

    private static void ConfigureFigmaDomain(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EmployeeSkillEntity>(entity =>
        {
            entity.ToTable("EmployeeSkills", "employee");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.EmployeeId, x.SkillCode }).IsUnique();
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.SkillCode).HasMaxLength(60).IsRequired();
            entity.Property(x => x.SkillName).HasMaxLength(160).IsRequired();
            entity.Property(x => x.ProficiencyLevel).HasMaxLength(40).IsRequired();
            entity.Property(x => x.YearsExperience).HasPrecision(5, 2);
        });

        modelBuilder.Entity<OnboardingWizardDraftEntity>(entity =>
        {
            entity.ToTable("OnboardingWizardDrafts", "recruitment");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.CandidateId });
            entity.HasIndex(x => new { x.TenantKey, x.EmployeeId });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.StepDataJson).HasColumnType("nvarchar(max)").IsRequired();
        });

        modelBuilder.Entity<OnboardingOfferEntity>(entity =>
        {
            entity.ToTable("OnboardingOffers", "recruitment");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.ApplicationId });
            entity.HasIndex(x => new { x.TenantKey, x.OfferStatus });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.DepartmentCode).HasMaxLength(80);
            entity.Property(x => x.LocationCode).HasMaxLength(80);
            entity.Property(x => x.AnnualCtc).HasPrecision(18, 2);
            entity.Property(x => x.Notes).HasMaxLength(2000);
            entity.Property(x => x.OfferStatus).HasMaxLength(40).IsRequired();
            entity.Property(x => x.CreatedBy).HasMaxLength(450);
        });

        modelBuilder.Entity<ApplicationFeedbackRecordEntity>(entity =>
        {
            entity.ToTable("ApplicationFeedbackRecords", "recruitment");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.ApplicationId, x.ActionType });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.ActionType).HasMaxLength(30).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.DetailedFeedback).HasMaxLength(2000);
            entity.Property(x => x.KeyStrengths).HasMaxLength(1000);
            entity.Property(x => x.AreasToAssess).HasMaxLength(1000);
            entity.Property(x => x.SuggestionForImprovement).HasMaxLength(1000);
            entity.Property(x => x.NextRoundType).HasMaxLength(80);
            entity.Property(x => x.InterviewMode).HasMaxLength(40);
            entity.Property(x => x.NotificationMethod).HasMaxLength(40);
            entity.Property(x => x.PriorityLevel).HasMaxLength(20);
            entity.Property(x => x.InternalRemarks).HasMaxLength(2000);
            entity.Property(x => x.CreatedBy).HasMaxLength(450);
        });

        modelBuilder.Entity<LoanSuretyEntity>(entity =>
        {
            entity.ToTable("LoanSureties", "payroll");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.LoanId });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.SuretyName).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Relation).HasMaxLength(60);
            entity.Property(x => x.PhoneNumber).HasMaxLength(30);
            entity.Property(x => x.Address).HasMaxLength(500);
        });

        modelBuilder.Entity<LoanApprovalActionEntity>(entity =>
        {
            entity.ToTable("LoanApprovalActions", "payroll");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.LoanId, x.StepOrder });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.ApproverUserId).HasMaxLength(450);
            entity.Property(x => x.ApproverName).HasMaxLength(160);
            entity.Property(x => x.Action).HasMaxLength(30).IsRequired();
            entity.Property(x => x.Remarks).HasMaxLength(1000);
        });

        modelBuilder.Entity<LoanClearanceRecordEntity>(entity =>
        {
            entity.ToTable("LoanClearanceRecords", "payroll");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.LoanId });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.AmountPaid).HasPrecision(18, 2);
            entity.Property(x => x.PaymentMethod).HasMaxLength(40).IsRequired();
            entity.Property(x => x.ReferenceChequeNo).HasMaxLength(100);
            entity.Property(x => x.Remarks).HasMaxLength(1000);
            entity.Property(x => x.RecordedBy).HasMaxLength(450);
        });

        modelBuilder.Entity<SupportTicketEntity>(entity =>
        {
            entity.ToTable("SupportTickets", "platform");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.TicketNumber }).IsUnique();
            entity.HasIndex(x => new { x.TenantKey, x.EmployeeId, x.Status });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.TicketNumber).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Category).HasMaxLength(60).IsRequired();
            entity.Property(x => x.Subject).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.Priority).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
            entity.Property(x => x.AssignedToUserId).HasMaxLength(450);
            entity.Property(x => x.ResolutionNotes).HasMaxLength(2000);
        });

        modelBuilder.Entity<HrAuditLogEntity>(entity =>
        {
            entity.ToTable("AuditLogs", "audit");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.EntityName, x.EntityId });
            entity.HasIndex(x => new { x.TenantKey, x.OccurredUtc });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.SchemaName).HasMaxLength(60).IsRequired();
            entity.Property(x => x.EntityName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.EntityId).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Action).HasMaxLength(40).IsRequired();
            entity.Property(x => x.ActorUserId).HasMaxLength(450);
            entity.Property(x => x.ActorName).HasMaxLength(160);
            entity.Property(x => x.OldValuesJson).HasColumnType("nvarchar(max)");
            entity.Property(x => x.NewValuesJson).HasColumnType("nvarchar(max)");
            entity.Property(x => x.IpAddress).HasMaxLength(64);
        });
    }
}
