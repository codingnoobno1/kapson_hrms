using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vispl.HRManagement.Api.Admin.Controllers;
using Vispl.HRManagement.BM.Admin;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.Identity.Sso;
using Vispl.HRManagement.VO.Admin;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class EnterprisePhase3FinSysOutboxTests
{
    private sealed class InMemoryOutboxRepo : IAccountingOutboxRepository
    {
        private long _seq;
        public List<AccountingOutboxRecord> Items { get; } = [];

        public Task<AccountingOutboxRecord> EnqueueAsync(AccountingOutboxRecord record, CancellationToken cancellationToken = default)
        {
            var existing = Items.FirstOrDefault(x => x.TenantKey == record.TenantKey && x.IdempotencyKey == record.IdempotencyKey);
            if (existing is not null) return Task.FromResult(existing);
            record.Id = ++_seq;
            Items.Add(record);
            return Task.FromResult(record);
        }

        public Task<IReadOnlyList<AccountingOutboxRecord>> GetDuePendingAsync(string? tenantKey, int take, DateTimeOffset nowUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AccountingOutboxRecord>>(
                Items.Where(x => x.Status == "Pending" && x.NextAttemptUtc <= nowUtc &&
                                 (string.IsNullOrWhiteSpace(tenantKey) || x.TenantKey == tenantKey)).Take(take).ToList());

        public Task<IReadOnlyList<AccountingOutboxRecord>> ListAsync(string tenantKey, int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AccountingOutboxRecord>>(
                Items.Where(x => x.TenantKey == tenantKey).OrderByDescending(x => x.Id).Take(take).ToList());

        public Task MarkPostedAsync(long id, string? finSysVoucherNumber, DateTimeOffset postedUtc, CancellationToken cancellationToken = default)
        {
            var item = Items.Single(x => x.Id == id);
            item.Status = "Posted";
            item.FinSysVoucherNumber = finSysVoucherNumber;
            item.PostedUtc = postedUtc;
            item.AttemptCount++;
            return Task.CompletedTask;
        }

        public Task MarkAttemptFailedAsync(long id, string error, DateTimeOffset nextAttemptUtc, bool isDeadLetter, CancellationToken cancellationToken = default)
        {
            var item = Items.Single(x => x.Id == id);
            item.AttemptCount++;
            item.Status = isDeadLetter ? "Failed" : "Pending";
            item.LastError = error;
            item.NextAttemptUtc = nextAttemptUtc;
            return Task.CompletedTask;
        }
    }

    private sealed class StubTransport(bool enabled, Func<JournalBatchEnvelope, JournalSubmissionReceipt>? submit = null) : IAccountingJournalTransport
    {
        public bool IsEnabled => enabled;
        public int Calls { get; private set; }

        public Task<JournalSubmissionReceipt> SubmitAsync(JournalBatchEnvelope envelope, CancellationToken cancellationToken = default)
        {
            Calls++;
            var receipt = submit?.Invoke(envelope)
                ?? new JournalSubmissionReceipt(envelope.IdempotencyKey, "Accepted", "JV-HRMS-261128-100001", 100m, 100m, DateTimeOffset.UtcNow, []);
            return Task.FromResult(receipt);
        }
    }

    private sealed class StubTokenValidator(ServiceTokenValidationResult result) : IEnterpriseSsoTokenValidator
    {
        public string? CapturedScope { get; private set; }

        public Task<ServiceTokenValidationResult> ValidateServiceTokenAsync(
            string? authorizationHeader, string requiredScope, CancellationToken cancellationToken = default)
        {
            CapturedScope = requiredScope;
            return Task.FromResult(result);
        }
    }

    private sealed class StubSummaryService : IKapmanageSummaryService
    {
        public Task<KapmanageHrmsSummaryDto> GetSummaryAsync(string tenantKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(new KapmanageHrmsSummaryDto(tenantKey, 10, 2, 5, 1, 1, true, "OK", DateTimeOffset.UtcNow));
    }

    [Fact]
    public void PayrollJournalBuilder_Builds_Balanced_Aggregated_Accrual_With_SalaryConfidentiality_And_LoanSubLedger()
    {
        var inputs = new List<PayrollAccrualInputLine>
        {
            // Two employees at STR-CHD-01 / RETAIL -> MUST aggregate salaries (no individual EmployeeNumber on salary lines!)
            new("EMP-1001", "KAPSON-RETAIL", "STR-CHD-01", "RETAIL", "CC-STR-CHD-01",
                Basic: 30000m, Hra: 12000m, Gross: 50000m, Pf: 1800m, Esi: 0m, Tds: 1200m, Deductions: 3000m, NetPayable: 47000m,
                LoanRecoveries: []),
            new("EMP-1002", "KAPSON-RETAIL", "STR-CHD-01", "RETAIL", "CC-STR-CHD-01",
                Basic: 20000m, Hra: 8000m, Gross: 35000m, Pf: 1800m, Esi: 263m, Tds: 0m, Deductions: 7063m, NetPayable: 27937m,
                LoanRecoveries: [new PayrollAccrualLoanRecovery(LoanTypes.Loan, "LN-2026-0001", 5000m)]),
            // One employee at STR-GGN-01 / DIGITAL
            new("EMP-1003", "KAPSON-RETAIL", "STR-GGN-01", "DIGITAL", "CC-STR-GGN-01",
                Basic: 40000m, Hra: 16000m, Gross: 60000m, Pf: 1800m, Esi: 0m, Tds: 3200m, Deductions: 5500m, NetPayable: 54500m,
                LoanRecoveries: [new PayrollAccrualLoanRecovery(LoanTypes.Advance, "LA-2026-0002", 500m)])
        };

        var env = PayrollJournalBuilder.BuildPayrollAccrual("kapson", 14, 2026, 11, "KPS-HR-0601", DateTimeOffset.UtcNow, inputs);

        Assert.Equal("HRMS:PAYROLL_ACCRUAL:kapson:2026-11:RUN-14:v1", env.IdempotencyKey);
        Assert.Equal("FY2026-27", env.FinancialYear);
        Assert.Equal(new DateOnly(2026, 11, 30), env.PostingDate);

        var (dr, cr) = PayrollJournalBuilder.ValidateBalanced(env);
        Assert.Equal(145000m, dr);
        Assert.Equal(145000m, cr);

        // Salary confidentiality: NO salary or net-payable line carries an individual EmployeeNumber!
        var salaryLines = env.Lines.Where(l =>
            l.NaturalAccountKey is AccountingNaturalKeys.ExpSalaryBasic or AccountingNaturalKeys.ExpSalaryHra
                or AccountingNaturalKeys.ExpSalaryAllowances or AccountingNaturalKeys.LiabSalaryNet).ToList();
        Assert.All(salaryLines, l => Assert.Null(l.SubLedgerPartyCode));

        // STR-CHD-01 Basic is aggregated (30,000 + 20,000 = 50,000)
        var chdBasic = env.Lines.Single(l => l.StoreOrLocationCode == "STR-CHD-01" && l.NaturalAccountKey == AccountingNaturalKeys.ExpSalaryBasic);
        Assert.Equal(50000m, chdBasic.Amount);

        // Loan & Advance recoveries carry EmployeeNumber sub-ledger for reconciliation
        var loanLine = env.Lines.Single(l => l.NaturalAccountKey == AccountingNaturalKeys.AssetEmpLoan);
        Assert.Equal("CR", loanLine.Direction);
        Assert.Equal(5000m, loanLine.Amount);
        Assert.Equal("Employee", loanLine.SubLedgerPartyType);
        Assert.Equal("EMP-1002", loanLine.SubLedgerPartyCode);

        var advLine = env.Lines.Single(l => l.NaturalAccountKey == AccountingNaturalKeys.AssetEmpAdvance);
        Assert.Equal("EMP-1003", advLine.SubLedgerPartyCode);
        Assert.Equal(500m, advLine.Amount);
    }

    [Fact]
    public void PayrollJournalBuilder_Builds_Balanced_Disbursement_And_Loan_Journals_And_Rejects_Unbalanced()
    {
        var disb = PayrollJournalBuilder.BuildPayrollDisbursement(
            "kapson", "KAPSON-RETAIL", "TXN-20261128-123456", new DateOnly(2026, 11, 30), "NEFT",
            "1", "HDFC Salary A/C", 129437m, 3, "KPS-HR-0601", DateTimeOffset.UtcNow);
        Assert.Equal((129437m, 129437m), PayrollJournalBuilder.ValidateBalanced(disb));

        var loan = PayrollJournalBuilder.BuildLoanDisbursement(
            "kapson", "KAPSON-RETAIL", "LN-2026-0001", LoanTypes.Loan, "EMP-1002",
            "STR-CHD-01", "RETAIL", "CC-STR-CHD-01", 25000m, new DateOnly(2026, 11, 15), "KPS-HR-0601", DateTimeOffset.UtcNow);
        Assert.Equal((25000m, 25000m), PayrollJournalBuilder.ValidateBalanced(loan));
        Assert.Equal("FY2026-27", loan.FinancialYear);
        Assert.Equal("FY2026-27", PayrollJournalBuilder.ComputeIndianFinancialYear(new DateOnly(2027, 2, 15)));

        var bad = loan with
        {
            Lines = [loan.Lines[0], loan.Lines[1] with { Amount = 24000m }]
        };
        Assert.Throws<InvalidOperationException>(() => PayrollJournalBuilder.ValidateBalanced(bad));
    }

    [Fact]
    public async Task AccountingOutboxService_Respects_Standalone_NoOp_And_Dispatches_Or_Retries_When_Federated()
    {
        var repo = new InMemoryOutboxRepo();
        var loan = PayrollJournalBuilder.BuildLoanDisbursement(
            "kapson", "KAPSON-RETAIL", "LN-2026-0007", LoanTypes.Loan, "EMP-1005",
            "STR-CHD-02", "RETAIL", "CC-STR-CHD-02", 15000m, new DateOnly(2026, 11, 20), "KPS-HR-0601", DateTimeOffset.UtcNow);

        // Standalone mode: enqueue succeeds locally, dispatch is a strict no-op (0 HTTP calls)
        var disabledTransport = new StubTransport(enabled: false);
        var standaloneSvc = new AccountingOutboxService(repo, disabledTransport);
        await standaloneSvc.EnqueueEnvelopeAsync(loan);
        await standaloneSvc.EnqueueEnvelopeAsync(loan); // idempotent duplicate enqueue
        Assert.Single(repo.Items);

        var standaloneRes = await standaloneSvc.DispatchPendingAsync("kapson");
        Assert.False(standaloneRes.TransportEnabled);
        Assert.Equal(0, disabledTransport.Calls);
        Assert.Equal("Pending", repo.Items[0].Status);

        // Federated mode: Accepted marks Posted with FinSysVoucherNumber
        var liveTransport = new StubTransport(enabled: true, env => new JournalSubmissionReceipt(
            env.IdempotencyKey, "Accepted", "JV-HRMS-261128-777777", 15000m, 15000m, DateTimeOffset.UtcNow, []));
        var fedSvc = new AccountingOutboxService(repo, liveTransport);
        var fedRes = await fedSvc.DispatchPendingAsync("kapson");

        Assert.True(fedRes.TransportEnabled);
        Assert.Equal(1, fedRes.Posted);
        Assert.Equal("Posted", repo.Items[0].Status);
        Assert.Equal("JV-HRMS-261128-777777", repo.Items[0].FinSysVoucherNumber);
    }

    [Fact]
    public async Task KapmanageIntegrationController_Enforces_M2M_Scopes_On_Accounting_Outbox_And_Dispatch()
    {
        var repo = new InMemoryOutboxRepo();
        var outboxSvc = new AccountingOutboxService(repo, new StubTransport(enabled: true));

        var unauth = new KapmanageIntegrationController(
            new StubTokenValidator(new(false, null, 401, "Missing Bearer")),
            new StubSummaryService(),
            accountingOutbox: outboxSvc)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Assert.Equal(401, Assert.IsType<ObjectResult>(await unauth.GetAccountingOutbox("kapson")).StatusCode);

        var okValidator = new StubTokenValidator(new(true, new ClaimsPrincipal(), 200, null));
        var okCtrl = new KapmanageIntegrationController(okValidator, new StubSummaryService(), accountingOutbox: outboxSvc)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var listRes = Assert.IsType<OkObjectResult>(await okCtrl.GetAccountingOutbox("kapson"));
        Assert.Equal("hrms.admin.read", okValidator.CapturedScope);
        Assert.IsAssignableFrom<IReadOnlyList<AccountingOutboxEntryDto>>(listRes.Value);

        var dispRes = Assert.IsType<OkObjectResult>(await okCtrl.DispatchAccountingOutbox("kapson"));
        Assert.Equal("hrms.masters.sync", okValidator.CapturedScope);
        Assert.IsType<AccountingDispatchResultDto>(dispRes.Value);
    }
}
