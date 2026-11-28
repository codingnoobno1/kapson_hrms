using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.BM.ITF.Admin;

/// <summary>
/// Outbound FinSys accounting transport. Implemented in Vispl.HRManagement.Identity via RS256 M2M
/// client_credentials when EnterpriseSso:Enabled = true, and strictly disabled (no-op) in Standalone mode.
/// </summary>
public interface IAccountingJournalTransport
{
    bool IsEnabled { get; }
    Task<JournalSubmissionReceipt> SubmitAsync(JournalBatchEnvelope envelope, CancellationToken cancellationToken = default);
}

public interface IAccountingOutboxService
{
    Task EnqueueEnvelopeAsync(JournalBatchEnvelope envelope, CancellationToken cancellationToken = default);
    Task<AccountingDispatchResultDto> DispatchPendingAsync(string? tenantKey = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AccountingOutboxEntryDto>> GetOutboxAsync(string tenantKey, int take = 50, CancellationToken cancellationToken = default);
}
