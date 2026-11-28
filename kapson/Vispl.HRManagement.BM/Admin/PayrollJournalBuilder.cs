using System.Globalization;
using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.BM.Admin;

public sealed record PayrollAccrualInputLine(
    string EmployeeNumber,
    string CompanyCode,
    string LocationCode,
    string DepartmentCode,
    string CostCentreCode,
    decimal Basic,
    decimal Hra,
    decimal Gross,
    decimal Pf,
    decimal Esi,
    decimal Tds,
    decimal Deductions,
    decimal NetPayable,
    IReadOnlyList<PayrollAccrualLoanRecovery> LoanRecoveries);

public sealed record PayrollAccrualLoanRecovery(
    string LoanType,
    string VoucherNo,
    decimal Amount);

/// <summary>
/// Pure deterministic double-entry accounting journal builder for VISPL HRMS.
/// Guarantees strict DR == CR balance before any message enters integration.AccountingOutbox,
/// and enforces salary confidentiality by aggregating payroll lines to (Location, Department, CostCentre)
/// while preserving EmployeeNumber sub-ledger codes exclusively on Employee Loan/Advance entries.
/// </summary>
public static class PayrollJournalBuilder
{
    public const string SourceSystem = "VISPL_HRMS";

    public static string ComputeIndianFinancialYear(DateOnly date)
    {
        var startYear = date.Month >= 4 ? date.Year : date.Year - 1;
        return $"FY{startYear}-{(startYear + 1) % 100:D2}";
    }

