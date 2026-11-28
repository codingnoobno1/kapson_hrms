namespace Vispl.HRManagement.VO.Admin;

public sealed class AccountingOutboxRecord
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
    public string Status { get; set; } = "Pending"; // Pending | Posted | Failed
    public int AttemptCount { get; set; }
    public string? FinSysVoucherNumber { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset NextAttemptUtc { get; set; }
    public DateTimeOffset? PostedUtc { get; set; }
}
