using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.ITF.Admin;

public interface ISupportTicketRepository
{
    Task<IReadOnlyList<SupportTicketRecord>> ListAsync(
        string tenantKey, long? employeeId, string? status, CancellationToken cancellationToken = default);

    Task<long> CreateAsync(
        SupportTicketRecord record, CancellationToken cancellationToken = default);

    Task<SupportTicketRecord?> ResolveAsync(
        string tenantKey, long ticketId, string status, string? resolutionNotes,
        string? assignedToUserId, DateTimeOffset resolvedUtc, CancellationToken cancellationToken = default);
}
