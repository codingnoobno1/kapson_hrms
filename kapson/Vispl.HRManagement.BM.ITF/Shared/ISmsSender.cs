namespace Vispl.HRManagement.BM.ITF.Shared;

public sealed record SmsMessage(string ToPhoneNumber, string Body);

public sealed record SmsSendResult(bool Sent, string? MessageId = null, string? Failure = null)
{
    public static SmsSendResult Ok(string? messageId = null) => new(true, messageId, null);
    public static SmsSendResult Failed(string reason) => new(false, null, reason);
}

public interface ISmsSender
{
    bool IsConfigured { get; }
    string ProviderName { get; }
    Task<SmsSendResult> SendAsync(SmsMessage message, CancellationToken cancellationToken = default);
}
