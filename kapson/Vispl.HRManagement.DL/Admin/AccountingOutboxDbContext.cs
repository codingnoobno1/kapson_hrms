using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.Admin;

public sealed class AccountingOutboxEntity
{
    public long Id { get; set; }
    public string TenantKey { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string SourceReferenceNo { get; set; } = string.Empty;
    public string FinancialYear { get; set; } = string.Empty;
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public int LineCount { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string Status { get; set; } = "Pending";
    public int AttemptCount { get; set; }
    public string? FinSysVoucherNumber { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset NextAttemptUtc { get; set; }
    public DateTimeOffset? PostedUtc { get; set; }
}

/// <summary>
/// Isolated DbContext owning ONLY [integration].[AccountingOutbox] inside VisplHRManagement.
/// Keeps HrManagementDbContext's EF migration snapshot 100% untouched for clean upstream upgrades.
/// </summary>
public sealed class AccountingOutboxDbContext(DbContextOptions<AccountingOutboxDbContext> options)
    : DbContext(options)
{
    public DbSet<AccountingOutboxEntity> OutboxMessages => Set<AccountingOutboxEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AccountingOutboxEntity>(entity =>
        {
            entity.ToTable("AccountingOutbox", "integration");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TenantKey, x.IdempotencyKey }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextAttemptUtc });
            entity.Property(x => x.TenantKey).HasMaxLength(80).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasMaxLength(180).IsRequired();
            entity.Property(x => x.EventType).HasMaxLength(60).IsRequired();
            entity.Property(x => x.SourceReferenceNo).HasMaxLength(120).IsRequired();
            entity.Property(x => x.FinancialYear).HasMaxLength(24).IsRequired();
            entity.Property(x => x.TotalDebit).HasPrecision(18, 2);
            entity.Property(x => x.TotalCredit).HasPrecision(18, 2);
            entity.Property(x => x.PayloadJson).HasColumnType("nvarchar(max)").IsRequired();
            entity.Property(x => x.Status).HasMaxLength(32).IsRequired();
            entity.Property(x => x.FinSysVoucherNumber).HasMaxLength(80);
            entity.Property(x => x.LastError).HasMaxLength(1000);
        });
    }
}

public sealed class AccountingOutboxSchemaInitializer(
    AccountingOutboxDbContext dbContext,
    ILogger<AccountingOutboxSchemaInitializer> logger)
{
    public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
    {
        if (!dbContext.Database.IsSqlServer())
        {
            await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            return;
        }

        const string ddl = """
            IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'integration')
                EXEC('CREATE SCHEMA [integration]');

            IF OBJECT_ID('integration.AccountingOutbox', 'U') IS NULL
            BEGIN
                CREATE TABLE [integration].[AccountingOutbox] (
                    [Id] bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_AccountingOutbox] PRIMARY KEY,
                    [TenantKey] nvarchar(80) NOT NULL,
                    [IdempotencyKey] nvarchar(180) NOT NULL,
                    [EventType] nvarchar(60) NOT NULL,
                    [SourceReferenceNo] nvarchar(120) NOT NULL,
                    [FinancialYear] nvarchar(24) NOT NULL,
                    [TotalDebit] decimal(18,2) NOT NULL,
                    [TotalCredit] decimal(18,2) NOT NULL,
                    [LineCount] int NOT NULL,
                    [PayloadJson] nvarchar(max) NOT NULL,
                    [Status] nvarchar(32) NOT NULL,
                    [AttemptCount] int NOT NULL CONSTRAINT [DF_AccountingOutbox_Attempts] DEFAULT 0,
                    [FinSysVoucherNumber] nvarchar(80) NULL,
                    [LastError] nvarchar(1000) NULL,
                    [CreatedUtc] datetimeoffset NOT NULL,
                    [NextAttemptUtc] datetimeoffset NOT NULL,
                    [PostedUtc] datetimeoffset NULL
                );
                CREATE UNIQUE INDEX [IX_AccountingOutbox_TenantKey_IdempotencyKey]
                    ON [integration].[AccountingOutbox] ([TenantKey], [IdempotencyKey]);
                CREATE INDEX [IX_AccountingOutbox_Status_NextAttemptUtc]
                    ON [integration].[AccountingOutbox] ([Status], [NextAttemptUtc]);
            END;
            """;

        await dbContext.Database.ExecuteSqlRawAsync(ddl, cancellationToken);
        logger.LogInformation("Verified [integration].[AccountingOutbox] schema in VisplHRManagement.");
    }
}

