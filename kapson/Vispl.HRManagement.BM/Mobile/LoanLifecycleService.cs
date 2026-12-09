using System.Globalization;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.Contracts.Mobile.Payroll;
using Vispl.HRManagement.Contracts.Mobile.Shared;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.BM.Mobile;

public sealed class LoanLifecycleService(
    ILoanRepository loans,
    IHrAuditService audit) : ILoanLifecycleService
{
    public async Task<IReadOnlyList<LoanSuretyDto>> GetSuretiesAsync(MobileCallerContext caller, long loanId, CancellationToken ct)
    {
        var rows = await loans.GetSuretiesAsync(caller.TenantKey, loanId, ct);
        return rows.Select(x => new LoanSuretyDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.LoanId, x.SuretyName, x.Relation,
            x.PhoneNumber, x.Address, x.IsPrimary, x.CreatedUtc)).ToList();
    }

    public async Task<MutationResultDto> AddSuretyAsync(MobileCallerContext caller, long loanId, AddLoanSuretyRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var id = await loans.AddSuretyAsync(new LoanSuretyRecord(
            0, caller.TenantKey, loanId, request.SuretyName.Trim(), request.Relation?.Trim(),
            request.PhoneNumber?.Trim(), request.Address?.Trim(), request.IsPrimary, now), ct);
        await audit.LogChangeAsync(caller, "payroll", "LoanSureties", id.ToString(CultureInfo.InvariantCulture), "Create", null, request, ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), "Saved", null, now, $"Surety '{request.SuretyName.Trim()}' recorded.");
    }

    public async Task<IReadOnlyList<LoanApprovalActionDto>> GetApprovalActionsAsync(MobileCallerContext caller, long loanId, CancellationToken ct)
    {
        var rows = await loans.GetApprovalActionsAsync(caller.TenantKey, loanId, ct);
        return rows.Select(x => new LoanApprovalActionDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.LoanId, x.StepOrder, x.ApproverUserId,
            x.ApproverName, x.Action, x.Remarks, x.ActedUtc)).ToList();
    }

    public async Task<MutationResultDto> AddApprovalActionAsync(MobileCallerContext caller, long loanId, AddLoanApprovalActionRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var id = await loans.AddApprovalActionAsync(new LoanApprovalActionRecord(
            0, caller.TenantKey, loanId, request.StepOrder, caller.UserId, caller.UserId,
            request.Action.Trim(), request.Remarks?.Trim(), now), ct);
        await audit.LogChangeAsync(caller, "payroll", "LoanApprovalActions", id.ToString(CultureInfo.InvariantCulture), request.Action.Trim(), null, request, ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), request.Action.Trim(), null, now, $"Loan approval step {request.StepOrder} recorded.");
    }

    public async Task<IReadOnlyList<LoanClearanceDto>> GetClearancesAsync(MobileCallerContext caller, long loanId, CancellationToken ct)
    {
        var rows = await loans.GetClearancesAsync(caller.TenantKey, loanId, ct);
        return rows.Select(x => new LoanClearanceDto(
            x.Id.ToString(CultureInfo.InvariantCulture), x.LoanId, x.AmountPaid, x.PaymentDate,
            x.PaymentMethod, x.ReferenceChequeNo, x.Remarks, x.RecordedBy, x.RecordedUtc)).ToList();
    }

    public async Task<MutationResultDto> AddClearanceAsync(MobileCallerContext caller, long loanId, AddLoanClearanceRequest request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var payDate = request.PaymentDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var id = await loans.AddClearanceAsync(new LoanClearanceRecord(
            0, caller.TenantKey, loanId, request.AmountPaid, payDate,
            string.IsNullOrWhiteSpace(request.PaymentMethod) ? "BankTransfer" : request.PaymentMethod.Trim(),
            request.ReferenceChequeNo?.Trim(), request.Remarks?.Trim(), caller.UserId, now), ct);
        await audit.LogChangeAsync(caller, "payroll", "LoanClearanceRecords", id.ToString(CultureInfo.InvariantCulture), "Clearance", null, request, ct);
        return new MutationResultDto(id.ToString(CultureInfo.InvariantCulture), "Recorded", null, now, $"Clearance of {request.AmountPaid:N2} recorded.");
    }
}
