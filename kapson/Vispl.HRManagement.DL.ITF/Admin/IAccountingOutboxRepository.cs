using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.DL.ITF.Admin;

public interface IAccountingOutboxRepository
{
    Task<AccountingOutboxRecord> EnqueueAsync(AccountingOutboxRecord record, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AccountingOutboxRecord>> GetDuePendingAsync(string? tenantKey, int take, DateTimeOffset nowUtc, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AccountingOutboxRecord>> ListAsync(string tenantKey, int take, CancellationToken cancellationToken = default);
    Task MarkPostedAsync(long id, string? finSysVoucherNumber, DateTimeOffset postedUtc, CancellationToken cancellationToken = default);
    Task MarkAttemptFailedAsync(long id, string error, DateTimeOffset nextAttemptUtc, bool isDeadLetter, CancellationToken cancellationToken = default);
}