public sealed class AccountingOutboxRepository(AccountingOutboxDbContext dbContext) : IAccountingOutboxRepository
{
    public async Task<AccountingOutboxRecord> EnqueueAsync(AccountingOutboxRecord record, CancellationToken cancellationToken = default)
    {
        var tenant = record.TenantKey.Trim().ToLowerInvariant();
        var key = record.IdempotencyKey.Trim();

        var existing = await dbContext.OutboxMessages.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TenantKey == tenant && x.IdempotencyKey == key, cancellationToken);
        if (existing is not null)
        {
            return ToRecord(existing);
        }

        var entity = new AccountingOutboxEntity
        {
            TenantKey = tenant,
            IdempotencyKey = key,
            EventType = record.EventType,
            SourceReferenceNo = record.SourceReferenceNo,
            FinancialYear = record.FinancialYear,
            TotalDebit = record.TotalDebit,
            TotalCredit = record.TotalCredit,
            LineCount = record.LineCount,
            PayloadJson = record.PayloadJson,
            Status = "Pending",
            AttemptCount = 0,
            CreatedUtc = record.CreatedUtc,
            NextAttemptUtc = record.NextAttemptUtc
        };

        dbContext.OutboxMessages.Add(entity);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return ToRecord(entity);
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(entity).State = EntityState.Detached;
            var raced = await dbContext.OutboxMessages.AsNoTracking()
                .SingleAsync(x => x.TenantKey == tenant && x.IdempotencyKey == key, cancellationToken);
            return ToRecord(raced);
        }
    }

    public async Task<IReadOnlyList<AccountingOutboxRecord>> GetDuePendingAsync(
        string? tenantKey, int take, DateTimeOffset nowUtc, CancellationToken cancellationToken = default)
    {
        var query = dbContext.OutboxMessages.AsNoTracking()
            .Where(x => x.Status == "Pending" && x.NextAttemptUtc <= nowUtc);

        if (!string.IsNullOrWhiteSpace(tenantKey))
        {
            var t = tenantKey.Trim().ToLowerInvariant();
            query = query.Where(x => x.TenantKey == t);
        }

        var rows = await query
            .OrderBy(x => x.Id)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(cancellationToken);

        return rows.Select(ToRecord).ToList();
    }

    public async Task<IReadOnlyList<AccountingOutboxRecord>> ListAsync(
        string tenantKey, int take, CancellationToken cancellationToken = default)
    {
        var t = string.IsNullOrWhiteSpace(tenantKey) ? "kapson" : tenantKey.Trim().ToLowerInvariant();
        var rows = await dbContext.OutboxMessages.AsNoTracking()
            .Where(x => x.TenantKey == t)
            .OrderByDescending(x => x.Id)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(cancellationToken);

        return rows.Select(ToRecord).ToList();
    }

    public async Task MarkPostedAsync(
        long id, string? finSysVoucherNumber, DateTimeOffset postedUtc, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.OutboxMessages.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (entity is null) return;

        entity.Status = "Posted";
        entity.FinSysVoucherNumber = finSysVoucherNumber;
        entity.LastError = null;
        entity.PostedUtc = postedUtc;
        entity.AttemptCount++;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkAttemptFailedAsync(
        long id, string error, DateTimeOffset nextAttemptUtc, bool isDeadLetter, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.OutboxMessages.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (entity is null) return;

        entity.AttemptCount++;
        entity.Status = isDeadLetter ? "Failed" : "Pending";
        entity.LastError = error.Length > 980 ? error[..980] : error;
        entity.NextAttemptUtc = nextAttemptUtc;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static AccountingOutboxRecord ToRecord(AccountingOutboxEntity e) => new()
    {
        Id = e.Id,
        TenantKey = e.TenantKey,
        IdempotencyKey = e.IdempotencyKey,
        EventType = e.EventType,
        SourceReferenceNo = e.SourceReferenceNo,
        FinancialYear = e.FinancialYear,
        TotalDebit = e.TotalDebit,
        TotalCredit = e.TotalCredit,
        LineCount = e.LineCount,
        PayloadJson = e.PayloadJson,
        Status = e.Status,
        AttemptCount = e.AttemptCount,
        FinSysVoucherNumber = e.FinSysVoucherNumber,
        LastError = e.LastError,
        CreatedUtc = e.CreatedUtc,
        NextAttemptUtc = e.NextAttemptUtc,
        PostedUtc = e.PostedUtc
    };
}