    public static JournalBatchEnvelope BuildPayrollAccrual(
        string tenantKey,
        long runId,
        int year,
        int month,
        string approvedBy,
        DateTimeOffset approvedUtc,
        IReadOnlyList<PayrollAccrualInputLine> inputLines)
    {
        var tenant = NormalizeTenant(tenantKey);
        var postingDate = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var fy = ComputeIndianFinancialYear(postingDate);
        var period = $"{year:D4}-{month:D2}";
        var companyCode = inputLines
            .Select(x => x.CompanyCode)
            .FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)) ?? "KAPSON-RETAIL";

        var lines = new List<JournalLineItem>();

        // Aggregate salary expense & statutory/net liabilities by (Location, Department, CostCentre)
        // so individual employee salaries are NEVER exposed in Finance GL!
        var groups = inputLines.GroupBy(
            x => (
                Loc: NormalizeCode(x.LocationCode, "HQ"),
                Dept: NormalizeCode(x.DepartmentCode, "UNASSIGNED"),
                Cc: NormalizeCode(x.CostCentreCode, $"CC-{NormalizeCode(x.LocationCode, "HQ")}")
            ));

        foreach (var group in groups.OrderBy(g => g.Key.Loc, StringComparer.Ordinal).ThenBy(g => g.Key.Dept, StringComparer.Ordinal))
        {
            var (loc, dept, cc) = group.Key;
            var headcount = group.Count();

            var basic = Round2(group.Sum(x => x.Basic));
            var hra = Round2(group.Sum(x => x.Hra));
            var gross = Round2(group.Sum(x => x.Gross));
            var allowances = Round2(gross - basic - hra);

            var pf = Round2(group.Sum(x => x.Pf));
            var esi = Round2(group.Sum(x => x.Esi));
            var tds = Round2(group.Sum(x => x.Tds));
            var deductions = Round2(group.Sum(x => x.Deductions));
            var netPayable = Round2(gross - deductions);
            var loanTotalInGroup = Round2(group.SelectMany(x => x.LoanRecoveries).Sum(r => r.Amount));
            var otherDeductions = Round2(deductions - pf - esi - tds - loanTotalInGroup);

            AddIfPositive(lines, AccountingNaturalKeys.ExpSalaryBasic, "DR", basic, loc, dept, cc, null, null,
                $"Monthly basic salary accrual ({period}, {headcount} staff, {loc}/{dept})");
            AddIfPositive(lines, AccountingNaturalKeys.ExpSalaryHra, "DR", hra, loc, dept, cc, null, null,
                $"Monthly HRA accrual ({period}, {headcount} staff, {loc}/{dept})");
            AddIfPositive(lines, AccountingNaturalKeys.ExpSalaryAllowances, "DR", allowances, loc, dept, cc, null, null,
                $"Monthly allowances & conveyance accrual ({period}, {headcount} staff, {loc}/{dept})");

            AddIfPositive(lines, AccountingNaturalKeys.LiabPfPayable, "CR", pf, loc, dept, cc, "StatutoryAuthority", "EPFO",
                $"Employee PF deduction payable ({period}, {loc}/{dept})");
            AddIfPositive(lines, AccountingNaturalKeys.LiabEsiPayable, "CR", esi, loc, dept, cc, "StatutoryAuthority", "ESIC",
                $"Employee ESI deduction payable ({period}, {loc}/{dept})");
            AddIfPositive(lines, AccountingNaturalKeys.LiabTdsSalary, "CR", tds, loc, dept, cc, "StatutoryAuthority", "TDS-192",
                $"Salary TDS withholding payable ({period}, {loc}/{dept})");
            AddIfPositive(lines, AccountingNaturalKeys.LiabOtherDeductions, "CR", otherDeductions, loc, dept, cc, null, null,
                $"Other payroll deductions clearing ({period}, {loc}/{dept})");
            AddIfPositive(lines, AccountingNaturalKeys.LiabSalaryNet, "CR", netPayable, loc, dept, cc, null, null,
                $"Net salaries payable ({period}, {headcount} staff, {loc}/{dept})");

            // Employee loan/advance EMI recoveries carry EmployeeNumber sub-ledger for reconciliation
            foreach (var emp in group)
            {
                foreach (var rec in emp.LoanRecoveries.Where(r => r.Amount > 0))
                {
                    var key = string.Equals(rec.LoanType, LoanTypes.Advance, StringComparison.OrdinalIgnoreCase)
                        ? AccountingNaturalKeys.AssetEmpAdvance
                        : AccountingNaturalKeys.AssetEmpLoan;

                    AddIfPositive(lines, key, "CR", Round2(rec.Amount), loc, dept, cc, "Employee", emp.EmployeeNumber,
                        $"Payroll EMI recovery ({rec.VoucherNo}, {period})");
                }
            }
        }

        var envelope = new JournalBatchEnvelope(
            IdempotencyKey: $"HRMS:PAYROLL_ACCRUAL:{tenant}:{period}:RUN-{runId}:v1",
            SourceSystem: SourceSystem,
            EventType: AccountingEventTypes.PayrollAccrual,
            TenantKey: tenant,
            CompanyCode: companyCode,
            FinancialYear: fy,
            PostingDate: postingDate,
            CurrencyCode: "INR",
            SourceReferenceNo: $"PAYROLL-{period}-RUN-{runId}",
            ApprovedBy: approvedBy,
            ApprovedUtc: approvedUtc,
            Lines: lines);

        ValidateBalanced(envelope);
        return envelope;
    }

    public static JournalBatchEnvelope BuildPayrollDisbursement(
        string tenantKey,
        string companyCode,
        string referenceNo,
        DateOnly transferDate,
        string transferMode,
        string bankAccountId,
        string bankAccountLabel,
        decimal totalAmount,
        int employeeCount,
        string approvedBy,
        DateTimeOffset approvedUtc)
    {
        var tenant = NormalizeTenant(tenantKey);
        var amount = Round2(totalAmount);
        var fy = ComputeIndianFinancialYear(transferDate);

        var lines = new List<JournalLineItem>
        {
            new(
                NaturalAccountKey: AccountingNaturalKeys.LiabSalaryNet,
                Direction: "DR",
                Amount: amount,
                StoreOrLocationCode: null,
                DepartmentCode: null,
                CostCentreCode: null,
                SubLedgerPartyType: null,
                SubLedgerPartyCode: null,
                Narration: $"Salary bank disbursement settlement {referenceNo} ({employeeCount} employees via {transferMode})"),
            new(
                NaturalAccountKey: AccountingNaturalKeys.CashBankClearing,
                Direction: "CR",
                Amount: amount,
                StoreOrLocationCode: null,
                DepartmentCode: null,
                CostCentreCode: null,
                SubLedgerPartyType: "Bank",
                SubLedgerPartyCode: bankAccountId,
                Narration: $"Bank payout from {bankAccountLabel} · {transferMode} · {referenceNo}")
        };

        var envelope = new JournalBatchEnvelope(
            IdempotencyKey: $"HRMS:PAYROLL_DISB:{tenant}:{referenceNo}",
            SourceSystem: SourceSystem,
            EventType: AccountingEventTypes.PayrollDisbursement,
            TenantKey: tenant,
            CompanyCode: NormalizeCode(companyCode, "KAPSON-RETAIL"),
            FinancialYear: fy,
            PostingDate: transferDate,
            CurrencyCode: "INR",
            SourceReferenceNo: referenceNo,
            ApprovedBy: approvedBy,
            ApprovedUtc: approvedUtc,
            Lines: lines);

        ValidateBalanced(envelope);
        return envelope;
    }

    public static JournalBatchEnvelope BuildLoanDisbursement(
        string tenantKey,
        string companyCode,
        string voucherNo,
        string loanType,
        string employeeNumber,
        string? locationCode,
        string? departmentCode,
        string? costCentreCode,
        decimal principal,
        DateOnly disbursedOn,
        string approvedBy,
        DateTimeOffset approvedUtc)
    {
        var tenant = NormalizeTenant(tenantKey);
        var amount = Round2(principal);
        var fy = ComputeIndianFinancialYear(disbursedOn);
        var isAdvance = string.Equals(loanType, LoanTypes.Advance, StringComparison.OrdinalIgnoreCase);
        var assetKey = isAdvance ? AccountingNaturalKeys.AssetEmpAdvance : AccountingNaturalKeys.AssetEmpLoan;
        var loc = NormalizeCode(locationCode, "HQ");
        var dept = NormalizeCode(departmentCode, "UNASSIGNED");
        var cc = NormalizeCode(costCentreCode, $"CC-{loc}");

        var lines = new List<JournalLineItem>
        {
            new(
                NaturalAccountKey: assetKey,
                Direction: "DR",
                Amount: amount,
                StoreOrLocationCode: loc,
                DepartmentCode: dept,
                CostCentreCode: cc,
                SubLedgerPartyType: "Employee",
                SubLedgerPartyCode: employeeNumber,
                Narration: $"Employee {(isAdvance ? "salary advance" : "loan")} disbursement {voucherNo}"),
            new(
                NaturalAccountKey: AccountingNaturalKeys.CashBankClearing,
                Direction: "CR",
                Amount: amount,
                StoreOrLocationCode: loc,
                DepartmentCode: dept,
                CostCentreCode: cc,
                SubLedgerPartyType: "Employee",
                SubLedgerPartyCode: employeeNumber,
                Narration: $"Disbursement payout for {voucherNo} ({employeeNumber})")
        };

        var envelope = new JournalBatchEnvelope(
            IdempotencyKey: $"HRMS:LOAN_DISB:{tenant}:{voucherNo}",
            SourceSystem: SourceSystem,
            EventType: AccountingEventTypes.LoanDisbursement,
            TenantKey: tenant,
            CompanyCode: NormalizeCode(companyCode, "KAPSON-RETAIL"),
            FinancialYear: fy,
            PostingDate: disbursedOn,
            CurrencyCode: "INR",
            SourceReferenceNo: voucherNo,
            ApprovedBy: approvedBy,
            ApprovedUtc: approvedUtc,
            Lines: lines);

        ValidateBalanced(envelope);
        return envelope;
    }

    public static JournalBatchEnvelope BuildLoanManualRepayment(
        string tenantKey,
        string companyCode,
        string voucherNo,
        string repaymentReference,
        string loanType,
        string employeeNumber,
        string? locationCode,
        string? departmentCode,
        string? costCentreCode,
        decimal amount,
        DateOnly recordedOn,
        string recordedBy,
        DateTimeOffset recordedUtc)
    {
        var tenant = NormalizeTenant(tenantKey);
        var rounded = Round2(amount);
        var fy = ComputeIndianFinancialYear(recordedOn);
        var isAdvance = string.Equals(loanType, LoanTypes.Advance, StringComparison.OrdinalIgnoreCase);
        var assetKey = isAdvance ? AccountingNaturalKeys.AssetEmpAdvance : AccountingNaturalKeys.AssetEmpLoan;
        var loc = NormalizeCode(locationCode, "HQ");
        var dept = NormalizeCode(departmentCode, "UNASSIGNED");
        var cc = NormalizeCode(costCentreCode, $"CC-{loc}");

        var lines = new List<JournalLineItem>
        {
            new(
                NaturalAccountKey: AccountingNaturalKeys.CashBankClearing,
                Direction: "DR",
                Amount: rounded,
                StoreOrLocationCode: loc,
                DepartmentCode: dept,
                CostCentreCode: cc,
                SubLedgerPartyType: "Employee",
                SubLedgerPartyCode: employeeNumber,
                Narration: $"Manual {(isAdvance ? "advance" : "loan")} repayment received ({voucherNo})"),
            new(
                NaturalAccountKey: assetKey,
                Direction: "CR",
                Amount: rounded,
                StoreOrLocationCode: loc,
                DepartmentCode: dept,
                CostCentreCode: cc,
                SubLedgerPartyType: "Employee",
                SubLedgerPartyCode: employeeNumber,
                Narration: $"Sub-ledger credit for manual repayment ({voucherNo})")
        };

        var envelope = new JournalBatchEnvelope(
            IdempotencyKey: $"HRMS:LOAN_REPAY:{tenant}:{voucherNo}:{repaymentReference}",
            SourceSystem: SourceSystem,
            EventType: AccountingEventTypes.LoanRecovery,
            TenantKey: tenant,
            CompanyCode: NormalizeCode(companyCode, "KAPSON-RETAIL"),
            FinancialYear: fy,
            PostingDate: recordedOn,
            CurrencyCode: "INR",
            SourceReferenceNo: $"{voucherNo}-{repaymentReference}",
            ApprovedBy: recordedBy,
            ApprovedUtc: recordedUtc,
            Lines: lines);

        ValidateBalanced(envelope);
        return envelope;
    }

    public static (decimal TotalDebit, decimal TotalCredit) ValidateBalanced(JournalBatchEnvelope envelope)
    {
        if (string.IsNullOrWhiteSpace(envelope.IdempotencyKey))
            throw new InvalidOperationException("Accounting journal IdempotencyKey is required.");
        if (envelope.Lines is null || envelope.Lines.Count < 2)
            throw new InvalidOperationException("Accounting journal must contain at least one debit and one credit line.");

        decimal dr = 0m;
        decimal cr = 0m;
        foreach (var line in envelope.Lines)
        {
            if (line.Amount <= 0m)
                throw new InvalidOperationException($"Journal line '{line.NaturalAccountKey}' must have a strictly positive amount.");

            if (string.Equals(line.Direction, "DR", StringComparison.OrdinalIgnoreCase))
                dr += line.Amount;
            else if (string.Equals(line.Direction, "CR", StringComparison.OrdinalIgnoreCase))
                cr += line.Amount;
            else
                throw new InvalidOperationException($"Unsupported journal direction '{line.Direction}'. Use 'DR' or 'CR'.");
        }

        dr = Round2(dr);
        cr = Round2(cr);
        if (dr <= 0m || dr != cr)
        {
            throw new InvalidOperationException(
                $"Unbalanced accounting journal '{envelope.IdempotencyKey}': DR {dr.ToString("F2", CultureInfo.InvariantCulture)} != CR {cr.ToString("F2", CultureInfo.InvariantCulture)}.");
        }

        return (dr, cr);
    }

    private static void AddIfPositive(
        List<JournalLineItem> lines,
        string naturalKey,
        string direction,
        decimal amount,
        string loc,
        string dept,
        string cc,
        string? partyType,
        string? partyCode,
        string narration)
    {
        if (amount <= 0m) return;
        lines.Add(new JournalLineItem(naturalKey, direction, amount, loc, dept, cc, partyType, partyCode, narration));
    }

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string NormalizeTenant(string? tenant) =>
        string.IsNullOrWhiteSpace(tenant) ? "kapson" : tenant.Trim().ToLowerInvariant();

    private static string NormalizeCode(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().ToUpperInvariant();
}
