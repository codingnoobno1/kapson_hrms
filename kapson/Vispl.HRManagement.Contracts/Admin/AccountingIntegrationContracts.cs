namespace Vispl.HRManagement.Contracts.Admin;

public static class AccountingEventTypes
{
    public const string PayrollAccrual = "PayrollAccrual";
    public const string PayrollDisbursement = "PayrollDisbursement";
    public const string LoanDisbursement = "LoanDisbursement";
    public const string LoanRecovery = "LoanRecovery";
}

/// <summary>
/// Semantic logical account keys emitted by VISPL HRMS.
/// FinSys maps these keys per tenant/company to real Chart-of-Accounts GL codes,
/// keeping HRMS completely decoupled from client-specific GL numbering.
/// </summary>
public static class AccountingNaturalKeys
{
    public const string ExpSalaryBasic = "EXP_SALARY_BASIC";
    public const string ExpSalaryHra = "EXP_SALARY_HRA";
    public const string ExpSalaryAllowances = "EXP_SALARY_ALLOWANCES";
    public const string LiabPfPayable = "LIAB_PF_PAYABLE";
    public const string LiabEsiPayable = "LIAB_ESI_PAYABLE";
    public const string LiabTdsSalary = "LIAB_TDS_SALARY";
    public const string LiabOtherDeductions = "LIAB_OTHER_DEDUCTIONS";
    public const string LiabSalaryNet = "LIAB_SALARY_NET";
    public const string AssetEmpLoan = "ASSET_EMP_LOAN";
    public const string AssetEmpAdvance = "ASSET_EMP_ADVANCE";
    public const string CashBankClearing = "CASH_BANK_CLEARING";
}

public sealed record JournalBatchEnvelope(
    string IdempotencyKey,
    string SourceSystem,
    string EventType,
    string TenantKey,
    string CompanyCode,
    string FinancialYear,
    DateOnly PostingDate,
    string CurrencyCode,
    string SourceReferenceNo,
    string ApprovedBy,
    DateTimeOffset ApprovedUtc,
    IReadOnlyList<JournalLineItem> Lines);

public sealed record JournalLineItem(
    string NaturalAccountKey,
    string Direction,
    decimal Amount,
    string? StoreOrLocationCode,
    string? DepartmentCode,
    string? CostCentreCode,
    string? SubLedgerPartyType,
    string? SubLedgerPartyCode,
    string Narration);

public sealed record JournalSubmissionReceipt(
    string IdempotencyKey,
    string Status,
    string? FinSysVoucherNumber,
    decimal TotalDebit,
    decimal TotalCredit,
    DateTimeOffset ProcessedUtc,
    IReadOnlyList<string> Errors);

public sealed record AccountingOutboxEntryDto(
    long Id,
    string TenantKey,
    string IdempotencyKey,
    string EventType,
    string SourceReferenceNo,
    string FinancialYear,
    decimal TotalDebit,
    decimal TotalCredit,
    int LineCount,
    string Status,
    int AttemptCount,
    string? FinSysVoucherNumber,
    string? LastError,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? PostedUtc);

public sealed record AccountingDispatchResultDto(
    int Attempted,
    int Posted,
    int Failed,
    bool TransportEnabled,
    DateTimeOffset DispatchedUtc);
