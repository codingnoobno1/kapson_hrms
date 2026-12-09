using Vispl.HRManagement.Contracts.Mobile.Operations;

namespace Vispl.HRManagement.BM.ITF.Mobile;

public interface IHrSupportTicketService
{
    Task<IReadOnlyList<HrSupportTicketDto>> ListAsync(MobileCallerContext caller, long? employeeId, string? status, CancellationToken ct);
    Task<HrSupportTicketDto> CreateAsync(MobileCallerContext caller, CreateHrSupportTicketRequest request, CancellationToken ct);
    Task<HrSupportTicketDto?> ResolveAsync(MobileCallerContext caller, long ticketId, ResolveHrSupportTicketRequest request, CancellationToken ct);
}
