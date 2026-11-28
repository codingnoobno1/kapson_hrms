using System.Text.Json;
using Microsoft.Extensions.Logging;
using Vispl.HRManagement.BM.ITF.Admin;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.VO.Admin;

namespace Vispl.HRManagement.BM.Admin;

public sealed class AccountingOutboxService(
    IAccountingOutboxRepository repository,
    IAccountingJournalTransport? transport = null,
    ILogger<AccountingOutboxService>? logger = null) : IAccountingOutboxService
{
    private const int MaxAttempts = 10;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task EnqueueEnvelopeAsync(JournalBatchEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var (totalDr, totalCr) = PayrollJournalBuilder.ValidateBalanced(envelope);
        var now = DateTimeOffset.UtcNow;

        await repository.EnqueueAsync(new AccountingOutboxRecord
        {
            TenantKey = envelope.TenantKey,
            IdempotencyKey = envelope.IdempotencyKey,
            EventType = envelope.EventType,
            SourceReferenceNo = envelope.SourceReferenceNo,
            FinancialYear = envelope.FinancialYear,
            TotalDebit = totalDr,
            TotalCredit = totalCr,
            LineCount = envelope.Lines.Count,
            PayloadJson = JsonSerializer.Serialize(envelope, JsonOptions),
            Status = "Pending",
            CreatedUtc = now,
            NextAttemptUtc = now
        }, cancellationToken);

        logger?.LogInformation("Enqueued balanced accounting outbox batch {EventType} ({Key}): DR={Dr}, CR={Cr}, lines={Lines}.",
            envelope.EventType, envelope.IdempotencyKey, totalDr, totalCr, envelope.Lines.Count);
    }

    public async Task<AccountingDispatchResultDto> DispatchPendingAsync(
        string? tenantKey = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        if (transport is null || !transport.IsEnabled)
        {
            return new AccountingDispatchResultDto(0, 0, 0, TransportEnabled: false, now);
        }

        var due = await repository.GetDuePendingAsync(tenantKey, take: 25, nowUtc: now, cancellationToken);
        var posted = 0;
        var failed = 0;

        foreach (var item in due)
        {
            try
            {
                var envelope = JsonSerializer.Deserialize<JournalBatchEnvelope>(item.PayloadJson, JsonOptions)
                    ?? throw new InvalidOperationException("Corrupt accounting outbox payload.");

                var receipt = await transport.SubmitAsync(envelope, cancellationToken);

                if (string.Equals(receipt.Status, "Accepted", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(receipt.Status, "DuplicateIgnored", StringComparison.OrdinalIgnoreCase))
                {
                    await repository.MarkPostedAsync(item.Id, receipt.FinSysVoucherNumber, DateTimeOffset.UtcNow, cancellationToken);
                    posted++;
                    logger?.LogInformation("FinSys {Status} accounting batch {Key} -> Voucher {Voucher}.",
                        receipt.Status, item.IdempotencyKey, receipt.FinSysVoucherNumber);
                }
                else if (string.Equals(receipt.Status, "ValidationFailed", StringComparison.OrdinalIgnoreCase))
                {
                    var err = receipt.Errors.Count > 0 ? string.Join("; ", receipt.Errors) : "ValidationFailed by FinSys.";
                    await repository.MarkAttemptFailedAsync(item.Id, err, DateTimeOffset.UtcNow.AddHours(24), isDeadLetter: true, cancellationToken);
                    failed++;
                    logger?.LogWarning("FinSys rejected accounting batch {Key} with ValidationFailed: {Err}.", item.IdempotencyKey, err);
                }
                else
                {
                    var err = receipt.Errors.Count > 0 ? string.Join("; ", receipt.Errors) : $"Transient FinSys status '{receipt.Status}'.";
                    await ScheduleRetryAsync(item, err, cancellationToken);
                    failed++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await ScheduleRetryAsync(item, ex.Message, cancellationToken);
                failed++;
                logger?.LogWarning(ex, "Transient error dispatching accounting batch {Key}; scheduled retry.", item.IdempotencyKey);
            }
        }

        return new AccountingDispatchResultDto(due.Count, posted, failed, TransportEnabled: true, DateTimeOffset.UtcNow);
    }

    public async Task<IReadOnlyList<AccountingOutboxEntryDto>> GetOutboxAsync(
        string tenantKey,
        int take = 50,
        CancellationToken cancellationToken = default)
    {
        var rows = await repository.ListAsync(tenantKey, take, cancellationToken);
        return rows.Select(x => new AccountingOutboxEntryDto(
            x.Id,
            x.TenantKey,
            x.IdempotencyKey,
            x.EventType,
            x.SourceReferenceNo,
            x.FinancialYear,
            x.TotalDebit,
            x.TotalCredit,
            x.LineCount,
            x.Status,
            x.AttemptCount,
            x.FinSysVoucherNumber,
            x.LastError,
            x.CreatedUtc,
            x.PostedUtc)).ToList();
    }

    private Task ScheduleRetryAsync(AccountingOutboxRecord item, string error, CancellationToken cancellationToken)
    {
        var nextAttempt = item.AttemptCount + 1;
        var isDeadLetter = nextAttempt >= MaxAttempts;
        var delaySeconds = Math.Min(1800, 15 * (1 << Math.Min(nextAttempt, 6)));
        return repository.MarkAttemptFailedAsync(
            item.Id,
            error,
            DateTimeOffset.UtcNow.AddSeconds(delaySeconds),
            isDeadLetter,
            cancellationToken);
    }
}
